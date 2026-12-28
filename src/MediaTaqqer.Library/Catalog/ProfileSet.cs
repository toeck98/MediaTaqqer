using MediaTaqqer.Core.Import;
using MediaTaqqer.Core.Media;
using MediaTaqqer.Library.Compliance;

namespace MediaTaqqer.Library.Catalog;

/// <summary>Die Profile, wie sie gerade gelten: Vorgabe je Kategorie und Abweichungen je Titel.</summary>
public sealed class ProfileSet
{
    private readonly Dictionary<string, CompliancePreset> _profiles;
    private readonly Dictionary<(MediaKind Kind, int TmdbId), string> _titles;
    private readonly CategorySet _categories;

    internal ProfileSet(IEnumerable<CompliancePreset> profiles, CategorySet categories, Dictionary<(MediaKind Kind, int TmdbId), string> titles)
    {
        _profiles = profiles.DistinctBy(p => p.Name, StringComparer.OrdinalIgnoreCase).ToDictionary(p => p.Name, StringComparer.OrdinalIgnoreCase);
        (_categories, _titles) = (categories, titles);
    }

    public IReadOnlyCollection<string> Names => _profiles.Keys;

    /// <summary>
    /// Kategorie, deren Profil für den Titel vorgegeben ist: die, in deren Ordner er liegt. Passt keine, weil sich die Ordner seit
    /// dem Einlesen geändert haben, gilt die Auffangkategorie.
    /// </summary>
    public LibraryCategory? GetDefaultCategory(CatalogTitle title) => _categories.FindByPath(title.Path, title.Kind) ?? _categories.GetDefault(title.Kind);

    /// <summary>Profil dieser Kategorie. Nennt sie keines, gilt „Deutsch“.</summary>
    public string GetDefaultName(CatalogTitle title) => GetDefaultCategory(title) is { Profile.Length: > 0 } category ? category.Profile : CompliancePreset.German;

    /// <summary>Abweichendes Profil dieses Titels, sonst <c>null</c>.</summary>
    public string? GetOwnName(CatalogTitle title) => title.TmdbId is { } id ? _titles.GetValueOrDefault((title.Kind, id)) : null;

    /// <summary>Ein gelöschtes Profil fällt auf „Deutsch“ zurück, damit nie ungeprüft bleibt, was geprüft sein sollte.</summary>
    public CompliancePreset Get(CatalogTitle title) =>
        _profiles.GetValueOrDefault(GetOwnName(title) ?? GetDefaultName(title)) ?? _profiles[CompliancePreset.German];

    /// <summary>Sprache, die der Ton nach dem Profil haben soll.</summary>
    public string GetAudioLanguage(CatalogTitle title)
    {
        var language = Get(title).Rules.Find(r => r is { IsEnabled: true, Type: ComplianceRuleType.DefaultAudio })?.Language ?? "de";
        return language == ComplianceRule.OriginalLanguage ? title.OriginalLanguage ?? "de" : language;
    }
}
