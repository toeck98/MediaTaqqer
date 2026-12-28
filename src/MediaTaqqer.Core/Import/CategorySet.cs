using MediaTaqqer.Core.FileSystem;

namespace MediaTaqqer.Core.Import;

/// <summary>Ein Zielordner mit seiner Kategorie.</summary>
/// <param name="Path">Wie eingestellt, z. B. als Schlüssel für die Pfadzuordnung von Jellyfin.</param>
public sealed record LibraryFolder(LibraryCategory Category, string Path)
{
    /// <summary>Normalisierter Pfad zum Vergleichen.</summary>
    public string Root { get; } = PathText.Normalize(Path);
}

/// <summary>
/// Die eingestellten Kategorien zum Nachschlagen. Welche für einen Titel gilt, sagt allein der Ordner, unter dem er liegt. Eine
/// Momentaufnahme: Spätere Änderungen an den Ordnern der Kategorien wirken sich nicht aus.
/// </summary>
public sealed class CategorySet
{
    /// <summary>Auffangkategorien stehen vorn, sonst gilt die eingestellte Reihenfolge.</summary>
    private readonly List<LibraryCategory> _categories;
    private readonly List<LibraryFolder> _folders;

    public CategorySet(IEnumerable<LibraryCategory> categories)
    {
        Categories = categories.ToList();
        _categories = Categories.OrderByDescending(c => c.IsDefault).ToList();
        _folders = _categories
            .SelectMany(c => c.Folders.Where(f => !string.IsNullOrWhiteSpace(f.Path)).Select(f => new LibraryFolder(c, f.Path)))
            .ToList();
    }

    /// <summary>Alle Kategorien in der eingestellten Reihenfolge, auch die ohne Ordner.</summary>
    public IReadOnlyList<LibraryCategory> Categories { get; }

    /// <summary>Kategorien mit mindestens einem Ordner in der eingestellten Reihenfolge, auf Wunsch nur die einer Art.</summary>
    public List<LibraryCategory> GetUsable(MediaKind? kind = null) =>
        Categories.Where(c => (kind == null || c.Kind == kind) && _folders.Exists(f => f.Category == c)).ToList();

    /// <summary>Alle Zielordner. Noch leere Einträge fehlen.</summary>
    public IReadOnlyList<LibraryFolder> GetFolders() => _folders;

    /// <summary>Zielordner einer Art. Neue Titel kommen in den ersten.</summary>
    public List<LibraryFolder> GetFolders(MediaKind kind) => _folders.Where(f => f.Category.Kind == kind).ToList();

    public LibraryCategory? FindById(string id) => _categories.Find(c => c.Id == id);

    /// <summary>Kategorie, unter deren Ordner der Pfad liegt, sonst <c>null</c>.</summary>
    public LibraryCategory? FindByPath(string path) => FindFolder(path)?.Category;

    /// <summary>
    /// Kategorie eines eingelesenen Titels, gesucht nur unter denen seiner Art. <c>null</c>, wenn sein Ordner inzwischen zu keiner
    /// davon gehört.
    /// </summary>
    public LibraryCategory? FindByPath(string path, MediaKind kind) => Find(path, _folders.Where(f => f.Category.Kind == kind))?.Category;

    /// <summary>Liegen Zielordner ineinander, gilt der innere. Ist einer mehrfach eingetragen, gilt der erste Eintrag.</summary>
    public LibraryFolder? FindFolder(string path) => Find(path, _folders);

    private static LibraryFolder? Find(string path, IEnumerable<LibraryFolder> folders)
    {
        var normalized = PathText.Normalize(path);
        return folders.Where(f => PathText.IsEqualOrBelow(normalized, f.Root)).MaxBy(f => f.Root.Length);
    }

    /// <summary>Auffangkategorie der Art. Ist keine festgelegt, gilt die erste, <c>null</c> ohne Kategorie dieser Art.</summary>
    public LibraryCategory? GetDefault(MediaKind kind) => _categories.Find(c => c.Kind == kind);
}
