using MediaTaqqer.Library.Catalog;

namespace MediaTaqqer.Services;

/// <summary>Was die Bibliothek auf Wunsch allein zeigt.</summary>
public enum LibraryFilter
{
    All,
    Missing,
    Duplicates,
    Violations,
    Unmatched,
    Unknown,
    WithoutId
}

public static class LibraryFilters
{
    /// <summary>
    /// Steht in der Adresse für Titel, die unter keinem eingestellten Ordner mehr liegen. Kennungen von Kategorien beginnen immer
    /// mit einem Buchstaben oder einer Ziffer.
    /// </summary>
    public const string WithoutCategory = "-";

    /// <summary>Adresse der Bibliothek mit dieser Auswahl.</summary>
    /// <param name="category">Kennung einer Kategorie, <see cref="WithoutCategory"/> oder <c>null</c> für alle.</param>
    public static string GetUrl(string? category = null, LibraryFilter filter = LibraryFilter.All)
    {
        var parts = new List<string>();
        if (category != null) parts.Add($"category={Uri.EscapeDataString(category)}");
        if (filter != LibraryFilter.All) parts.Add($"filter={filter}");
        return parts.Count == 0 ? "/library" : $"/library?{string.Join('&', parts)}";
    }

    /// <summary>Filter aus der Adresse. Ein unbekannter zeigt alles.</summary>
    public static LibraryFilter Parse(string? text) => Enum.TryParse<LibraryFilter>(text, true, out var filter) && Enum.IsDefined(filter) ? filter : LibraryFilter.All;

    public static bool Matches(TitleSummary title, LibraryFilter filter) => filter switch
    {
        LibraryFilter.Missing => title.MissingEpisodes > 0,
        LibraryFilter.Duplicates => title.Duplicates > 0 || title.SameTitle.Count > 0,
        LibraryFilter.Violations => title.FilesWithViolations > 0,
        LibraryFilter.Unmatched => !title.Title.IsMatched,
        LibraryFilter.Unknown => title.UnknownFiles > 0,
        LibraryFilter.WithoutId => !title.HasId,
        _ => true
    };

    public static string GetText(LibraryFilter filter) => filter switch
    {
        LibraryFilter.Missing => "Fehlende Folgen",
        LibraryFilter.Duplicates => "Dubletten",
        LibraryFilter.Violations => "Spuren passen nicht",
        LibraryFilter.Unmatched => "Nicht zugeordnet",
        LibraryFilter.Unknown => "Unklare Dateien",
        LibraryFilter.WithoutId => "Ohne ID im Ordnernamen",
        _ => "Alle"
    };
}
