using MediaTaqqer.Core.Import;
using MediaTaqqer.Core.Media;
using MediaTaqqer.Library.Settings;

namespace MediaTaqqer.Library.Catalog;

/// <summary>Wie gut ein Ordner der Bibliothek einem Titel bei TMDb zugeordnet ist.</summary>
public enum TitleMatchState
{
    /// <summary>Kein Titel gefunden.</summary>
    Open,

    /// <summary>Vorschlag, der bestätigt werden sollte.</summary>
    Check,
    Sure,

    /// <summary>Von Hand festgelegt, bleibt bei jedem Einlesen erhalten.</summary>
    Manual
}

/// <summary>Eine Serie oder ein Film der Bibliothek.</summary>
public sealed record CatalogTitle
{
    public long Id { get; init; }
    public required MediaKind Kind { get; init; }

    /// <summary>Ordner des Titels. Bei Filmen, die lose in der Bibliothek liegen, die Datei selbst.</summary>
    public required string Path { get; init; }

    /// <summary>Titel laut TMDb, ohne Zuordnung der aus dem Ordnernamen.</summary>
    public required string Title { get; init; }
    public string OriginalTitle { get; init; } = string.Empty;
    public int? Year { get; init; }

    /// <summary>Zweistelliger Code, z. B. „ja“.</summary>
    public string? OriginalLanguage { get; init; }
    public int? TmdbId { get; init; }
    public string? ImdbId { get; init; }
    public int? TvdbId { get; init; }
    public string? PosterUrl { get; init; }
    public TitleMatchState MatchState { get; init; }

    /// <summary>Grund für <see cref="TitleMatchState.Open"/> oder <see cref="TitleMatchState.Check"/>.</summary>
    public string? Note { get; init; }

    /// <summary>Wann die Angaben zuletzt von TMDb kamen.</summary>
    public DateTimeOffset? RefreshedAt { get; init; }

    /// <summary>Sprache, in der Titel und Folgen geladen wurden. <c>null</c> bei Titeln aus der Zeit, als es nur die globale gab.</summary>
    public string? Language { get; init; }

    /// <summary>Stimmt die Sprache noch, die für den Ordner dieser Kategorie gilt?</summary>
    public bool IsInTitleLanguage(AppSettings settings, LibraryCategory? category) => Language == null
        ? settings.GetOwnTitleLanguage(category) == null
        : Language.Equals(settings.GetTitleLanguage(category), StringComparison.OrdinalIgnoreCase);

    public string DisplayName => Year == null ? Title : $"{Title} ({Year})";
    public bool IsMatched => MatchState is TitleMatchState.Sure or TitleMatchState.Manual;
    public bool IsLooseFile => Kind == MediaKind.Movie && Core.FileSystem.FileService.IsVideo(Path);
}

/// <summary>Eine Videodatei der Bibliothek mit ihren Spuren.</summary>
public sealed record CatalogFile
{
    public required string Path { get; init; }
    public required long SizeBytes { get; init; }
    public required DateTime ModifiedUtc { get; init; }

    /// <summary>Staffel laut Name, bei Filmen und nicht erkannten Folgen <c>null</c>.</summary>
    public int? Season { get; init; }
    public IReadOnlyList<int> Episodes { get; init; } = [];

    /// <summary>Teil eines Films auf mehreren Datenträgern.</summary>
    public int? DiscNumber { get; init; }

    /// <summary><c>null</c>, wenn die Datei nicht lesbar war.</summary>
    public MediaDetails? Details { get; init; }

    /// <summary>Dateinamen der Untertitel neben dem Video.</summary>
    public IReadOnlyList<string> Subtitles { get; init; } = [];

    public string FileName => System.IO.Path.GetFileName(Path);
}

/// <summary>Eine Folge, die es laut TMDb gibt.</summary>
public sealed record CatalogEpisode(int Season, int Number, string Title, DateTime? AirDate);

/// <summary>Ein Titel mit allem, was dazugehört.</summary>
public sealed record CatalogEntry(CatalogTitle Title, IReadOnlyList<CatalogFile> Files, IReadOnlyList<CatalogEpisode> Episodes);
