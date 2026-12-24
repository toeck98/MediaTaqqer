using MediaTaqqer.Core.FileSystem;

namespace MediaTaqqer.Library.History;

public enum OperationStatus
{
    /// <summary>Läuft gerade.</summary>
    Running,
    Completed,

    /// <summary>Das Programm wurde mittendrin beendet. Was bis dahin geändert wurde, lässt sich zurücknehmen.</summary>
    Interrupted,

    /// <summary>Beim Zurücknehmen blieb etwas übrig, ein neuer Versuch ist möglich.</summary>
    PartlyUndone,
    Undone
}

/// <summary>Ein Vorgang im Verlauf.</summary>
/// <param name="FileCount">Anzahl der geänderten Dateien.</param>
public sealed record Operation(long Id, DateTimeOffset StartedAt, string Description, OperationStatus Status, int FileCount)
{
    public string DisplayText => $"{Description} ({FileCount} {(FileCount == 1 ? "Datei" : "Dateien")})";

    public bool CanUndo => Status is OperationStatus.Completed or OperationStatus.Interrupted or OperationStatus.PartlyUndone;
}

public enum OperationStepStatus
{
    /// <summary>Angekündigt. Bleibt nach einem Absturz stehen, dann ist offen, ob die Änderung noch erfolgte.</summary>
    Pending,
    Done,
    Undone
}

public sealed record OperationStep(long Id, FileChange Change, OperationStepStatus Status, string? Error);

public sealed class UndoResult
{
    public bool Success => Errors.Count == 0;
    public string Message { get; set; } = string.Empty;
    public int RestoredCount { get; set; }
    public List<(string File, string Error)> Errors { get; } = [];
}
