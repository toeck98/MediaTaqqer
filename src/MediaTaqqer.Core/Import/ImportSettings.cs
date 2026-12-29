using System.Text.Json.Serialization;
using MediaTaqqer.Core.FileSystem;

namespace MediaTaqqer.Core.Import;

/// <summary>Ein Ordner der Bibliothek, wie ihn v2.5.0 speichert. Steht nur noch in der Datei, sonst gilt <see cref="LibraryCategory"/>.</summary>
public sealed class LibrarySettings
{
    public MediaKind Kind { get; set; }
    public string Path { get; set; } = string.Empty;

    public LibrarySettings Clone() => (LibrarySettings)MemberwiseClone();
}

/// <summary>Ein Ordner, in dem neue Dateien ankommen.</summary>
public sealed class InboxSettings
{
    public string Path { get; set; } = string.Empty;
    public TransferMode Mode { get; set; }

    /// <summary>Beispielvideos und Reste eines Downloads nach dem Verschieben in den Papierkorb legen.</summary>
    public bool DiscardLeftovers { get; set; } = true;

    /// <summary>Regelmäßig nachsehen, ob etwas Neues vollständig angekommen ist.</summary>
    public bool IsWatched { get; set; }

    /// <summary>Was bei der Überwachung sicher erkannt wird, ohne Rückfrage einsortieren.</summary>
    public bool ImportsAutomatically { get; set; }

    /// <summary>Kennung der Kategorie, in die alles aus diesem Eingang soll. <c>null</c> heißt: MediaTaqqer entscheidet.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? CategoryId { get; set; }

    public InboxSettings Clone() => (InboxSettings)MemberwiseClone();
}
