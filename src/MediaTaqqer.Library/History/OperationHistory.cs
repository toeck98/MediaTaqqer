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
    FileTransfer transfer,
    DiskSpace diskSpace,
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

    /// <summary>Schritte, bei denen das Programm beim letzten Mal mittendrin beendet wurde.</summary>
    private volatile IReadOnlyList<OperationStep> _interruptedSteps = [];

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

            // Auch in beendeten Vorgängen: Dort brach das Zurücknehmen ab
            _interruptedSteps = connection.Query($"{SelectSteps} WHERE status = $status", ReadStep, ("$status", nameof(OperationStepStatus.Pending)));
        }

        foreach (var id in unfinished)
        {
            _logger.LogWarning("Vorgang {Id} wurde beim letzten Mal nicht beendet", id);
            Finish(id, OperationStatus.Interrupted);
        }

        RefreshLatest();
    }

    /// <summary>
    /// Entfernt halbe Kopien, die beim letzten Absturz liegen blieben. Greift auf die Laufwerke zu und kann deshalb dauern.
    /// Fehlt gerade eines, holt der nächste Aufruf es nach.
    /// </summary>
    /// <returns>Anzahl der entfernten Dateien.</returns>
    public int RemovePartialCopies() => _interruptedSteps.Sum(RemovePartialCopies);

    private int RemovePartialCopies(OperationStep step)
    {
        if (step.Status != OperationStepStatus.Pending || step.Change.Kind is not (ChangeKind.MoveFile or ChangeKind.CopyFile)) return 0;

        // Rückwärts, falls der Absturz beim Zurücknehmen kam
        var (oldPath, newPath) = (step.Change.OldPath, step.Change.NewPath);
        return new[] { (Source: oldPath, Target: newPath), (Source: newPath, Target: oldPath) }.Count(copy =>
        {
            try
            {
                return !IsCompleteFile(copy.Target + FileTransfer.PartSuffix) && transfer.RemovePartialCopy(copy.Source, copy.Target);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                _logger.LogInformation(ex, "Der Rest einer Kopie nach {Path} ließ sich nicht entfernen", copy.Target);
                return false;
            }
        });
    }

    /// <summary>
    /// Beim Ersetzen und beim Bereinigen von Spuren heißt auch die fertige Datei vorübergehend wie eine halbe Kopie. Sie steht
    /// dann selbst als Ziel im Verlauf und kann die einzige sein, die es noch gibt. Erst wenn sie nachweislich weiterverschoben
    /// wurde, ist der Name wieder frei.
    /// </summary>
    private bool IsCompleteFile(string path)
    {
        using var connection = database.OpenConnection();
        return connection.Scalar<long>(
            """
            SELECT COUNT(*) FROM operation_steps arrived
            WHERE arrived.new_path = $path AND arrived.status <> 'Undone'
              AND NOT EXISTS (SELECT 1 FROM operation_steps gone WHERE gone.old_path = $path AND gone.id > arrived.id AND gone.status = 'Done')
            """,
            ("$path", path)) > 0;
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
        return connection.Query($"{SelectSteps} WHERE operation_id = $id ORDER BY id", ReadStep, ("$id", operationId));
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
    /// <param name="progress">Prozent, nach Bytes gerechnet, sobald etwas auf ein anderes Laufwerk zurückmuss.</param>
    /// <param name="ct">Bricht auch mitten in einer großen Datei ab, sie bleibt dann an ihrem jetzigen Ort.</param>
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
        var copies = FindCopies(steps);
        if (diskSpace.GetProblem(copies.Values) is { } problem)
        {
            result.Message = problem;
            result.Errors.Add((string.Empty, problem));
            return result;
        }

        var undone = new List<FileChange>();
        var totalBytes = copies.Values.Sum(c => c.Bytes);
        long doneBytes = 0;
        for (var i = 0; i < steps.Count && !ct.IsCancellationRequested; i++)
        {
            var step = steps[i];
            string? error = null;
            try
            {
                var before = doneBytes;
                await UndoStepAsync(step, new ByteProgress(bytes => progress?.Report((int)((before + bytes) * 100 / Math.Max(1, totalBytes)))), ct);
                undone.Insert(0, step.Change);
            }
            catch (OperationCanceledException)
            {
                SaveStep(step.Id, step.Status, step.Error);
                break;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or JsonException)
            {
                _logger.LogWarning(ex, "Schritt {Step} ({Path}) ließ sich nicht zurücknehmen", step.Id, step.Change.NewPath);
                error = ex.Message;
                result.Errors.Add((step.Change.NewPath, ex.Message));
            }

            SaveStep(step.Id, error == null ? OperationStepStatus.Undone : step.Status, error);
            if (copies.TryGetValue(step.Id, out var copy)) doneBytes += copy.Bytes;
            progress?.Report((int)(totalBytes > 0 ? doneBytes * 100 / totalBytes : (i + 1) * 100L / steps.Count));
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

    /// <summary>
    /// Was beim Zurücknehmen auf ein anderes Laufwerk muss, nach Nummer des Schritts. Eine Datei kann in mehreren Schritten
    /// vorkommen, deshalb wird mitgeführt, wo sie nach den vorherigen liegt.
    /// </summary>
    private Dictionary<long, PlannedTransfer> FindCopies(List<OperationStep> steps)
    {
        var copies = new Dictionary<long, PlannedTransfer>();
        var sizes = new Dictionary<string, long?>(StringComparer.Ordinal);
        foreach (var step in steps.Where(s => s.Change.Kind == ChangeKind.MoveFile))
        {
            var (from, to) = (step.Change.NewPath, step.Change.OldPath);
            if (GetSize(from) is not { } size || GetSize(to) != null) continue;

            (sizes[from], sizes[to]) = (null, size);
            if (!diskSpace.IsSameVolume(from, to)) copies[step.Id] = new PlannedTransfer(from, to, size);
        }

        return copies;

        long? GetSize(string path) => sizes.TryGetValue(path, out var size) ? size : new FileInfo(path) is { Exists: true } file ? file.Length : null;
    }

    private async Task UndoStepAsync(OperationStep step, IProgress<long> progress, CancellationToken ct)
    {
        var change = step.Change;
        RemovePartialCopies(step);
        switch (change.Kind)
        {
            case ChangeKind.MoveFile:
                if (!File.Exists(change.NewPath))
                {
                    if (File.Exists(change.OldPath)) return; // liegt schon wieder am alten Ort
                    throw new FileNotFoundException($"„{Path.GetFileName(change.NewPath)}“ ist nicht mehr vorhanden.");
                }

                if (IsCopiedTwice(step))
                {
                    // Die Datei am alten Ort ist vollständig. Was schon im Papierkorb liegt, räumt der selbst auf
                    if (!PathText.Segments(change.NewPath).Contains(RecycleBin.FolderName)) recycleBin.Discard(change.NewPath);
                    break;
                }

                EnsureFree(change);
                fileOperations.CreateDirectoryTracked(Path.GetDirectoryName(change.OldPath)!, []);

                // Bricht das Kopieren ab, ist danach wieder offen, wo die Datei liegt
                if (!diskSpace.IsSameVolume(change.NewPath, change.OldPath)) SaveStep(step.Id, OperationStepStatus.Pending, step.Error);
                await transfer.TransferAsync(change.NewPath, change.OldPath, TransferMode.Move, progress: progress, ct: ct);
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

    /// <summary>
    /// Der Absturz kam zwischen Kopie und Löschen der Quelle: Beide Dateien sind vollständig. Nur über Laufwerksgrenzen wird
    /// kopiert, sonst gehört die zweite Datei jemand anderem.
    /// </summary>
    private bool IsCopiedTwice(OperationStep step) =>
        step.Status == OperationStepStatus.Pending
        && new FileInfo(step.Change.OldPath) is { Exists: true } old
        && old.Length == new FileInfo(step.Change.NewPath).Length
        && !diskSpace.IsSameVolume(step.Change.OldPath, step.Change.NewPath);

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

    private const string SelectSteps = "SELECT id, kind, old_path, new_path, old_details, new_details, status, error FROM operation_steps";

    private static OperationStep ReadStep(SqliteDataReader reader) => new(
        reader.GetInt64(0),
        new FileChange(Enum.Parse<ChangeKind>(reader.GetString(1)), reader.GetString(2), reader.GetString(3), GetText(reader, 4), GetText(reader, 5)),
        Enum.Parse<OperationStepStatus>(reader.GetString(6)),
        GetText(reader, 7));

    private const string SelectOperations = "SELECT id, started_utc, description, status, file_count FROM operations";

    private static Operation ReadOperation(SqliteDataReader reader) => new(
        reader.GetInt64(0),
        DateTimeOffset.Parse(reader.GetString(1), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind),
        reader.GetString(2),
        Enum.Parse<OperationStatus>(reader.GetString(3)),
        reader.GetInt32(4));

    private static string? GetText(SqliteDataReader reader, int column) => reader.IsDBNull(column) ? null : reader.GetString(column);
}
