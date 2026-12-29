using MediaTaqqer.Library.Settings;

namespace MediaTaqqer.Library.Online;

/// <summary>Serien, Filme und Folgen von TMDb.</summary>
public class TMDbService(SettingsService settingsService, IHttpClientFactory httpClientFactory, OnlineCache? cache = null)
{
    public const string HttpClientName = "tmdb";

    private readonly TmdbClient _client = new(httpClientFactory, cache);

    public async Task<bool> HasApiKeyAsync()
    {
        var settings = await settingsService.GetSettingsAsync();
        return !string.IsNullOrWhiteSpace(settings.TmdbApiKey);
    }

    public bool HasApiKey => HasApiKeyAsync().GetAwaiter().GetResult();

    /// <summary>Prüft einen API-Key mit einer echten Anfrage. Kehrt nur zurück, wenn TMDb den Key annimmt.</summary>
    /// <exception cref="TmdbException">Der Key fehlt, wird abgelehnt oder TMDb ist nicht erreichbar.</exception>
    public async Task CheckApiKeyAsync(string apiKey, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(apiKey)) throw new TmdbException("Es ist kein API-Key eingetragen.");

        await _client.GetAsync<object>("configuration", apiKey.Trim(), [], useCache: false, ct);
    }

    private async Task<T> GetAsync<T>(string path, CancellationToken ct, params (string Name, string? Value)[] parameters) where T : class
    {
        var apiKey = (await settingsService.GetSettingsAsync()).TmdbApiKey;
        if (string.IsNullOrWhiteSpace(apiKey)) throw new TmdbException("Kein TMDb API-Key hinterlegt.");

        return await _client.GetAsync<T>(path, apiKey.Trim(), parameters, useCache: true, ct);
    }

    /// <param name="year">Schränkt auf Serien ein, die in diesem Jahr begonnen haben.</param>
    public async Task<List<TmdbShowItem>> SearchTvShowsAsync(string query, string? language = null, int? year = null, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(query)) return [];

        var lang = await GetLanguageAsync(language);
        var results = await GetAsync<TmdbPage<TmdbShowResult>>("search/tv", ct, ("query", query.Trim()), ("language", lang), ("first_air_date_year", year?.ToString()));

        return (results.Results ?? []).Select(r => new TmdbShowItem
        {
            Id = r.Id,
            Name = r.Name ?? string.Empty,
            OriginalName = r.OriginalName ?? string.Empty,
            OriginalLanguage = r.OriginalLanguage,
            Popularity = r.Popularity,
            FirstAirDate = r.FirstAirDate,
            Overview = r.Overview ?? string.Empty,
            PosterPath = r.PosterPath,
            VoteAverage = r.VoteAverage
        }).ToList();
    }

    /// <param name="year">Erscheinungsjahr.</param>
    public async Task<List<TmdbMovieItem>> SearchMoviesAsync(string query, string? language = null, int? year = null, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(query)) return [];

        var lang = await GetLanguageAsync(language);
        var results = await GetAsync<TmdbPage<TmdbMovieResult>>("search/movie", ct, ("query", query.Trim()), ("language", lang), ("year", year?.ToString()));

        return (results.Results ?? []).Select(r => new TmdbMovieItem
        {
            Id = r.Id,
            Title = r.Title ?? string.Empty,
            OriginalTitle = r.OriginalTitle ?? string.Empty,
            OriginalLanguage = r.OriginalLanguage,
            Popularity = r.Popularity,
            ReleaseDate = r.ReleaseDate,
            Overview = r.Overview ?? string.Empty,
            PosterPath = r.PosterPath,
            VoteAverage = r.VoteAverage
        }).ToList();
    }

    /// <summary>Eine Serie mit allen bekannten Titeln, IDs und Staffeln.</summary>
    public async Task<TmdbShowDetails> GetTvShowAsync(int tvShowId, string? language = null, CancellationToken ct = default)
    {
        var lang = await GetLanguageAsync(language);
        var show = await GetAsync<TmdbShowResponse>(
            $"tv/{tvShowId}", ct, ("language", lang), ("append_to_response", "external_ids,alternative_titles,translations"));

        return new TmdbShowDetails
        {
            Id = show.Id,
            Language = lang,
            Title = ChooseTitle(show.Name, show.OriginalName, show.OriginalLanguage, lang, show.Translations?.Translations),
            OriginalTitle = show.OriginalName ?? string.Empty,
            OriginalLanguage = show.OriginalLanguage,
            Genres = GetGenres(show.Genres),
            AlternativeTitles = CollectTitles(show.AlternativeTitles?.Results, show.Translations?.Translations, show.Name),
            FirstAirDate = show.FirstAirDate,
            ImdbId = show.ExternalIds?.ImdbId,
            TvdbId = show.ExternalIds?.TvdbId,
            Overview = show.Overview ?? string.Empty,
            PosterPath = show.PosterPath,
            Seasons = (show.Seasons ?? [])
                .OrderBy(s => s.SeasonNumber)
                .Select(s => new TmdbSeasonItem
                {
                    SeasonNumber = s.SeasonNumber,
                    Name = s.Name ?? string.Empty,
                    EpisodeCount = s.EpisodeCount,
                    AirDate = s.AirDate,
                    Overview = s.Overview ?? string.Empty,
                    PosterPath = s.PosterPath
                }).ToList()
        };
    }

    public async Task<TmdbMovieDetails> GetMovieAsync(int movieId, string? language = null, CancellationToken ct = default)
    {
        var lang = await GetLanguageAsync(language);
        var movie = await GetAsync<TmdbMovieResponse>(
            $"movie/{movieId}", ct, ("language", lang), ("append_to_response", "alternative_titles,translations"));

        return new TmdbMovieDetails
        {
            Id = movie.Id,
            Language = lang,
            Title = ChooseTitle(movie.Title, movie.OriginalTitle, movie.OriginalLanguage, lang, movie.Translations?.Translations),
            OriginalTitle = movie.OriginalTitle ?? string.Empty,
            OriginalLanguage = movie.OriginalLanguage,
            Genres = GetGenres(movie.Genres),
            AlternativeTitles = CollectTitles(movie.AlternativeTitles?.Titles, movie.Translations?.Translations, movie.Title),
            ReleaseDate = movie.ReleaseDate,
            Runtime = movie.Runtime is > 0 and var minutes ? TimeSpan.FromMinutes(minutes) : null,
            ImdbId = movie.ImdbId,
            Overview = movie.Overview ?? string.Empty,
            PosterPath = movie.PosterPath
        };
    }

    public async Task<List<TmdbSeasonItem>> GetTvShowSeasonsAsync(int tvShowId, string? language = null, CancellationToken ct = default) =>
        [.. (await GetTvShowAsync(tvShowId, language, ct)).Seasons];

    /// <summary>Folgen einer Staffel. Fehlt ein Titel in der gewünschten Sprache, gilt der Originaltitel.</summary>
    public async Task<List<TmdbEpisodeItem>> GetSeasonEpisodesAsync(int tvShowId, int seasonNumber, string? language = null, CancellationToken ct = default)
    {
        var lang = await GetLanguageAsync(language);
        var episodes = await LoadSeasonAsync(tvShowId, seasonNumber, lang, ct);
        if (episodes.All(e => e.HasRealTitle)) return episodes;

        var show = await GetTvShowAsync(tvShowId, lang, ct);
        if (string.IsNullOrEmpty(show.OriginalLanguage) || IsLanguage(lang, show.OriginalLanguage)) return episodes;

        var originals = (await LoadSeasonAsync(tvShowId, seasonNumber, show.OriginalLanguage, ct))
            .Where(e => e.HasRealTitle)
            .ToDictionary(e => e.EpisodeNumber);
        return episodes
            .Select(e => !e.HasRealTitle && originals.TryGetValue(e.EpisodeNumber, out var original) ? e with { Title = original.Title, HasRealTitle = true } : e)
            .ToList();
    }

    private async Task<List<TmdbEpisodeItem>> LoadSeasonAsync(int tvShowId, int seasonNumber, string language, CancellationToken ct)
    {
        var season = await GetAsync<TmdbSeasonResponse>($"tv/{tvShowId}/season/{seasonNumber}", ct, ("language", language));

        return (season.Episodes ?? [])
            .DistinctBy(e => e.EpisodeNumber)
            .OrderBy(e => e.EpisodeNumber)
            .Select(e => new TmdbEpisodeItem
            {
                EpisodeNumber = e.EpisodeNumber,
                SeasonNumber = seasonNumber,
                Title = string.IsNullOrWhiteSpace(e.Name) ? $"Episode {e.EpisodeNumber}" : e.Name,
                HasRealTitle = TmdbTitles.IsReal(e.Name),
                AirDate = e.AirDate,
                Runtime = e.Runtime is > 0 and var minutes ? TimeSpan.FromMinutes(minutes) : null,
                Overview = e.Overview ?? string.Empty,
                VoteAverage = e.VoteAverage
            }).ToList();
    }

    /// <summary>Andere Zählweisen einer Serie, z. B. DVD-Reihenfolge oder durchlaufend.</summary>
    public async Task<List<TmdbEpisodeOrder>> GetEpisodeOrdersAsync(int tvShowId, CancellationToken ct = default)
    {
        const int absolute = 2;
        var groups = await GetAsync<TmdbPage<TmdbEpisodeGroupResult>>($"tv/{tvShowId}/episode_groups", ct);
        return (groups.Results ?? []).Select(g => new TmdbEpisodeOrder(g.Id, g.Name ?? g.Id, g.Type == absolute, g.EpisodeCount)).ToList();
    }

    /// <summary>Alle Folgen einer Zählweise mit ihrer Nummer nach TMDb.</summary>
    public async Task<List<TmdbOrderedEpisode>> GetOrderedEpisodesAsync(string orderId, CancellationToken ct = default)
    {
        var order = await GetAsync<TmdbEpisodeGroupResponse>($"tv/episode_group/{Uri.EscapeDataString(orderId)}", ct);

        // Die Folgen zählen ab 0, die Staffeln tragen ihre Nummer. Jellyfin liest die Gruppen genauso
        return (order.Groups ?? [])
            .OrderBy(g => g.Order)
            .SelectMany(g => (g.Episodes ?? []).OrderBy(e => e.Order).Select(e => new TmdbOrderedEpisode(g.Order, e.Order + 1, e.SeasonNumber, e.EpisodeNumber)))
            .ToList();
    }

    /// <summary>Sucht zu einer IMDb- oder TVDB-ID, wie sie in NFO-Dateien und Ordnernamen steht.</summary>
    public async Task<TmdbFindResult> FindAsync(ExternalIdSource source, string externalId, CancellationToken ct = default)
    {
        var found = await GetAsync<TmdbFindResponse>(
            $"find/{Uri.EscapeDataString(externalId)}", ct, ("external_source", source == ExternalIdSource.Imdb ? "imdb_id" : "tvdb_id"));
        return new TmdbFindResult(found.TvResults?.FirstOrDefault()?.Id, found.MovieResults?.FirstOrDefault()?.Id);
    }

    private async Task<string> GetLanguageAsync(string? language)
    {
        return string.IsNullOrWhiteSpace(language) ? (await settingsService.GetSettingsAsync()).GetTitleLanguage() : language;
    }

    /// <summary>
    /// Der Titel in der gewünschten Sprache, sonst der Originaltitel. Ob es eine Übersetzung gibt, steht nur in der Liste der
    /// Übersetzungen; ein leerer Eintrag dort heißt „wie im Original“.
    /// </summary>
    private static string ChooseTitle(string? localized, string? original, string? originalLanguage, string language, IEnumerable<TmdbTranslation>? translations)
    {
        if (string.IsNullOrWhiteSpace(original)) return localized ?? string.Empty;
        if (translations == null) return string.IsNullOrWhiteSpace(localized) ? original : localized;
        if (originalLanguage != null && IsLanguage(language, originalLanguage)) return original;

        var candidates = translations.Where(t => t.Language != null && IsLanguage(language, t.Language)).ToList();
        var translation = candidates.Find(t => language.EndsWith($"-{t.Country}", StringComparison.OrdinalIgnoreCase)) ?? candidates.FirstOrDefault();
        return translation?.Data?.AnyTitle is { Length: > 0 } title ? title : original;
    }

    /// <summary>Weitere Titel, unter denen Dateien benannt sein können: Alternativen sowie deutsche und englische Übersetzungen.</summary>
    private static List<string> CollectTitles(IEnumerable<TmdbAlternativeTitle>? alternatives, IEnumerable<TmdbTranslation>? translations, string? localized)
    {
        var translated = (translations ?? []).Where(t => t.Language is "de" or "en").Select(t => t.Data?.AnyTitle);
        return (alternatives ?? []).Select(a => a.Title)
            .Concat(translated)
            .Append(localized)
            .OfType<string>()
            .Where(t => t.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    /// <summary>Eine leere Liste heißt bei TMDb: noch nicht eingeordnet, nicht „kein Genre“.</summary>
    private static List<int>? GetGenres(List<TmdbGenre>? genres) => genres is { Count: > 0 } ? genres.Select(g => g.Id).ToList() : null;

    private static bool IsLanguage(string language, string isoCode) => language.Split('-')[0].Equals(isoCode, StringComparison.OrdinalIgnoreCase);
}
