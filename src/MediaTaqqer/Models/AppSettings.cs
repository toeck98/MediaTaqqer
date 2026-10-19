namespace MediaTaqqer.Models;

public class AppSettings
{
    public string TmdbApiKey { get; set; } = string.Empty;
    public string TmdbLanguage { get; set; } = "de-DE";
    public string ExifToolPath { get; set; } = @"tools\exiftool.exe";
    public string MkvToolNixPath { get; set; } = @"C:\Program Files\MKVToolNix";
    public string DefaultFileExtension { get; set; } = ".mkv";
    public string JellyfinNamingPattern { get; set; } = "{Series} S{Season}E{Episode} {Title}";
    public bool IsDarkMode { get; set; } = true;
    public bool ReplaceUmlauts { get; set; } = false;
    public bool CreateSeasonFolders { get; set; } = true;
    public List<string> RecentFolders { get; set; } = [];
}

