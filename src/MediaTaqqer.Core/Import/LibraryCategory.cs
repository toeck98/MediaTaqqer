using MediaTaqqer.Core.Naming;
using MediaTaqqer.Core.Placement;

namespace MediaTaqqer.Core.Import;

/// <summary>Eine Bibliothek mit eigenem Namen, z. B. „Serien“, „Filme“ oder „Anime“. Sie beruht immer auf Serien oder Filmen.</summary>
public sealed class LibraryCategory
{
    /// <summary>Kennung wie „serien“. Ändert sich nie, auch wenn die Kategorie umbenannt wird.</summary>
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public MediaKind Kind { get; set; }

    /// <summary>Schlüssel eines Symbols, z. B. „anime“. Leer oder unbekannt heißt: das der Art. Die Bilder dazu kennt nur die Oberfläche.</summary>
    public string? Icon { get; set; }

    /// <summary>Schlüssel einer Farbe, z. B. „teal“. Leer oder unbekannt heißt: keine.</summary>
    public string? Color { get; set; }

    /// <summary>
    /// Unter jedem Ordner liegt je Titel ein Unterordner. Vorhandene Titel werden in allen gesucht, neue verteilt
    /// <see cref="Strategy"/>. Die Reihenfolge ist die Priorität.
    /// </summary>
    public List<CategoryFolder> Folders { get; set; } = [];

    /// <summary>Wohin neue Titel unter mehreren Ordnern kommen.</summary>
    public PlacementStrategy Strategy { get; set; }

    /// <summary>Name des Profils, nach dem Spuren geprüft werden. Einzelne Titel können abweichen.</summary>
    public string Profile { get; set; } = string.Empty;

    /// <summary>Eigene Vorlagen für Ordner und Dateien, <c>null</c> heißt: die globalen.</summary>
    public LibraryNamingSettings? Naming { get; set; }

    /// <summary>Sprache der Titel und Folgen, z. B. „en-US“. <c>null</c> heißt: die globale.</summary>
    public string? TitleLanguage { get; set; }

    /// <summary>Was der Eingang von selbst hierher sortiert. Ab Werk leer.</summary>
    public CategoryRules Rules { get; set; } = new();

    /// <summary>Auffangkategorie ihrer Art: Dorthin kommt, was nirgends sonst hingehört.</summary>
    public bool IsDefault { get; set; }

    public LibraryCategory Clone()
    {
        var copy = (LibraryCategory)MemberwiseClone();
        copy.Folders = Folders.Select(f => f.Clone()).ToList();
        copy.Naming = Naming == null ? null : Naming with { };
        copy.Rules = Rules.Clone();
        return copy;
    }
}

/// <summary>Ein Zielordner. Eigenes Objekt, damit spätere Angaben je Ordner keine neue Übernahme der Einstellungen brauchen.</summary>
public sealed class CategoryFolder
{
    public string Path { get; set; } = string.Empty;

    public CategoryFolder Clone() => (CategoryFolder)MemberwiseClone();
}
