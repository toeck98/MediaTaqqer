using System.Text.RegularExpressions;

namespace MediaTaqqer.Core.Parsing;

/// <summary>Angaben aus Datei- und Ordnernamen zusammen.</summary>
/// <param name="Conflicts">Widersprüche zwischen Datei und Ordner im Klartext. Die Angabe der Datei hat Vorrang, ist dann aber unsicher.</param>
public sealed record ParsedMediaPath(ReleaseName Name, IReadOnlyList<string> Conflicts);

/// <summary>
/// Ergänzt, was der Dateiname nicht verrät, aus den Ordnern darüber: „Dark/Staffel 1/03 - Titel.mkv“ oder
/// „Dark.S01E03.German.1080p-GRP/grp-dark-103.mkv“.
/// </summary>
public static partial class MediaPathParser
{
    private const int MaxFolders = 3;

    private static readonly HashSet<string> ExtraFolders = new(StringComparer.OrdinalIgnoreCase)
    {
        "extras", "extra", "featurettes", "trailers", "trailer", "behind the scenes", "deleted scenes", "interviews", "scenes", "shorts", "clips",
        "bonus", "bonusmaterial", "making of", "backdrops", "theme-music"
    };

    private static readonly HashSet<string> NeutralFolders = new(StringComparer.OrdinalIgnoreCase)
    {
        "subs", "sub", "subtitles", "untertitel", "video_ts", "bdmv", "stream", "video", "videos"
    };

    [GeneratedRegex("^(specials?|season 0+|staffel 0+|s0+|ovas?|sonderfolgen)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SpecialsFolder();

    /// <summary>„03.mkv“, „03 - Titel.mkv“, „03. Titel.mkv“: gilt nur, wenn ein Ordner die Staffel nennt.</summary>
    [GeneratedRegex(@"^(?<first>\d{1,3})([-+](?<last>\d{1,3}))?(?=$|[ ._-])[ ._-]*", RegexOptions.CultureInvariant)]
    private static partial Regex LeadingNumber();

    /// <param name="folderNames">Ordner über der Datei, der nächste zuerst, höchstens bis zum Eingangsordner.</param>
    public static ParsedMediaPath Parse(string fileName, IEnumerable<string> folderNames)
    {
        var name = ReleaseNameParser.Parse(fileName);
        var conflicts = new List<string>();

        foreach (var folder in folderNames.Take(MaxFolders))
        {
            var folderName = folder.Trim();
            if (ExtraFolders.Contains(folderName)) name = name with { IsExtra = true };
            else if (folderName.Equals("sample", StringComparison.OrdinalIgnoreCase)) name = name with { IsSample = true };
            else if (NeutralFolders.Contains(folderName)) continue;
            else if (SpecialsFolder().IsMatch(folderName)) name = AddSeason(name, 0, fileName, conflicts);
            else name = Merge(name, ReleaseNameParser.Parse(folderName), fileName, conflicts);
        }

        return new ParsedMediaPath(name, conflicts);
    }

    private static ReleaseName Merge(ReleaseName file, ReleaseName folder, string fileName, List<string> conflicts)
    {
        if (folder.Season is { } season) file = AddSeason(file, season, fileName, conflicts);

        if (folder.Episodes.Count > 0)
        {
            if (file.Episodes.Count == 0 && file.AbsoluteEpisodes.Count == 0) file = file with { Episodes = folder.Episodes, EpisodeTitle = file.EpisodeTitle ?? folder.EpisodeTitle };
            else if (file.Episodes.Count > 0 && !file.Episodes.SequenceEqual(folder.Episodes))
            {
                conflicts.Add($"Der Dateiname nennt Folge {Join(file.Episodes)}, der Ordner Folge {Join(folder.Episodes)}.");
            }
        }

        if (file.Year is { } fileYear && folder.Year is { } folderYear && fileYear != folderYear)
        {
            conflicts.Add($"Der Dateiname nennt das Jahr {fileYear}, der Ordner {folderYear}.");
        }

        var (title, variants) = ChooseTitle(file, folder);
        return file with
        {
            Title = title,
            TitleVariants = variants,
            Year = file.Year ?? folder.Year,
            DiscNumber = file.DiscNumber ?? folder.DiscNumber,
            Resolution = file.Resolution ?? folder.Resolution,
            Source = file.Source == VideoSource.Unknown ? folder.Source : file.Source,
            Hdr = file.Hdr == HdrFormats.None ? folder.Hdr : file.Hdr,
            Languages = file.Languages.Count == 0 ? folder.Languages : file.Languages,
            SubtitleLanguages = file.SubtitleLanguages.Count == 0 ? folder.SubtitleLanguages : file.SubtitleLanguages,
            IncludesOriginalLanguage = file.IncludesOriginalLanguage || folder.IncludesOriginalLanguage,
            Edition = file.Edition ?? folder.Edition,
            IsRevised = file.IsRevised || folder.IsRevised,
            Group = file.Group ?? folder.Group,
            TmdbId = file.TmdbId ?? folder.TmdbId,
            TvdbId = file.TvdbId ?? folder.TvdbId,
            ImdbId = file.ImdbId ?? folder.ImdbId
        };
    }

    private static ReleaseName AddSeason(ReleaseName file, int season, string fileName, List<string> conflicts)
    {
        if (file.Season is { } own)
        {
            if (own != season) conflicts.Add($"Der Dateiname nennt Staffel {own}, der Ordner Staffel {season}.");
            return file;
        }

        // „Dark - 05.mkv“ im Staffelordner meint die fünfte Folge dieser Staffel, keine durchlaufende Nummer
        if (file.AbsoluteEpisodes.Count > 0) return file with { Season = season, Episodes = file.AbsoluteEpisodes, AbsoluteEpisodes = [] };
        if (file.Episodes.Count > 0) return file with { Season = season };

        var number = LeadingNumber().Match(Path.GetFileNameWithoutExtension(fileName));
        if (!number.Success) return file with { Season = season };

        var first = int.Parse(number.Groups["first"].Value);
        var last = number.Groups["last"].Success ? int.Parse(number.Groups["last"].Value) : first;
        var rest = ReleaseNameParser.Parse(fileName[number.Length..]);
        return file with
        {
            Season = season,
            Episodes = last >= first ? Enumerable.Range(first, last - first + 1).ToList() : [first],
            Title = string.Empty,
            TitleVariants = [],
            EpisodeTitle = rest.Title.Length > 0 && rest.Title.Any(char.IsLetter) ? rest.Title : null
        };
    }

    /// <summary>
    /// Szene-Veröffentlichungen kürzen den Dateinamen oft ab („grp-dark-103“), der Ordner trägt den vollen Namen. Er hat
    /// Vorrang, wenn er dieselbe Folge meint oder als Einziger ein Jahr nennt.
    /// </summary>
    private static (string Title, IReadOnlyList<string> Variants) ChooseTitle(ReleaseName file, ReleaseName folder)
    {
        if (folder.Title.Length == 0) return (file.Title, file.TitleVariants);

        var isReleaseFolder = folder.Episodes.Count > 0
            ? file.Season == folder.Season && file.Episodes.SequenceEqual(folder.Episodes)
            : !file.IsEpisode && !folder.IsEpisode && file.Year == null && folder.Year != null;
        var title = file.Title.Length == 0 || isReleaseFolder ? folder.Title : file.Title;
        var variants = file.TitleVariants.Concat(folder.TitleVariants).Append(file.Title).Append(folder.Title)
            .Where(v => v.Length > 0 && !v.Equals(title, StringComparison.OrdinalIgnoreCase))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        return (title, variants);
    }

    private static string Join(IReadOnlyList<int> numbers) => numbers.Count > 1 ? $"{numbers[0]}-{numbers[^1]}" : $"{numbers[0]}";
}
