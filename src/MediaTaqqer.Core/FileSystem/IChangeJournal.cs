namespace MediaTaqqer.Core.FileSystem;

public enum ChangeKind
{
    MoveFile,
    MoveDirectory,

    /// <summary>Kopie oder Hardlink, die Quelle bleibt. Beim Zurücknehmen kommt die Kopie in den Papierkorb.</summary>
    CopyFile,
    CreateDirectory,
    DeleteDirectory,

    /// <summary>Spureigenschaften einer MKV-Datei. Alte und neue Werte stehen in den Details.</summary>
    MkvTracks
}

/// <summary>Eine einzelne Änderung, mit allem, was zum Zurücknehmen nötig ist.</summary>
/// <param name="OldPath">Pfad vor der Änderung.</param>
/// <param name="NewPath">Pfad danach, gleich <paramref name="OldPath"/>, wenn nichts verschoben wird.</param>
/// <param name="OldDetails">Alte Werte als JSON, sofern die Art sie braucht.</param>
/// <param name="NewDetails">Neue Werte als JSON, sofern die Art sie braucht.</param>
public sealed record FileChange(ChangeKind Kind, string OldPath, string NewPath, string? OldDetails = null, string? NewDetails = null);

/// <summary>
/// Schreibt Änderungen mit, bevor sie passieren. Bricht das Programm mitten in einem Vorgang ab, ist dadurch bekannt,
/// was schon geändert wurde.
/// </summary>
public interface IChangeJournal
{
    /// <summary>Kündigt eine Änderung an und liefert ihre Nummer.</summary>
    long Begin(FileChange change);

    /// <summary>Die Änderung ist erfolgt.</summary>
    void Complete(long changeId);

    /// <summary>Die Änderung ist nicht erfolgt oder wurde sofort zurückgenommen.</summary>
    void Discard(long changeId);
}
