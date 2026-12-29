using MediaTaqqer.Core.FileSystem;
using MediaTaqqer.Library.Data;

namespace MediaTaqqer.Library.History;

/// <summary>Mitschrift eines laufenden Vorgangs. Mit <see cref="Dispose"/> ist er abgeschlossen, auch nach Abbruch oder Fehler.</summary>
public sealed class OperationRecording : IChangeJournal, IDisposable
{
    private readonly OperationHistory _history;
    private readonly AppDatabase _database;
    private bool _isFinished;

    internal OperationRecording(OperationHistory history, AppDatabase database, long operationId)
    {
        _history = history;
        _database = database;
        OperationId = operationId;
    }

    public long OperationId { get; }

    public long Begin(FileChange change)
    {
        using var connection = _database.OpenConnection();
        return connection.Scalar<long>(
            """
            INSERT INTO operation_steps (operation_id, kind, old_path, new_path, old_details, new_details, status)
            VALUES ($operation, $kind, $oldPath, $newPath, $oldDetails, $newDetails, $status)
            RETURNING id
            """,
            ("$operation", OperationId), ("$kind", change.Kind.ToString()),
            ("$oldPath", change.OldPath), ("$newPath", change.NewPath),
            ("$oldDetails", change.OldDetails), ("$newDetails", change.NewDetails),
            ("$status", nameof(OperationStepStatus.Pending)));
    }

    public void Complete(long changeId)
    {
        using var connection = _database.OpenConnection();
        connection.Execute(
            "UPDATE operation_steps SET status = $status WHERE id = $id",
            ("$status", nameof(OperationStepStatus.Done)), ("$id", changeId));
    }

    /// <summary>
    /// Die Änderung wird gerade zurückgenommen. Bricht das ab, ist wieder offen, an welchem der beiden Orte die Datei liegt.
    /// </summary>
    internal void Reopen(long changeId)
    {
        using var connection = _database.OpenConnection();
        connection.Execute(
            "UPDATE operation_steps SET status = $status WHERE id = $id",
            ("$status", nameof(OperationStepStatus.Pending)), ("$id", changeId));
    }

    public void Discard(long changeId)
    {
        using var connection = _database.OpenConnection();
        connection.Execute("DELETE FROM operation_steps WHERE id = $id", ("$id", changeId));
    }

    public void Dispose()
    {
        if (_isFinished) return;
        _isFinished = true;
        _history.Finish(OperationId, OperationStatus.Completed);
    }
}
