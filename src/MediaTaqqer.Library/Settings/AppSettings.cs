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

    /// <summary>
    /// Erzeugt eine unabhängige Kopie (inkl. eigener <see cref="RecentFolders"/>-Liste), damit Änderungen an der
    /// Kopie - z. B. in einem noch nicht gespeicherten Einstellungsformular - die globalen Einstellungen nicht berühren.
    /// </summary>
    public AppSettings Clone()
    {
        var copy = (AppSettings)MemberwiseClone();
        copy.RecentFolders = [.. RecentFolders];
        return copy;
    }
}

