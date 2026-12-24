using MediaTaqqer.Core.FileSystem;

namespace MediaTaqqer.Core.Import;

/// <summary>Ein Ordner der Bibliothek, unter dem je Titel ein Unterordner liegt.</summary>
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

    public InboxSettings Clone() => (InboxSettings)MemberwiseClone();
}
