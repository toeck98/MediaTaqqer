using MediaTaqqer.Core.Import;

namespace MediaTaqqer.Library.Settings;

/// <summary>
/// Übernimmt Einstellungen aus der Zeit vor den Kategorien und hält die alten Felder für den Rückweg aktuell. Ohne sie fände
/// v2.5.0 keine Zielordner vor, und das nächste Einlesen würde dort das ganze Verzeichnis leeren.
/// </summary>
internal static class CategoryMigration
{
    public const string ShowsId = "serien";
    public const string MoviesId = "filme";

    /// <summary>Ergänzt fehlende Kategorien und gleicht danach die alten Felder an. Mehrfacher Aufruf ändert nichts mehr.</summary>
    public static void Apply(AppSettings settings)
    {
        if (settings.Categories is not { Count: > 0 }) settings.Categories = CreateFromOldFields(settings);
        CategoryEditing.EnsureDefaults(settings.Categories);
        settings.Placement ??= new PlacementSettings();

        var categories = new CategorySet(settings.Categories);
        settings.Libraries = categories.GetFolders().Select(f => new LibrarySettings { Kind = f.Category.Kind, Path = f.Path }).ToList();
        settings.ShowProfile = categories.GetDefault(MediaKind.Show)?.Profile ?? settings.ShowProfile;
        settings.MovieProfile = categories.GetDefault(MediaKind.Movie)?.Profile ?? settings.MovieProfile;
    }

    /// <summary>
    /// Eine Kategorie je Art, auch ohne Ordner, sonst ginge ihr Profil verloren. Mehrere Serienordner bleiben zusammen, denn der
    /// zweite kann „Anime“ sein oder nur eine weitere Platte.
    /// </summary>
    public static List<LibraryCategory> CreateFromOldFields(AppSettings settings) =>
    [
        Create(settings, ShowsId, "Serien", MediaKind.Show, settings.ShowProfile),
        Create(settings, MoviesId, "Filme", MediaKind.Movie, settings.MovieProfile)
    ];

    private static LibraryCategory Create(AppSettings settings, string id, string name, MediaKind kind, string profile) => new()
    {
        Id = id,
        Name = name,
        Kind = kind,
        Folders = settings.Libraries.Where(l => l.Kind == kind && !string.IsNullOrWhiteSpace(l.Path)).Select(l => new CategoryFolder { Path = l.Path }).ToList(),
        Profile = profile,
        IsDefault = true
    };
}
