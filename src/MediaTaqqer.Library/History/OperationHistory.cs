using System.Globalization;
using System.Text.Json;
using MediaTaqqer.Core.FileSystem;
using MediaTaqqer.Core.Media;
using MediaTaqqer.Library.Data;
using MediaTaqqer.Library.MediaTools;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace MediaTaqqer.Library.History;

/// <summary>
/// Dauerhafter Verlauf aller Änderungen an Dateien. Jeder Schritt steht vor der Ausführung in der Datenbank, deshalb lässt
/// sich ein Vorgang auch nach einem Neustart oder Absturz zurücknehmen.
/// </summary>
public sealed class OperationHistory(
    AppDatabase database,
    FileOperations fileOperations,
    RecycleBin recycleBin,
    MkvToolService mkvTool,
    ILogger<OperationHistory>? logger = null)
{
    private static readonly IReadOnlyList<SchemaMigration> Migrations =
    [
        new("history", 1, """
            CREATE TABLE operations (
              id INTEGER PRIMARY KEY AUTOINCREMENT,
              started_utc TEXT NOT NULL,
              description TEXT NOT NULL,
              status TEXT NOT NULL,
              file_count INTEGER NOT NULL DEFAULT 0
            );
            CREATE TABLE operation_steps (
              id INTEGER PRIMARY KEY AUTOINCREMENT,
              operation_id INTEGER NOT NULL REFERENCES operations (id) ON DELETE CASCADE,
              kind TEXT NOT NULL,
              old_path TEXT NOT NULL,
              new_path TEXT NOT NULL,
              old_details TEXT,
              new_details TEXT,
              status TEXT NOT NULL,
              error TEXT
            );
            CREATE INDEX ix_operation_steps_operation ON operation_steps (operation_id);
            CREATE INDEX ix_operation_steps_old_path ON operation_steps (old_path);
            CREATE INDEX ix_operation_steps_new_path ON operation_steps (new_path);
            """)
    ];

    private readonly ILogger _logger = logger ?? NullLogger<OperationHistory>.Instance;
    private readonly SemaphoreSlim _undoLock = new(1, 1);
    private volatile Operation? _latestUndoable;

    public event Action? OnChanged;

    /// <summary>Ein Vorgang ist fertig oder zurückgenommen und hat diese Dateien und Ordner geändert.</summary>
    public event Action<IReadOnlyList<FileChange>>? OnFilesChanged;

    /// <summary>Der jüngste Vorgang, der sich ganz zurücknehmen lässt. Bereits teilweise zurückgenommene bietet nur der Verlauf an.</summary>
    public Operation? LatestUndoable => _latestUndoable;

    /// <summary>Einmal beim Start: Tabellen anlegen und Vorgänge kennzeichnen, die ein Absturz unterbrochen hat.</summary>
    public void Initialize()
    {
        database.EnsureSchema(Migrations);

        List<long> unfinished;
        using (var connection = database.OpenConnection())
        {
            unfinished = connection.Query(
                "SELECT id FROM operations WHERE status = $status", r => r.GetInt64(0), ("$status", nameof(OperationStatus.Running)));
        }

        foreach (var id in unfinished)
        {
            _logger.LogWarning("Vorgang {Id} wurde beim letzten Mal nicht beendet", id);
            Finish(id, OperationStatus.Interrupted);
        }

        RefreshLatest();
    }

    /// <summary>Beginnt einen Vorgang. Die Mitschrift geht als Journal an den ausführenden Dienst.</summary>
    public OperationRecording Begin(string description)
    {
        using var connection = database.OpenConnection();
        var id = connection.Scalar<long>(
            "INSERT INTO operations (started_utc, description, status) VALUES ($started, $description, $status) RETURNING id",
            ("$started", DateTimeOffset.UtcNow.ToString("o", CultureInfo.InvariantCulture)),
            ("$description", description),
            ("$status", nameof(OperationStatus.Running)));
        return new OperationRecording(this, database, id);
    }

    /// <summary>Schließt einen Vorgang ab. Hat er nichts geändert, verschwindet er aus dem Verlauf.</summary>
    internal void Finish(long operationId, OperationStatus status)
    {
        var steps = GetSteps(operationId);
        using (var connection = database.OpenConnection())
        {
            if (steps.All(s => s.Change.Kind == ChangeKind.CreateDirectory))
            {
                connection.Execute("DELETE FROM operations WHERE id = $id", ("$id", operationId));
            }
            else
            {
                connection.Execute(
                    "UPDATE operations SET status = $status, file_count = $count WHERE id = $id",
                    ("$status", status.ToString()), ("$count", CountFiles(steps.Select(s => s.Change))), ("$id", operationId));
            }
        }

        RefreshLatest();
        OnChanged?.Invoke();
        NotifyFilesChanged(steps.Select(s => s.Change));
    }

    private void NotifyFilesChanged(IEnumerable<FileChange> changes)
    {
        // Umwege über Zwischennamen gehen niemanden etwas an
        if (GetNetChanges(changes) is { Count: > 0 } net) OnFilesChanged?.Invoke(net);
    }

    /// <summary>Die jüngsten Vorgänge, neueste zuerst.</summary>
    public List<Operation> GetOperations(int limit = 200)
    {
        using var connection = database.OpenConnection();
        return connection.Query($"{SelectOperations} ORDER BY id DESC LIMIT $limit", ReadOperation, ("$limit", limit));
    }

    public List<OperationStep> GetSteps(long operationId)
    {
        using var connection = database.OpenConnection();
        return connection.Query(
            """
            SELECT id, kind, old_path, new_path, old_details, new_details, status, error
            FROM operation_steps WHERE operation_id = $id ORDER BY id
            """,
            r => new OperationStep(
                r.GetInt64(0),
                new FileChange(Enum.Parse<ChangeKind>(r.GetString(1)), r.GetString(2), r.GetString(3), GetText(r, 4), GetText(r, 5)),
                Enum.Parse<OperationStepStatus>(r.GetString(6)),
                GetText(r, 7)),
            ("$id", operationId));
    }

    /// <summary>
    /// Fasst Umwege zusammen: Aus „A → Zwischenname“ und „Zwischenname → B“ wird „A → B“. Ordner bleiben außen vor.
    /// </summary>
    public static List<FileChange> GetNetChanges(IEnumerable<FileChange> changes)
    {
        var net = new List<FileChange>();
        foreach (var change in changes)
        {
            switch (change.Kind)
            {
                case ChangeKind.MoveFile or ChangeKind.MoveDirectory:
                    var previous = net.FindIndex(n => (n.Kind == change.Kind || n.Kind == ChangeKind.CopyFile) && n.NewPath == change.OldPath);
                    if (previous < 0) net.Add(change);
                    else net[previous] = net[previous] with { NewPath = change.NewPath };
                    break;
                case ChangeKind.CopyFile or ChangeKind.MkvTracks:
                    net.Add(change);
                    break;
            }
        }

        return net;
    }

    private static int CountFiles(IEnumerable<FileChange> changes) => GetNetChanges(changes).Count;

    /// <summary>
    /// Nimmt einen Vorgang zurück, Schritt für Schritt in umgekehrter Reihenfolge. Was nicht gelingt, bleibt im Verlauf und
    /// kann später erneut versucht werden.
    /// </summary>
    public async Task<UndoResult> UndoAsync(long operationId, IProgress<int>? progress = null, CancellationToken ct = default)
    {
        await _undoLock.WaitAsync(ct);
        try
        {
            return await Task.Run(() => UndoCoreAsync(operationId, progress, ct), CancellationToken.None);
        }
        finally
        {
            _undoLock.Release();
            RefreshLatest();
            OnChanged?.Invoke();
        }
    }

    private async Task<UndoResult> UndoCoreAsync(long operationId, IProgress<int>? progress, CancellationToken ct)
    {
        var result = new UndoResult();
        var operation = FindOperation(operationId);
        if (operation is not { CanUndo: true })
        {
            result.Message = "Dieser Vorgang lässt sich nicht zurücknehmen.";
            result.Errors.Add((string.Empty, result.Message));
            return result;
        }

        if (FindLaterOperation(operationId) is { } later)
        {
            result.Message = $"Dieselben Dateien wurden danach noch einmal geändert. Nimm zuerst „{later}“ zurück.";
            result.Errors.Add((string.Empty, result.Message));
            return result;
        }

        var steps = GetSteps(operationId).Where(s => s.Status != OperationStepStatus.Undone).Reverse().ToList();
        var undone = new List<FileChange>();
        for (var i = 0; i < steps.Count && !ct.IsCancellationRequested; i++)
        {
            var step = steps[i];
            string? error = null;
            try
            {
                await UndoStepAsync(step.Change);
                undone.Insert(0, step.Change);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or JsonException)
            {
                _logger.LogWarning(ex, "Schritt {Step} ({Path}) ließ sich nicht zurücknehmen", step.Id, step.Change.NewPath);
                error = ex.Message;
                result.Errors.Add((step.Change.NewPath, ex.Message));
            }

            SaveStep(step.Id, error == null ? OperationStepStatus.Undone : step.Status, error);
            progress?.Report((i + 1) * 100 / steps.Count);
        }

        var isComplete = undone.Count == steps.Count;
        using (var connection = database.OpenConnection())
        {
            connection.Execute(
                "UPDATE operations SET status = $status WHERE id = $id",
                ("$status", (isComplete ? OperationStatus.Undone : OperationStatus.PartlyUndone).ToString()), ("$id", operationId));
        }

        NotifyFilesChanged(undone);
        result.RestoredCount = CountFiles(undone);
        result.Message = $"{result.RestoredCount} {(result.RestoredCount == 1 ? "Datei" : "Dateien")} zurückgesetzt";
        if (result.Errors.Count > 0) result.Message += $", {result.Errors.Count} Fehler: {result.Errors[0].Error}";
        else if (!isComplete) result.Message += ", dann abgebrochen. Der Rest lässt sich im Verlauf zurücknehmen.";
        else result.Message += ".";
        return result;
    }

    private async Task UndoStepAsync(FileChange change)
    {
        switch (change.Kind)
        {
            case ChangeKind.MoveFile:
                if (!File.Exists(change.NewPath))
                {
                    if (File.Exists(change.OldPath)) return; // liegt schon wieder am alten Ort
                    throw new FileNotFoundException($"„{Path.GetFileName(change.NewPath)}“ ist nicht mehr vorhanden.");
                }

                EnsureFree(change);
                fileOperations.CreateDirectoryTracked(Path.GetDirectoryName(change.OldPath)!, []);
                fileOperations.MoveFile(change.NewPath, change.OldPath);
                break;

            case ChangeKind.MoveDirectory:
                if (!Directory.Exists(change.NewPath))
                {
                    if (Directory.Exists(change.OldPath)) return;
                    throw new DirectoryNotFoundException($"Der Ordner „{Path.GetFileName(change.NewPath)}“ ist nicht mehr vorhanden.");
                }

                EnsureFree(change);
                fileOperations.CreateDirectoryTracked(Path.GetDirectoryName(change.OldPath)!, []);
                fileOperations.MoveDirectory(change.NewPath, change.OldPath);
                break;

            case ChangeKind.CopyFile:
                // Papierkorb statt löschen: Die Quelle könnte inzwischen fehlen
                if (File.Exists(change.NewPath)) recycleBin.Discard(change.NewPath);
                break;

            case ChangeKind.CreateDirectory:
                // Liegt inzwischen etwas darin, bleibt der Ordner stehen
                fileOperations.DeleteDirectoryIfEmpty(change.NewPath);
                break;

            case ChangeKind.DeleteDirectory:
                fileOperations.CreateDirectoryTracked(change.OldPath, []);
                break;

            case ChangeKind.MkvTracks:
                if (!File.Exists(change.OldPath))
                {
                    throw new FileNotFoundException($"„{Path.GetFileName(change.OldPath)}“ ist nicht mehr vorhanden.");
                }

                var oldEdits = JsonSerializer.Deserialize<List<TrackEdit>>(change.OldDetails ?? "[]") ?? [];
                await mkvTool.ApplyBatchEditsAsync(change.OldPath, oldEdits, CancellationToken.None);
                break;
        }
    }

    private static void EnsureFree(FileChange change)
    {
        if (Path.Exists(change.OldPath) && !FileOperations.IsCaseOnlyChange(change.OldPath, change.NewPath))
        {
            throw new IOException($"Am alten Ort liegt schon „{Path.GetFileName(change.OldPath)}“.");
        }
    }

    /// <summary>Ein späterer Vorgang, der dieselben Dateien betrifft und deshalb zuerst zurückgenommen werden muss.</summary>
    private string? FindLaterOperation(long operationId)
    {
        using var connection = database.OpenConnection();
        return connection.Scalar<string>(
            """
            SELECT later.description
            FROM operation_steps mine
            JOIN operation_steps theirs
              ON theirs.operation_id > mine.operation_id
             AND (theirs.old_path = mine.new_path OR theirs.new_path = mine.new_path OR theirs.new_path = mine.old_path
               OR (theirs.kind = 'MoveDirectory' AND substr(mine.new_path, 1, length(theirs.old_path) + 1) IN (theirs.old_path || '/', theirs.old_path || '\'))
               OR (mine.kind = 'MoveDirectory' AND substr(theirs.new_path, 1, length(mine.new_path) + 1) IN (mine.new_path || '/', mine.new_path || '\')))
            JOIN operations later ON later.id = theirs.operation_id
            WHERE mine.operation_id = $id
              AND mine.status <> 'Undone' AND theirs.status <> 'Undone'
              AND mine.kind NOT IN ('CreateDirectory', 'DeleteDirectory')
              AND theirs.kind NOT IN ('CreateDirectory', 'DeleteDirectory')
              AND later.status IN ('Running', 'Completed', 'Interrupted')
            ORDER BY later.id DESC LIMIT 1
            """,
            ("$id", operationId));
    }

    private void SaveStep(long stepId, OperationStepStatus status, string? error)
    {
        using var connection = database.OpenConnection();
        connection.Execute(
            "UPDATE operation_steps SET status = $status, error = $error WHERE id = $id",
            ("$status", status.ToString()), ("$error", error), ("$id", stepId));
    }

    private Operation? FindOperation(long operationId)
    {
        using var connection = database.OpenConnection();
        return connection.Query($"{SelectOperations} WHERE id = $id", ReadOperation, ("$id", operationId)).FirstOrDefault();
    }

    private void RefreshLatest()
    {
        using var connection = database.OpenConnection();
        _latestUndoable = connection.Query(
            $"{SelectOperations} WHERE status IN ('Completed', 'Interrupted') ORDER BY id DESC LIMIT 1", ReadOperation).FirstOrDefault();
    }

    private const string SelectOperations = "SELECT id, started_utc, description, status, file_count FROM operations";

    private static Operation ReadOperation(SqliteDataReader reader) => new(
        reader.GetInt64(0),
        DateTimeOffset.Parse(reader.GetString(1), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind),
        reader.GetString(2),
        Enum.Parse<OperationStatus>(reader.GetString(3)),
        reader.GetInt32(4));

    private static string? GetText(SqliteDataReader reader, int column) => reader.IsDBNull(column) ? null : reader.GetString(column);
}
