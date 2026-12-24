using MediaTaqqer.Core.FileSystem;
using MediaTaqqer.Core.Naming;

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

    /// <summary>So viele Tage bleiben Dateien im Papierkorb, 0 heißt für immer.</summary>
    public int RecycleBinRetentionDays { get; set; } = 30;

    /// <summary>
    /// Erzeugt eine unabhängige Kopie (inkl. eigener Listen), damit Änderungen an der
    /// Kopie - z. B. in einem noch nicht gespeicherten Einstellungsformular - die globalen Einstellungen nicht berühren.
    /// </summary>
    public AppSettings Clone()
    {
        var copy = (AppSettings)MemberwiseClone();
        copy.RecentFolders = [.. RecentFolders];
        copy.Roots = Roots?.Select(r => r.Clone()).ToList();
        return copy;
    }
}

