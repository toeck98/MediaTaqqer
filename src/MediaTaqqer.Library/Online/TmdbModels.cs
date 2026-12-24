using MediaTaqqer.Core.Media;

namespace MediaTaqqer.Library.Online;

public record TmdbShowItem
{
    public int Id { get; init; }
    public string Name { get; init; } = string.Empty;
    public string OriginalName { get; init; } = string.Empty;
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
    public DateTime? ReleaseDate { get; init; }
    public string Overview { get; init; } = string.Empty;
    public string? PosterPath { get; init; }
    public string? PosterUrl => string.IsNullOrWhiteSpace(PosterPath) ? null : $"https://image.tmdb.org/t/p/w200{PosterPath}";
    public double VoteAverage { get; init; }

    public string DisplayTitle => ReleaseDate.HasValue
        ? $"{Title} ({ReleaseDate.Value.Year})"
        : Title;
}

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
    public DateTime? AirDate { get; init; }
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
