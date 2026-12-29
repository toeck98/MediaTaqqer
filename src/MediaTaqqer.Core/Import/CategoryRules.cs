using System.Text.Json.Serialization;
using MediaTaqqer.Core.Media;

namespace MediaTaqqer.Core.Import;

/// <summary>
/// Was in eine Kategorie gehört, beschrieben durch höchstens zwei Angaben. Innerhalb einer Angabe genügt ein Treffer, sind
/// beide eingestellt, müssen beide zutreffen. Regeln gelten nur für neue Titel, danach zählt ihr Ordner.
/// </summary>
public sealed class CategoryRules
{
    /// <summary>Zweistellige Codes wie „ja“.</summary>
    public List<string> OriginalLanguages { get; set; } = [];

    /// <summary>Genre-IDs von TMDb, siehe <see cref="TmdbGenres"/>.</summary>
    public List<int> Genres { get; set; } = [];

    [JsonIgnore]
    public bool IsEmpty => OriginalLanguages.Count == 0 && Genres.Count == 0;

    /// <summary>
    /// Trifft die Regel zu? <c>null</c>, wenn das an einer Angabe hängt, die TMDb zu diesem Titel nicht hat. Eine leere Regel
    /// trifft nie zu.
    /// </summary>
    public bool? Matches(TitleInfo title)
    {
        if (IsEmpty) return false;

        bool? language = OriginalLanguages.Count == 0 ? true
            : string.IsNullOrWhiteSpace(title.OriginalLanguage) ? null
            : OriginalLanguages.Exists(l => IsSameLanguage(l, title.OriginalLanguage));
        bool? genre = Genres.Count == 0 ? true
            : title.Genres is not { Count: > 0 } known ? null
            : Genres.Exists(known.Contains);
        return language & genre;
    }

    /// <summary>Die Regel in Worten, z. B. „Originalsprache Japanisch und Genre Animation“.</summary>
    public string Describe(MediaKind kind) => Describe(kind, OriginalLanguages, Genres);

    /// <summary>Was an diesem Titel die Regel erfüllt.</summary>
    public string DescribeMatch(TitleInfo title) => Describe(
        title.Kind,
        OriginalLanguages.Where(l => title.OriginalLanguage != null && IsSameLanguage(l, title.OriginalLanguage)).ToList(),
        Genres.Where(g => title.Genres?.Contains(g) == true).ToList());

    private static string Describe(MediaKind kind, IReadOnlyCollection<string> languages, IReadOnlyCollection<int> genres)
    {
        var parts = new[]
        {
            languages.Count == 0 ? null : $"Originalsprache {string.Join(" oder ", languages.Select(TmdbLanguages.GetName))}",
            genres.Count == 0 ? null : $"Genre {string.Join(" oder ", genres.Select(g => TmdbGenres.GetName(kind, g)))}"
        };
        return string.Join(" und ", parts.Where(p => p != null));
    }

    private static bool IsSameLanguage(string first, string second) => LanguageCodes.Normalize(first) == LanguageCodes.Normalize(second);

    public CategoryRules Clone() => new() { OriginalLanguages = [.. OriginalLanguages], Genres = [.. Genres] };

    public override string ToString() => $"{string.Join(',', OriginalLanguages)}/{string.Join(',', Genres)}";
}
