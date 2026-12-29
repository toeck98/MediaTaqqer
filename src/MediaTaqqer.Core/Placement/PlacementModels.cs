using MediaTaqqer.Core.FileSystem;
using MediaTaqqer.Core.Import;

namespace MediaTaqqer.Core.Placement;

/// <summary>Wie ein neuer Titel unter mehreren Zielordnern seinen Platz findet. Vorhandene Titel bleiben immer, wo sie sind.</summary>
public enum PlacementStrategy
{
    MostFreeSpace,
    MostFreePercent,

    /// <summary>Der erste Ordner der Liste mit genug Platz.</summary>
    ListOrder,

    /// <summary>Wie <see cref="MostFreeSpace"/>, aber erst nach einer Bestätigung.</summary>
    Ask
}

/// <summary>
/// So viel sollen neue Titel frei lassen: der größere Wert aus beiden, mindestens aber <see cref="DiskSpace.Reserve"/>. Der
/// Standardwert lässt nur diese Untergrenze frei.
/// </summary>
/// <param name="Percent">Anteil an der Größe des Speichers.</param>
public readonly record struct StorageReserve(long Bytes, int Percent)
{
    public long GetBytes(long? totalBytes) => Math.Max(Math.Max(Bytes, (totalBytes ?? 0) / 100 * Percent), DiskSpace.Reserve);
}

/// <summary>Ein Zielordner, wie er beim Einlesen aussah.</summary>
/// <param name="Name">Für die Anzeige.</param>
/// <param name="IsAvailable">Er war lesbar. Sonst wird er nie gewählt.</param>
/// <param name="IsWritable">Schreibgeschützte Ordner kommen nur in Frage, wenn es keinen anderen gibt.</param>
public sealed record StorageTarget(string Path, string Name, Volume Volume, bool IsAvailable = true, bool IsWritable = true);

/// <summary>Eine Datei, die übertragen werden soll.</summary>
/// <param name="FreeOnMount">
/// Unter diesem Einhängepunkt kostet sie nichts, weil sie dort nur umbenannt oder verlinkt wird. <c>null</c>: Sie wird immer kopiert.
/// </param>
public sealed record PlacementFile(long Bytes, string? FreeOnMount = null);

/// <summary>Ein neuer Titel mit allen Dateien, die er mitbringt.</summary>
/// <param name="IsSure">Ohne jede Rückfrage erkannt. Solche Titel bekommen zuerst ihren Platz.</param>
/// <param name="Targets">Alle Zielordner seiner Kategorie in der eingestellten Reihenfolge.</param>
public sealed record PlacementRequest(
    string TitleKey, string DisplayName, IReadOnlyList<PlacementFile> Files, bool IsSure, PlacementStrategy Strategy, IReadOnlyList<StorageTarget> Targets)
{
    /// <summary>Von Hand gewählter Zielordner.</summary>
    public string? Wish { get; init; }

    /// <summary>Hardlinks gehen nur innerhalb dieses Einhängepunkts.</summary>
    public string? RequiredMount { get; init; }
}

/// <summary>Wohin ein neuer Titel kommt.</summary>
/// <param name="Reason">Warum dorthin. <c>null</c>, wenn es nichts zu wählen gab.</param>
/// <param name="Issue">Grund zur Nachfrage oder dafür, dass der Titel nirgends Platz hat.</param>
public sealed record PlacementDecision(StorageTarget Target, string? Reason, ImportIssue? Issue = null);
