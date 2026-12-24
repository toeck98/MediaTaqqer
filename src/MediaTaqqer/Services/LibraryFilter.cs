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
