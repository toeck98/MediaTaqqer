using MediaTaqqer.Core.Import;
using MediaTaqqer.Library.Compliance;

namespace MediaTaqqer.Library.Settings;

/// <summary>Starthilfe für eine neue Kategorie. Was sie einträgt, lässt sich danach frei ändern.</summary>
/// <param name="Name">Vorgeschlagener Name, leer beim Anfang ohne Vorgaben.</param>
/// <param name="Kind"><c>null</c> lässt die eingestellte Art stehen.</param>
public sealed record CategoryTemplate(
    string Key, string Label, string Name, MediaKind? Kind, string? Icon, string Profile, IReadOnlyList<string> OriginalLanguages, IReadOnlyList<int> Genres)
{
    /// <summary>Trägt die Vorgaben ein. Ein selbst gewählter Name, die Ordner und die Farbe bleiben.</summary>
    public void ApplyTo(LibraryCategory category)
    {
        if (string.IsNullOrWhiteSpace(category.Name) || CategoryTemplates.All.Any(t => t.Name == category.Name)) category.Name = Name;
        category.Kind = Kind ?? category.Kind;
        category.Icon = Icon;
        category.Profile = Profile;
        category.Rules = new CategoryRules { OriginalLanguages = [.. OriginalLanguages], Genres = [.. Genres] };
    }
}

public static class CategoryTemplates
{
    public static CategoryTemplate Empty { get; } = new("empty", "Leer", string.Empty, null, null, CompliancePreset.German, [], []);

    public static IReadOnlyList<CategoryTemplate> All { get; } =
    [
        Empty,
        new("anime", "Anime", "Anime", MediaKind.Show, "anime", CompliancePreset.Anime, ["ja"], [TmdbGenres.Animation]),
        new("anime-movies", "Anime Filme", "Anime Filme", MediaKind.Movie, "anime", CompliancePreset.Anime, ["ja"], [TmdbGenres.Animation]),
        new("documentaries", "Dokus", "Dokus", MediaKind.Show, "nature", CompliancePreset.German, [], [TmdbGenres.Documentary])
    ];
}
