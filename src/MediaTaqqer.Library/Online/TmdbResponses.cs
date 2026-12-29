using System.Text.Json.Serialization;

namespace MediaTaqqer.Library.Online;

// Antworten der TMDb-Schnittstelle, nur mit den benutzten Feldern. Die Namen folgen der Schnittstelle (snake_case).

internal sealed record TmdbPage<T>(List<T>? Results);

internal sealed record TmdbShowResult(
    int Id, string? Name, string? OriginalName, string? OriginalLanguage, double Popularity, DateTime? FirstAirDate,
    string? Overview, string? PosterPath, double VoteAverage);

internal sealed record TmdbMovieResult(
    int Id, string? Title, string? OriginalTitle, string? OriginalLanguage, double Popularity, DateTime? ReleaseDate,
    string? Overview, string? PosterPath, double VoteAverage);

internal sealed record TmdbShowResponse(
    int Id, string? Name, string? OriginalName, string? OriginalLanguage, DateTime? FirstAirDate, string? Overview, string? PosterPath,
    List<TmdbSeasonResult>? Seasons, TmdbExternalIds? ExternalIds, TmdbPage<TmdbAlternativeTitle>? AlternativeTitles, TmdbTranslations? Translations,
    List<TmdbGenre>? Genres);

internal sealed record TmdbMovieResponse(
    int Id, string? Title, string? OriginalTitle, string? OriginalLanguage, DateTime? ReleaseDate, int? Runtime, string? ImdbId,
    string? Overview, string? PosterPath, TmdbMovieAlternativeTitles? AlternativeTitles, TmdbTranslations? Translations, List<TmdbGenre>? Genres);

internal sealed record TmdbGenre(int Id);

internal sealed record TmdbSeasonResult(int SeasonNumber, string? Name, int EpisodeCount, DateTime? AirDate, string? Overview, string? PosterPath);

internal sealed record TmdbSeasonResponse(List<TmdbEpisodeResult>? Episodes);

internal sealed record TmdbEpisodeResult(int EpisodeNumber, string? Name, DateTime? AirDate, int? Runtime, string? Overview, double VoteAverage);

internal sealed record TmdbEpisodeGroupResult(string Id, string? Name, int Type, int EpisodeCount);

internal sealed record TmdbEpisodeGroupResponse(string Id, string? Name, int Type, List<TmdbEpisodeGroupPart>? Groups);

internal sealed record TmdbEpisodeGroupPart(int Order, List<TmdbGroupedEpisode>? Episodes);

internal sealed record TmdbGroupedEpisode(int Order, int SeasonNumber, int EpisodeNumber);

internal sealed record TmdbExternalIds(string? ImdbId, int? TvdbId);

internal sealed record TmdbMovieAlternativeTitles(List<TmdbAlternativeTitle>? Titles);

internal sealed record TmdbAlternativeTitle(string? Title);

internal sealed record TmdbTranslations(List<TmdbTranslation>? Translations);

internal sealed record TmdbTranslation(
    [property: JsonPropertyName("iso_639_1")] string? Language, [property: JsonPropertyName("iso_3166_1")] string? Country, TmdbTranslationData? Data);

/// <summary>Bei Serien heißt das Feld „name“, bei Filmen „title“.</summary>
internal sealed record TmdbTranslationData(string? Name, string? Title)
{
    [JsonIgnore]
    public string? AnyTitle => string.IsNullOrWhiteSpace(Name) ? Title : Name;
}

internal sealed record TmdbFindResponse(List<TmdbShowResult>? TvResults, List<TmdbMovieResult>? MovieResults);
