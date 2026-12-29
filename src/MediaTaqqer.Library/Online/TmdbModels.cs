using MediaTaqqer.Core.Media;

namespace MediaTaqqer.Library.Online;

public record TmdbShowItem
{
    public int Id { get; init; }
    public string Name { get; init; } = string.Empty;
    public string OriginalName { get; init; } = string.Empty;
    public string? OriginalLanguage { get; init; }
    public double Popularity { get; init; }
    public DateTime? FirstAirDate { get; init; }
    public string Overview { get; init; } = string.Empty;
    public string? PosterPath { get; init; }
    public string? PosterUrl => string.IsNullOrWhiteSpace(PosterPath) ? null : $"https://image.tmdb.org/t/p/w200{PosterPath}";
    public double VoteAverage { get; init; }

    public string DisplayTitle => FirstAirDate.HasValue
        ? $"{Name} ({FirstAirDate.Value.Year})"
        : Name;
}

public record TmdbMovieItem
{
    public int Id { get; init; }
    public string Title { get; init; } = string.Empty;
    public string OriginalTitle { get; init; } = string.Empty;
    public string? OriginalLanguage { get; init; }
    public double Popularity { get; init; }
    public DateTime? ReleaseDate { get; init; }
    public string Overview { get; init; } = string.Empty;
    public string? PosterPath { get; init; }
    public string? PosterUrl => string.IsNullOrWhiteSpace(PosterPath) ? null : $"https://image.tmdb.org/t/p/w200{PosterPath}";
    public double VoteAverage { get; init; }

    public string DisplayTitle => ReleaseDate.HasValue
        ? $"{Title} ({ReleaseDate.Value.Year})"
        : Title;
}

/// <summary>Was eine Serie und ein Film gemeinsam haben.</summary>
public abstract record TmdbTitleDetails
{
    public int Id { get; init; }

    /// <summary>Titel in der eingestellten Sprache, sonst der Originaltitel.</summary>
    public string Title { get; init; } = string.Empty;
    public string OriginalTitle { get; init; } = string.Empty;

    /// <summary>Sprache, in der geladen wurde, z. B. „de-DE“.</summary>
    public string? Language { get; init; }

    /// <summary>Zweistelliger Code, z. B. „ja“.</summary>
    public string? OriginalLanguage { get; init; }

    /// <summary>Genre-IDs, <c>null</c>, wenn TMDb keine nennt.</summary>
    public IReadOnlyList<int>? Genres { get; init; }
    public IReadOnlyList<string> AlternativeTitles { get; init; } = [];
    public string? ImdbId { get; init; }
    public string Overview { get; init; } = string.Empty;
    public string? PosterPath { get; init; }
    public string? PosterUrl => string.IsNullOrWhiteSpace(PosterPath) ? null : $"https://image.tmdb.org/t/p/w200{PosterPath}";
    public abstract int? Year { get; }
}

public sealed record TmdbShowDetails : TmdbTitleDetails
{
    public DateTime? FirstAirDate { get; init; }
    public int? TvdbId { get; init; }
    public IReadOnlyList<TmdbSeasonItem> Seasons { get; init; } = [];
    public override int? Year => FirstAirDate?.Year;
}

public sealed record TmdbMovieDetails : TmdbTitleDetails
{
    public DateTime? ReleaseDate { get; init; }
    public TimeSpan? Runtime { get; init; }
    public override int? Year => ReleaseDate?.Year;
}

/// <summary>Eine andere Zählweise der Folgen, bei TMDb „Episode Group“ genannt.</summary>
public sealed record TmdbEpisodeOrder(string Id, string Name, bool IsAbsolute, int EpisodeCount)
{
    public string DisplayName => $"{Name} ({EpisodeCount} Folgen)";
}

/// <param name="Season">Staffel in dieser Zählweise, 0 für Specials.</param>
/// <param name="Number">Folge in dieser Zählweise, ab 1.</param>
/// <param name="StandardSeason">Staffel nach TMDb-Zählung.</param>
/// <param name="StandardNumber">Folge nach TMDb-Zählung.</param>
public sealed record TmdbOrderedEpisode(int Season, int Number, int StandardSeason, int StandardNumber);

public enum ExternalIdSource
{
    Imdb,
    Tvdb
}

public sealed record TmdbFindResult(int? ShowId, int? MovieId);

public record TmdbSeasonItem
{
    public int SeasonNumber { get; init; }
    public string Name { get; init; } = string.Empty;
    public int EpisodeCount { get; init; }
    public DateTime? AirDate { get; init; }
    public string Overview { get; init; } = string.Empty;
    public string? PosterPath { get; init; }
    public string? PosterUrl => string.IsNullOrWhiteSpace(PosterPath) ? null : $"https://image.tmdb.org/t/p/w200{PosterPath}";

    public string DisplayName => string.IsNullOrWhiteSpace(Name) || Name == $"Staffel {SeasonNumber}" || Name == $"Season {SeasonNumber}"
        ? $"Staffel {SeasonNumber:D2} ({EpisodeCount} Episoden)"
        : $"Staffel {SeasonNumber:D2} - {Name} ({EpisodeCount} Episoden)";
}

public record TmdbEpisodeItem
{
    public int EpisodeNumber { get; init; }
    public int SeasonNumber { get; init; }
    public string Title { get; init; } = string.Empty;

    /// <summary><c>false</c>, solange TMDb nur einen Platzhalter wie „Folge 5“ kennt.</summary>
    public bool HasRealTitle { get; init; } = true;
    public DateTime? AirDate { get; init; }
    public TimeSpan? Runtime { get; init; }
    public string Overview { get; init; } = string.Empty;
    public double VoteAverage { get; init; }

    public Episode ToEpisode() => new()
    {
        EpisodeNumber = EpisodeNumber,
        SeasonNumber = SeasonNumber,
        Title = Title,
        Source = EpisodeSource.Tmdb
    };
}

public class TmdbSelectionResult
{
    public string Title { get; set; } = string.Empty;
    public int? SeasonNumber { get; set; }
    public int? Year { get; set; }
    public string? PosterUrl { get; set; }
    public List<Episode> Episodes { get; set; } = [];
}
