using System.Text.RegularExpressions;
using MediaTaqqer.Core.Import;
using MediaTaqqer.Core.Media;
using MediaTaqqer.Core.Parsing;

namespace MediaTaqqer.Core.Naming;

/// <summary>Bildet Ordner- und Dateinamen der Bibliothek aus den Vorlagen.</summary>
public sealed partial class LibraryNaming(LibraryNamingSettings settings, bool replaceUmlauts = false)
{
    public static readonly string[] MoviePlaceholders = ["Titel", "Originaltitel", "Jahr", "TmdbId", "ImdbId"];
    public static readonly string[] ShowPlaceholders = ["Serie", "Originaltitel", "Jahr", "TmdbId", "ImdbId", "TvdbId"];
    public static readonly string[] SeasonPlaceholders = ["Serie", "Jahr", "Staffel"];
    public static readonly string[] EpisodePlaceholders = ["Serie", "Jahr", "Staffel", "Folge", "Titel"];

    public string GetMovieFolder(TitleInfo movie) => Render(settings.Movie, MovieValues(movie), "Titel");

    /// <summary>Ohne Endung. Der Name beginnt mit dem des Ordners, auch wenn dieser schon länger besteht und anders heißt.</summary>
    /// <param name="version">Unterscheidet mehrere Fassungen desselben Films, z. B. „1080p“.</param>
    public static string GetMovieFile(string folderName, string? version = null) =>
        string.IsNullOrWhiteSpace(version) ? folderName : $"{folderName} - {FileNameSanitizer.ToFileName(version)}";

    public string GetShowFolder(TitleInfo show) => Render(settings.ShowFolder, ShowValues(show), "Serie");

    public string GetSeasonFolder(TitleInfo show, int season) =>
        Render(settings.SeasonFolder, new() { ["Serie"] = show.Title, ["Jahr"] = show.Year, ["Staffel"] = season }, "Serie");

    /// <summary>Ohne Endung. Mehrere Folgen in einer Datei ergeben <c>S01E01-E02</c>.</summary>
    public string GetEpisodeFile(TitleInfo show, IReadOnlyList<EpisodeInfo> episodes)
    {
        var numbers = episodes.Select(e => e.Number).Distinct().Order().ToList();

        // Jellyfin liest „E01-E03“ als Bereich, Lücken müssen deshalb einzeln dastehen
        var isRange = numbers.Count > 2 && numbers[^1] - numbers[0] == numbers.Count - 1;
        List<int> shown = isRange ? [numbers[0], numbers[^1]] : numbers;
        var template = EpisodeNumber().Replace(settings.Episode, match =>
            string.Join("-E", shown.Select(n => n.ToString(match.Groups["format"].Value))));

        return Render(template, new()
        {
            ["Serie"] = show.Title,
            ["Jahr"] = show.Year,
            ["Staffel"] = episodes[0].Season,
            ["Titel"] = JoinTitles(episodes)
        }, "Titel");
    }

    /// <summary>Kurze Bezeichnung einer Fassung: Edition, falls bekannt, und tatsächliche Auflösung.</summary>
    public static string GetVersionLabel(ReleaseName name, MediaDetails? details)
    {
        var resolution = details?.Resolution ?? name.Resolution;
        var parts = new[] { name.Edition, resolution == null ? null : $"{resolution}p", (details?.Hdr ?? HdrFormats.None) == HdrFormats.None ? null : "HDR" };
        var label = string.Join(' ', parts.Where(p => !string.IsNullOrWhiteSpace(p)));
        return label.Length == 0 ? "Version 2" : label;
    }

    /// <summary>„Pilot (1)“ und „Pilot (2)“ werden zu „Pilot“, verschiedene Titel stehen nebeneinander.</summary>
    private static string JoinTitles(IReadOnlyList<EpisodeInfo> episodes)
    {
        if (episodes.Count == 1) return episodes[0].Title;
        return string.Join(" & ", episodes.Select(e => PartNumber().Replace(e.Title, string.Empty)).Where(t => t.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase));
    }

    private static Dictionary<string, object?> MovieValues(TitleInfo movie) => new()
    {
        ["Titel"] = movie.Title, ["Originaltitel"] = movie.OriginalTitle, ["Jahr"] = movie.Year, ["TmdbId"] = movie.TmdbId, ["ImdbId"] = movie.ImdbId
    };

    private static Dictionary<string, object?> ShowValues(TitleInfo show) => new()
    {
        ["Serie"] = show.Title, ["Originaltitel"] = show.OriginalTitle, ["Jahr"] = show.Year,
        ["TmdbId"] = show.TmdbId, ["ImdbId"] = show.ImdbId, ["TvdbId"] = show.TvdbId
    };

    private string Render(string template, Dictionary<string, object?> values, string shortenable)
    {
        var name = NameTemplate.Render(template, new Dictionary<string, object?>(values, StringComparer.OrdinalIgnoreCase), shortenable);
        return replaceUmlauts ? RenameService.ReplaceGermanUmlauts(name) : name;
    }

    /// <summary>Je Vorlage ein Problem, z. B. für die Einstellungen.</summary>
    public static string? GetProblem(LibraryNamingSettings settings) =>
        GetMovieProblem(settings.Movie) ?? GetShowFolderProblem(settings.ShowFolder) ?? GetSeasonFolderProblem(settings.SeasonFolder) ?? GetEpisodeProblem(settings.Episode);

    /// <summary>Nur die Vorlagen, die eine Kategorie dieser Art benutzt.</summary>
    public static string? GetProblem(LibraryNamingSettings settings, MediaKind kind) => kind == MediaKind.Movie
        ? GetMovieProblem(settings.Movie)
        : GetShowFolderProblem(settings.ShowFolder) ?? GetSeasonFolderProblem(settings.SeasonFolder) ?? GetEpisodeProblem(settings.Episode);

    public static string? GetMovieProblem(string? template) => NameTemplate.GetProblem(template, MoviePlaceholders, "Titel");
    public static string? GetShowFolderProblem(string? template) => NameTemplate.GetProblem(template, ShowPlaceholders, "Serie");
    public static string? GetSeasonFolderProblem(string? template) => NameTemplate.GetProblem(template, SeasonPlaceholders, "Staffel");
    public static string? GetEpisodeProblem(string? template) => NameTemplate.GetProblem(template, EpisodePlaceholders, "Staffel", "Folge");

    [GeneratedRegex(@"\{folge(?::(?<format>0+))?\}", RegexOptions.IgnoreCase)]
    private static partial Regex EpisodeNumber();

    [GeneratedRegex(@"[\s,–-]*(\(\d+\)|\(?\b(teil|part)\s+\d+\)?)$", RegexOptions.IgnoreCase)]
    private static partial Regex PartNumber();
}
