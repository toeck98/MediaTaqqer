using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace MediaTaqqer.Core.Parsing;

/// <summary>
/// Liest Titel, Nummern und technische Angaben aus Datei- und Ordnernamen. Vorgehen: Erst die Folgenangabe und das Jahr suchen,
/// dann die technischen Angaben. Was davor steht, ist der Titel. Deutsche Schreibweisen („Staffel 1 Folge 3“, „DL“) sind
/// gleichberechtigt.
/// </summary>
public static partial class ReleaseNameParser
{
    private const RegexOptions Options = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture;

    private const string EpisodeWord = @"(folgen?|episoden?|episodes?|epi?s?|teil|part|f|e)";
    private const string SeasonWord = @"(staffel|season|saison|series)";
    private const string Joint = @" ?[-+&,] ?| und | bis | ?~ ?";

    /// <summary>S01E02, S01E02E03, S01E02-E05, S01 E02, S01E05a</summary>
    [GeneratedRegex(@"(?<![\p{L}\p{N}])s(?<season>\d{1,4}) ?[-x]? ?(e|ep|folge|episode)[ -]?(?<first>\d{1,4})((?<part>[a-d])(?![\p{L}\p{N}])|(?<more>( ?[-+&]? ?ep?|[-+&])(?<next>\d{1,4})(?![\dpi]))*)(?![\d])", Options)]
    private static partial Regex Standard();

    /// <summary>1x02, 1x02-03. Der Blick zurück und nach vorn hält Auflösungen wie 1280x720 heraus.</summary>
    [GeneratedRegex(@"(?<![\p{L}\p{N}])(?<season>\d{1,2})x(?<first>\d{1,3})(?<part>[a-d](?![\p{L}\p{N}]))?((-|x|-\d{1,2}x)(?<next>\d{1,3})(?![\dpi]))*(?![\p{L}\p{N}])", Options)]
    private static partial Regex Crossed();

    /// <summary>Staffel 1 Folge 3, 1. Staffel, Folge 3, Season 1 Episode 3-4</summary>
    [GeneratedRegex(@"(?<![\p{L}\p{N}])(" + SeasonWord + @" ?(?<season>\d{1,4})|(?<season>\d{1,2})[. ]{1,2}" + SeasonWord + @")[ ,\-–]*" + EpisodeWord + @" ?(?<first>\d{1,4})((" + Joint + @")(" + EpisodeWord + @" ?)?(?<next>\d{1,4})(?![\p{L}\p{N}]))*(?![\p{L}\p{N}])", Options)]
    private static partial Regex Spelled();

    /// <summary>Folge 3, Episode 12, Ep05, E05, auch ohne Staffel. „Teil“ gehört nicht dazu, das steht oft im Titel.</summary>
    [GeneratedRegex(@"(?<![\p{L}\p{N}])((folgen?|episoden?|episodes?) ?|(ep ?|e)(?=\d{2}))(?<first>\d{1,4})(v(?<version>\d))?((" + Joint + @")((folge|episode|ep|e) ?)?(?<next>\d{1,4})(?![\p{L}\p{N}]))*(?![\p{L}\p{N}])", Options)]
    private static partial Regex EpisodeOnly();

    /// <summary>S01, Staffel 1, 1. Staffel, Staffel 1-3, S01-S03</summary>
    [GeneratedRegex(@"(?<![\p{L}\p{N}])(s(?<season>\d{1,2}|(19|20)\d\d)( ?- ?s?(?<last>\d{1,2}))?|" + SeasonWord + @" ?(?<season>\d{1,4})((" + Joint + @")(?<last>\d{1,2}))?|(?<season>\d{1,2})[. ]{1,2}(staffel|season))(?![\p{L}\p{N}])", Options)]
    private static partial Regex SeasonOnly();

    [GeneratedRegex(@"(?<![\p{L}\p{N}])((?<year>(19|20)\d\d)[ -](?<month>0[1-9]|1[0-2])[ -](?<day>0[1-9]|[12]\d|3[01])|(?<day>0[1-9]|[12]\d|3[01])[ -](?<month>0[1-9]|1[0-2])[ -](?<year>(19|20)\d\d))(?![\p{L}\p{N}])", Options)]
    private static partial Regex Date();

    /// <summary>„Titel - 05“, „Titel - 05v2“, „Titel - 05-06“</summary>
    [GeneratedRegex(@"(?<=[ \]] ?[-–] ?| #)(?<first>\d{1,4})(v(?<version>\d))?(-(?<next>\d{1,4}))?(?= *($|[\[\(]| - ))", Options)]
    private static partial Regex Dashed();

    /// <summary>„[Gruppe] Titel 05 [1080p]“, nur bei Namen, die mit einer Gruppe in Klammern beginnen</summary>
    [GeneratedRegex(@"(?<=[ \[])(?<first>\d{1,4})(v(?<version>\d))?(-(?<next>\d{1,4}))?(?=\]| *($|[\[\(]))", Options)]
    private static partial Regex Trailing();

    [GeneratedRegex(@"(?<![\p{L}\p{N}])(?<open>[\(\[])?(?<year>(19|20)\d\d)(?(open)[\)\]]|(?![\p{L}\p{N}]))", Options)]
    private static partial Regex Years();

    [GeneratedRegex(@"(?<![\p{L}\p{N}])(cd|dis[ck]|dvd) ?(?<number>[1-9])(?![\p{L}\p{N}])|(?<=\d)d(?<number>0[1-9])(?![\p{L}\p{N}])", Options)]
    private static partial Regex Disc();

    [GeneratedRegex(@"[\[\{\(](?<kind>tmdb|tvdb|imdb)(id)?[-= ](?<id>(tt)?\d+)[\]\}\)]|(?<![\p{L}\p{N}])(?<kind>)(?<id>tt\d{7,9})(?![\p{L}\p{N}])", Options)]
    private static partial Regex Ids();

    [GeneratedRegex(@"\{edition[- ](?<name>[^}]+)\}", Options)]
    private static partial Regex NamedEdition();

    [GeneratedRegex(@"^\[(?<group>[^\]]+)\] ?", Options)]
    private static partial Regex LeadingGroup();

    [GeneratedRegex(@"-(?<group>[\p{L}\p{N}]{2,20})(\[[^\]]*\])?$", Options)]
    private static partial Regex TrailingGroup();

    [GeneratedRegex(@"(?<![\p{L}\p{N}])sample(?![\p{L}\p{N}])", Options)]
    private static partial Regex Sample();

    /// <summary>Endungen, an denen Jellyfin Zusatzmaterial erkennt, dazu eindeutige Bezeichnungen mit Leerzeichen</summary>
    [GeneratedRegex(@"(-(trailer|teaser|featurette|behindthescenes|deleted|deletedscene|interview|scene|short|clip|extra|other)| (trailer|teaser|featurette|making of|behind the scenes|deleted scenes?))s?\d*$", Options)]
    private static partial Regex Extra();

    [GeneratedRegex(@"(?<![\p{L}\p{N}])(specials?|sp|ova|oad|bonusfolge|sonderfolge)(?![\p{L}\p{N}])", Options)]
    private static partial Regex Special();

    /// <summary>Einzelne Buchstaben mit Punkten: S.H.I.E.L.D., S.W.A.T.</summary>
    [GeneratedRegex(@"(?<![\p{L}\p{N}])(\p{L}\.){2,}(\p{L}(?![\p{L}\p{N}])\.?)?", RegexOptions.CultureInvariant)]
    private static partial Regex Acronym();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Whitespace();

    private static readonly HashSet<string> KnownExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".mkv", ".mp4", ".avi", ".m4v", ".mov", ".wmv", ".ts", ".m2ts", ".mpg", ".mpeg", ".webm", ".flv", ".vob", ".ogm", ".divx", ".iso",
        ".srt", ".ass", ".ssa", ".sub", ".idx", ".sup", ".vtt", ".nfo", ".jpg", ".png"
    };

    /// <param name="name">Datei- oder Ordnername, mit oder ohne Endung, ohne Pfad.</param>
    public static ReleaseName Parse(string name)
    {
        var original = RemoveExtension(name).Normalize(NormalizationForm.FormC).Trim();

        // IDs und benannte Fassungen durch Leerzeichen gleicher Länge ersetzen, damit alle Positionen stimmen bleiben
        var ids = Ids().Matches(original);
        var edition = NamedEdition().Match(original);
        foreach (var known in ids.Append(edition).Where(m => m.Success)) original = Blank(original, known.Index, known.Length);

        var text = original.Replace('.', ' ').Replace('_', ' ');
        var leading = LeadingGroup().Match(text);
        var titleStart = leading.Success ? leading.Length : 0;

        var episode = FindEpisode(text, titleStart, leading.Success);
        var tagsStart = FindTags(text, Math.Max(titleStart + 1, episode?.End ?? 0));
        var year = FindYear(text, titleStart, episode, tagsStart);

        // Bei Filmen beginnen die Angaben hinter dem Jahr, davor zählt ein „German“ nur direkt am Jahr
        var titleEnd = Math.Min(episode?.Index ?? text.Length, Math.Min(year?.Index ?? text.Length, tagsStart));
        var (trimmedEnd, removedLanguage) = year is { IsBracketed: false } && episode == null && tagsStart < text.Length
            ? TrimSoftTags(text, titleStart, titleEnd)
            : (titleEnd, false);

        var title = CleanTitle(original, titleStart, trimmedEnd);
        var tags = GetDetails(text, episode, year, tagsStart, trimmedEnd);
        var (languages, subtitles) = ReleaseTags.GetLanguages(tags);

        // „Serie - Special Folge 1“: Das Wort steht dann am Ende des Titels
        var special = Special().Match(title);
        var isSpecial = episode is { Season: null, Episodes.Count: > 0 } && special.Success && special.Index + special.Length == title.Length;
        if (isSpecial) title = CleanTitle(title, 0, special.Index);

        return new ReleaseName
        {
            Title = title,
            TitleVariants = GetVariants(original, titleStart, titleEnd, year, removedLanguage, title),
            Year = year?.Value,
            Season = isSpecial ? 0 : episode?.Season,
            Episodes = episode is { IsAbsolute: false } ? episode.Episodes : [],
            AbsoluteEpisodes = episode is { IsAbsolute: true } ? episode.Episodes : [],
            EpisodePart = episode?.Part,
            EpisodeTitle = GetEpisodeTitle(original, text, episode, tagsStart),
            AirDate = episode?.Date,
            IsSeasonPack = episode?.IsSeasonPack ?? false,
            DiscNumber = Disc().Match(text, titleStart) is { Success: true } disc ? int.Parse(disc.Groups["number"].Value) : null,
            Resolution = ReleaseTags.GetResolution(tags),
            Source = ReleaseTags.GetSource(tags),
            Hdr = ReleaseTags.GetHdr(tags),
            Languages = languages,
            SubtitleLanguages = subtitles,
            IncludesOriginalLanguage = ReleaseTags.IncludesOriginalLanguage(tags),
            Edition = edition.Success ? edition.Groups["name"].Value.Trim() : ReleaseTags.GetEdition(tags),
            IsRevised = episode?.IsRevised == true || ReleaseTags.IsRevised(tags),
            Group = GetGroup(original, leading, tagsStart < text.Length),
            IsSample = Sample().IsMatch(text),
            IsExtra = Extra().IsMatch(text),
            TmdbId = GetId(ids, "tmdb"),
            TvdbId = GetId(ids, "tvdb"),
            ImdbId = ids.Select(m => m.Groups["id"].Value).FirstOrDefault(id => id.StartsWith("tt", StringComparison.OrdinalIgnoreCase))
        };
    }

    private sealed record EpisodeMatch(int Index, int End, int? Season, IReadOnlyList<int> Episodes)
    {
        public bool IsAbsolute { get; init; }
        public bool IsSeasonPack { get; init; }
        public bool IsRevised { get; init; }
        public char? Part { get; init; }
        public DateOnly? Date { get; init; }
    }

    private sealed record YearMatch(int Index, int End, int Value, bool IsBracketed);

    private static EpisodeMatch? FindEpisode(string text, int start, bool hasLeadingGroup)
    {
        foreach (var pattern in new[] { Standard(), Spelled(), Crossed() })
        {
            if (pattern.Match(text, start) is { Success: true } match)
            {
                return new EpisodeMatch(match.Index, match.Index + match.Length, Number(match, "season"), GetNumbers(match))
                {
                    Part = match.Groups["part"].Success ? char.ToLowerInvariant(match.Groups["part"].Value[0]) : null
                };
            }
        }

        if (Date().Match(text, start) is { Success: true } date && ToDate(date) is { } day)
        {
            return new EpisodeMatch(date.Index, date.Index + date.Length, null, []) { Date = day };
        }

        var season = SeasonOnly().Match(text, start);
        if (EpisodeOnly().Match(text, start) is { Success: true } single)
        {
            // „Staffel 2 … Folge 5“ mit Text dazwischen
            var index = season.Success ? Math.Min(season.Index, single.Index) : single.Index;
            return new EpisodeMatch(index, single.Index + single.Length, Number(season, "season"), GetNumbers(single))
            {
                IsAbsolute = !season.Success && hasLeadingGroup,
                IsRevised = single.Groups["version"].Success
            };
        }

        if (FindAbsolute(text, start, hasLeadingGroup) is { } absolute)
        {
            var episodes = GetNumbers(absolute);
            return season.Success && season.Index < absolute.Index
                ? new EpisodeMatch(season.Index, absolute.Index + absolute.Length, Number(season, "season"), episodes) { IsRevised = absolute.Groups["version"].Success }
                : new EpisodeMatch(TrimSeparators(text, start, absolute.Index), absolute.Index + absolute.Length, null, episodes)
                {
                    IsAbsolute = true,
                    IsRevised = absolute.Groups["version"].Success
                };
        }

        return season.Success
            ? new EpisodeMatch(season.Index, season.Index + season.Length, season.Groups["last"].Success ? null : Number(season, "season"), []) { IsSeasonPack = true }
            : null;
    }

    private static Match? FindAbsolute(string text, int start, bool hasLeadingGroup)
    {
        var patterns = hasLeadingGroup ? new[] { Dashed(), Trailing() } : [Dashed()];
        return patterns
            .SelectMany(p => p.Matches(text, start))
            .FirstOrDefault(m => m.Index > start && !IsPlausibleYear(int.Parse(m.Groups["first"].Value)) && !ReleaseTags.IsTag(m.Value));
    }

    private static List<int> GetNumbers(Match match)
    {
        var first = int.Parse(match.Groups["first"].Value);
        var further = match.Groups["next"].Captures.Select(c => int.Parse(c.Value)).ToList();
        if (further.Count == 0) return [first];

        // „E01-E04“ meint alle dazwischen. Zahlen, die nicht aufsteigen, gehören nicht zur Folge
        var last = further[^1];
        return last > first && last - first < 50 ? Enumerable.Range(first, last - first + 1).ToList() : [first];
    }

    private static int? Number(Match match, string group) =>
        match.Groups[group] is { Success: true } value ? int.Parse(value.Value) : null;

    private static DateOnly? ToDate(Match match)
    {
        var text = $"{match.Groups["year"].Value}-{match.Groups["month"].Value}-{match.Groups["day"].Value}";
        return DateOnly.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) ? date : null;
    }

    /// <summary>Beginn der technischen Angaben: die erste feste Angabe und alle weichen, die direkt davor stehen.</summary>
    private static int FindTags(string text, int from)
    {
        if (from >= text.Length) return text.Length;

        var match = ReleaseTags.Fixed().Match(text, from);
        var start = match.Success ? match.Index : text.Length;
        if (!match.Success)
        {
            // Ohne feste Angabe zählt nur, was wie „… German DL“ am Ende steht, und nur wenn mehr als ein Wort übrig bleibt
            var soft = ReleaseTags.Soft().Matches(text, from);
            if (soft.Count < 2 || soft[^1].Index + soft[^1].Length < text.TrimEnd(' ', ')', ']').Length) return text.Length;
        }

        return TrimSoftTags(text, from, start).End;
    }

    private static (int End, bool RemovedAny) TrimSoftTags(string text, int from, int end)
    {
        var removed = false;
        while (end > from && ReleaseTags.SoftAtEnd().Match(text[from..end]) is { Success: true } soft)
        {
            // Der Titel darf nicht ganz verschwinden
            if (soft.Index == 0 && from == 0) break;
            end = from + soft.Index;
            removed = true;
        }

        return (end, removed);
    }

    private static YearMatch? FindYear(string text, int start, EpisodeMatch? episode, int tagsStart)
    {
        var limit = Math.Min(episode?.Index ?? text.Length, tagsStart);
        var candidates = Years().Matches(text)
            .Where(m => m.Index >= start && m.Index < limit)
            .Select(m => new YearMatch(m.Index, m.Index + m.Length, int.Parse(m.Groups["year"].Value), m.Groups["open"].Success))
            .Where(y => IsPlausibleYear(y.Value) && text[start..y.Index].Any(char.IsLetterOrDigit))
            .ToList();
        return candidates.FindLast(y => y.IsBracketed) ?? candidates.LastOrDefault();
    }

    private static bool IsPlausibleYear(int value) => value >= 1900 && value <= DateTime.UtcNow.Year + 1;

    /// <summary>Alle Bereiche mit technischen Angaben. Titel und Folgentitel bleiben draußen, dort meint „German“ etwas anderes.</summary>
    private static string GetDetails(string text, EpisodeMatch? episode, YearMatch? year, int tagsStart, int titleEnd)
    {
        var parts = new List<string>();
        var titleLimit = Math.Min(episode?.Index ?? text.Length, year?.Index ?? text.Length);
        if (titleEnd < titleLimit) parts.Add(text[titleEnd..Math.Min(titleLimit, text.Length)]);
        if (year != null && episode != null && year.End < episode.Index) parts.Add(text[year.End..episode.Index]);
        if (year != null && episode == null) parts.Add(text[year.End..]);
        else if (tagsStart < text.Length) parts.Add(text[tagsStart..]);
        if (episode is { IsSeasonPack: true }) parts.Add(text[episode.End..]);
        return string.Join(" | ", parts);
    }

    private static string? GetEpisodeTitle(string original, string text, EpisodeMatch? episode, int tagsStart)
    {
        if (episode == null || episode.IsSeasonPack || tagsStart <= episode.End) return null;

        var end = tagsStart;
        var bracket = text.IndexOfAny(['[', '('], episode.End, tagsStart - episode.End);
        if (bracket >= 0 && ReleaseTags.Soft().IsMatch(text, bracket)) end = bracket;

        var title = CleanTitle(original, episode.End, end);
        return title.Any(char.IsLetterOrDigit) ? title : null;
    }

    private static List<string> GetVariants(
        string original, int start, int titleEnd, YearMatch? year, bool removedLanguage, string title)
    {
        var variants = new List<string>();
        if (removedLanguage) variants.Add(CleanTitle(original, start, titleEnd));
        if (year is { IsBracketed: false }) variants.Add(CleanTitle(original, start, year.End));

        // „Titel aka Anderer Titel“
        foreach (var separator in new[] { " aka ", " a k a " })
        {
            var index = title.IndexOf(separator, StringComparison.OrdinalIgnoreCase);
            if (index > 0) variants.AddRange([title[..index].Trim(), title[(index + separator.Length)..].Trim()]);
        }

        return variants.Where(v => v.Length > 0 && v != title).Distinct().ToList();
    }

    private static string CleanTitle(string original, int start, int end)
    {
        if (end <= start) return string.Empty;

        var part = original[start..end];

        // Mit Leerzeichen im Namen ist ein Punkt Teil des Titels („Dr. House“), sonst ist er der Trenner
        if (!part.Trim().Contains(' '))
        {
            var acronyms = Acronym().Matches(part);
            var builder = new StringBuilder(part.Replace('.', ' '));
            foreach (Match acronym in acronyms)
            {
                for (var i = acronym.Index; i < acronym.Index + acronym.Length; i++) builder[i] = part[i];
            }

            part = builder.ToString();

            // „S.W.A.T.S01“: Der letzte Punkt trennt und gehört zugleich zur Abkürzung
            foreach (Match acronym in acronyms.Reverse())
            {
                var after = acronym.Index + acronym.Length;
                if (after < part.Length && part[after] != ' ') part = part.Insert(after, " ");
            }
        }

        part = part.Replace('_', ' ');
        part = Whitespace().Replace(part, " ").Trim(' ', '-', '–', ',', '[', '(', '{', '+', '~', '#');
        return part.TrimEnd().EndsWith(')') && !part.Contains('(') ? part.TrimEnd(')', ' ') : part;
    }

    private static string? GetGroup(string original, Match leading, bool hasTags)
    {
        if (leading.Success) return leading.Groups["group"].Value.Trim();
        if (!hasTags) return null;

        var match = TrailingGroup().Match(original);
        if (!match.Success) return null;

        // „WEB-DL“ und „DTS-HD“ am Ende sind keine Gruppen
        var group = match.Groups["group"].Value;
        var before = original[..match.Index];
        var lastWord = before[(before.LastIndexOfAny(['.', ' ', '_', '-', '[', '(']) + 1)..];
        return ReleaseTags.IsTag($"{lastWord}-{group}") || ReleaseTags.IsTag(group) ? null : group;
    }

    private static int? GetId(IEnumerable<Match> ids, string kind) =>
        ids.Where(m => m.Groups["kind"].Value.Equals(kind, StringComparison.OrdinalIgnoreCase))
            .Select(m => int.TryParse(m.Groups["id"].Value, out var id) ? id : (int?)null)
            .FirstOrDefault(id => id != null);

    private static string RemoveExtension(string name)
    {
        var extension = Path.GetExtension(name);
        return KnownExtensions.Contains(extension) ? name[..^extension.Length] : name;
    }

    private static int TrimSeparators(string text, int start, int index)
    {
        while (index > start && text[index - 1] is ' ' or '-' or '–' or '#' or '[') index--;
        return index;
    }

    private static string Blank(string text, int index, int length) => string.Concat(text.AsSpan(0, index), new string(' ', length), text.AsSpan(index + length));
}
