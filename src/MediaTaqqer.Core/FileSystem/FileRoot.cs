namespace MediaTaqqer.Core.FileSystem;

/// <summary>Eine Freigabe, wie sie in den Einstellungen steht.</summary>
public class FileRootSettings
{
    /// <summary>Anzeigename, z. B. „Serien“. Er ersetzt in der Oberfläche den Serverpfad.</summary>
    public string Name { get; set; } = string.Empty;
    public string Path { get; set; } = string.Empty;
    public bool ReadOnly { get; set; }

    public FileRootSettings Clone() => (FileRootSettings)MemberwiseClone();
}

/// <summary>Eine geprüfte, benutzbare Freigabe.</summary>
/// <param name="FullPath">Normalisierter Pfad ohne Trennzeichen am Ende.</param>
public sealed record FileRoot(string Name, string FullPath, bool ReadOnly)
{
    /// <summary>Ist der Ordner gerade da? Ein Netzlaufwerk kann zwischendurch fehlen, deshalb jedes Mal neu geprüft.</summary>
    public bool IsAvailable => Directory.Exists(FullPath);
}
