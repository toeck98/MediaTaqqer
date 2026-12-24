using MediaTaqqer.Core.Import;
using MediaTaqqer.Core.Media;
using MediaTaqqer.Library.Compliance;
using MediaTaqqer.Library.Settings;

namespace MediaTaqqer.Library.Catalog;

/// <summary>Die Profile, wie sie gerade gelten: Vorgabe je Art und Abweichungen je Titel.</summary>
public sealed class ProfileSet
{
    private readonly Dictionary<string, CompliancePreset> _profiles;
    private readonly Dictionary<(MediaKind Kind, int TmdbId), string> _titles;
    private readonly string _movie;
    private readonly string _show;

    internal ProfileSet(IEnumerable<CompliancePreset> profiles, AppSettings settings, Dictionary<(MediaKind Kind, int TmdbId), string> titles)
    {
        _profiles = profiles.DistinctBy(p => p.Name, StringComparer.OrdinalIgnoreCase).ToDictionary(p => p.Name, StringComparer.OrdinalIgnoreCase);
        (_movie, _show, _titles) = (settings.MovieProfile, settings.ShowProfile, titles);
    }

    public IReadOnlyCollection<string> Names => _profiles.Keys;

    public string GetDefaultName(MediaKind kind) => kind == MediaKind.Movie ? _movie : _show;

    /// <summary>Abweichendes Profil dieses Titels, sonst <c>null</c>.</summary>
    public string? GetOwnName(CatalogTitle title) => title.TmdbId is { } id ? _titles.GetValueOrDefault((title.Kind, id)) : null;

    /// <summary>Ein gelöschtes Profil fällt auf „Deutsch“ zurück, damit nie ungeprüft bleibt, was geprüft sein sollte.</summary>
    public CompliancePreset Get(CatalogTitle title) =>
        _profiles.GetValueOrDefault(GetOwnName(title) ?? GetDefaultName(title.Kind)) ?? _profiles[CompliancePreset.German];

    /// <summary>Sprache, die der Ton nach dem Profil haben soll.</summary>
    public string GetAudioLanguage(CatalogTitle title)
    {
        var language = Get(title).Rules.Find(r => r is { IsEnabled: true, Type: ComplianceRuleType.DefaultAudio })?.Language ?? "de";
        return language == ComplianceRule.OriginalLanguage ? title.OriginalLanguage ?? "de" : language;
    }
}
