using MediaTaqqer.Core.FileSystem;
using MediaTaqqer.Core.Import;
using MediaTaqqer.Core.Naming;
using MediaTaqqer.Library.Compliance;
using MediaTaqqer.Library.Jellyfin;

namespace MediaTaqqer.Library.Settings;

public class AppSettings
{
    public string TmdbApiKey { get; set; } = string.Empty;
    public string TmdbLanguage { get; set; } = "de-DE";
    public string ExifToolPath { get; set; } = @"tools\exiftool.exe";
    public string MkvToolNixPath { get; set; } = @"C:\Program Files\MKVToolNix";
    public string DefaultFileExtension { get; set; } = ".mkv";
    public string JellyfinNamingPattern { get; set; } = SeriesProfile.DefaultNamingPattern;
    public bool IsDarkMode { get; set; } = true;
    public bool ReplaceUmlauts { get; set; } = false;
    public bool CreateSeasonFolders { get; set; } = true;
    public List<string> RecentFolders { get; set; } = [];

    /// <summary>Ordner, auf die MediaTaqqer zugreifen darf. <c>null</c> heißt: noch nie eingerichtet.</summary>
    public List<FileRootSettings>? Roots { get; set; }

    /// <summary>Ordner, in denen neue Dateien ankommen.</summary>
    public List<InboxSettings> Inboxes { get; set; } = [];

    /// <summary>Film- und Serienordner. Neue Titel kommen in den ersten passenden, vorhandene werden in allen gesucht.</summary>
    public List<LibrarySettings> Libraries { get; set; } = [];

    /// <summary>Vorlagen für Ordner und Dateien der Bibliothek.</summary>
    public LibraryNamingSettings LibraryNaming { get; set; } = new();

    /// <summary>Namen der Profile, nach denen Spuren in der Bibliothek geprüft werden. Einzelne Titel können abweichen.</summary>
    public string MovieProfile { get; set; } = CompliancePreset.German;
    public string ShowProfile { get; set; } = CompliancePreset.German;

    /// <summary>So viele Tage bleiben Dateien im Papierkorb, 0 heißt für immer.</summary>
    public int RecycleBinRetentionDays { get; set; } = 30;

    public JellyfinSettings Jellyfin { get; set; } = new();

    /// <summary>Dorthin gehen Ereignisse als JSON, zum Beispiel an Home Assistant. Leer heißt aus.</summary>
    public string WebhookUrl { get; set; } = string.Empty;

    /// <summary>Damit melden andere Programme neue Dateien im Eingang an. Leer heißt: Schnittstelle aus.</summary>
    public string ApiKey { get; set; } = string.Empty;

    /// <summary>Einmal am Tag bei GitHub nach einer neuen Version sehen.</summary>
    public bool ChecksForUpdates { get; set; } = true;

    /// <summary>
    /// Erzeugt eine unabhängige Kopie (inkl. eigener Listen), damit Änderungen an der
    /// Kopie - z. B. in einem noch nicht gespeicherten Einstellungsformular - die globalen Einstellungen nicht berühren.
    /// </summary>
    public AppSettings Clone()
    {
        var copy = (AppSettings)MemberwiseClone();
        copy.RecentFolders = [.. RecentFolders];
        copy.Roots = Roots?.Select(r => r.Clone()).ToList();
        copy.Inboxes = Inboxes.Select(i => i.Clone()).ToList();
        copy.Libraries = Libraries.Select(l => l.Clone()).ToList();
        copy.Jellyfin = Jellyfin.Clone();
        copy.LibraryNaming = LibraryNaming with { };
        return copy;
    }
}

