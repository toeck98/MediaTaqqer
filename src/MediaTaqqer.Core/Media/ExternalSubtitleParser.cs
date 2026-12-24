using MediaTaqqer.Core.FileSystem;

namespace MediaTaqqer.Core.Media;

/// <summary>Liest Sprache und Merkmale externer Untertitel aus dem Teil des Dateinamens hinter dem Videonamen.</summary>
public static class ExternalSubtitleParser
{
    private static readonly char[] Separators = ['.', '-', '_', ' ', '[', ']', '(', ')'];

    private static readonly HashSet<string> ForcedMarkers = new(StringComparer.OrdinalIgnoreCase) { "forced", "foreign" };

    /// <summary>Ausgeschriebene Sprachen, die in Dateinamen üblich sind.</summary>
    private static readonly Dictionary<string, string> LanguageNames = new(StringComparer.OrdinalIgnoreCase)
    {
        ["german"] = "de",
        ["deutsch"] = "de",
        ["english"] = "en",
        ["englisch"] = "en"
    };

    /// <summary>Alle Untertitel unter den Begleitdateien eines Videos.</summary>
    public static List<ExternalSubtitle> FromCompanions(MediaFile video)
    {
        var baseName = Path.GetFileNameWithoutExtension(video.FileName);
        return video.CompanionFiles
            .Select(path => Path.GetFileName(path))
            .Where(IsSubtitle)
            .Select(name => Parse(baseName, name))
            .ToList();
    }

    public static ExternalSubtitle Parse(string videoBaseName, string subtitleFileName)
    {
        var suffix = Path.GetFileNameWithoutExtension(SidecarMatcher.GetSuffix(videoBaseName, subtitleFileName));
        var parts = suffix.Split(Separators, StringSplitOptions.RemoveEmptyEntries);

        // „hi“ heißt meist „hearing impaired“ und nur dann Hindi, wenn sonst keine Sprache genannt ist
        var languages = parts.Select(ToLanguage).OfType<string>().ToList();
        var language = languages.FirstOrDefault(l => l != "hi") ?? languages.FirstOrDefault();

        return new ExternalSubtitle(subtitleFileName, language, parts.Any(ForcedMarkers.Contains));
    }

    private static string? ToLanguage(string part)
    {
        if (LanguageNames.TryGetValue(part, out var named)) return named;
        return LanguageCodes.IsKnown(part) ? LanguageCodes.Normalize(part) : null;
    }

    private static bool IsSubtitle(string fileName) =>
        SidecarMatcher.SubtitleExtensions.Contains(Path.GetExtension(fileName), StringComparer.OrdinalIgnoreCase);
}
