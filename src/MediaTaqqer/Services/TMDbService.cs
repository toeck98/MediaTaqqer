using MediaTaqqer.Models;
using TMDbLib.Client;

namespace MediaTaqqer.Services;

public class TMDbService
{
    private readonly SettingsService _settingsService;
    private TMDbClient? _client;
    private string? _cachedApiKey;

    public TMDbService(SettingsService settingsService)
    {
        _settingsService = settingsService;
    }

    public async Task<bool> HasApiKeyAsync()
    {
        var settings = await _settingsService.GetSettingsAsync();
        return !string.IsNullOrWhiteSpace(settings.TmdbApiKey);
    }

    public bool HasApiKey
    {
        get
        {
            var settings = _settingsService.GetSettingsAsync().GetAwaiter().GetResult();
            return !string.IsNullOrWhiteSpace(settings.TmdbApiKey);
        }
    }

    private async Task<TMDbClient?> GetClientAsync()
    {
        var settings = await _settingsService.GetSettingsAsync();
        var apiKey = settings.TmdbApiKey;
        if (string.IsNullOrWhiteSpace(apiKey))
        {
            return null;
        }

        if (_client == null || _cachedApiKey != apiKey)
        {
            _cachedApiKey = apiKey;
            _client = new TMDbClient(apiKey);
        }

        return _client;
    }

    public async Task<List<TmdbShowItem>> SearchTvShowsAsync(string query, string? language = null, CancellationToken ct = default)
    {
        var client = await GetClientAsync();
        if (client == null || string.IsNullOrWhiteSpace(query))
        {
            return [];
        }

        var settings = await _settingsService.GetSettingsAsync();
        var lang = language ?? settings.TmdbLanguage;
        if (string.IsNullOrWhiteSpace(lang)) lang = "de-DE";

        try
        {
            var results = await client.SearchTvShowAsync(query, page: 1, language: lang, cancellationToken: ct);
            if (results?.Results == null) return [];

            return results.Results.Select(r => new TmdbShowItem
            {
                Id = r.Id,
                Name = r.Name ?? string.Empty,
                OriginalName = r.OriginalName ?? string.Empty,
                FirstAirDate = r.FirstAirDate,
                Overview = r.Overview ?? string.Empty,
                PosterPath = r.PosterPath,
                VoteAverage = r.VoteAverage
            }).ToList();
        }
        catch
        {
            return [];
        }
    }

    public async Task<List<TmdbMovieItem>> SearchMoviesAsync(string query, string? language = null, CancellationToken ct = default)
    {
        var client = await GetClientAsync();
        if (client == null || string.IsNullOrWhiteSpace(query))
        {
            return [];
        }

        var settings = await _settingsService.GetSettingsAsync();
        var lang = language ?? settings.TmdbLanguage;
        if (string.IsNullOrWhiteSpace(lang)) lang = "de-DE";

        try
        {
            var results = await client.SearchMovieAsync(query, page: 1, language: lang, cancellationToken: ct);
            if (results?.Results == null) return [];

            return results.Results.Select(r => new TmdbMovieItem
            {
                Id = r.Id,
                Title = r.Title ?? string.Empty,
                OriginalTitle = r.OriginalTitle ?? string.Empty,
                ReleaseDate = r.ReleaseDate,
                Overview = r.Overview ?? string.Empty,
                PosterPath = r.PosterPath,
                VoteAverage = r.VoteAverage
            }).ToList();
        }
        catch
        {
            return [];
        }
    }

    public async Task<List<TmdbSeasonItem>> GetTvShowSeasonsAsync(int tvShowId, string? language = null, CancellationToken ct = default)
    {
        var client = await GetClientAsync();
        if (client == null)
        {
            return [];
        }

        var settings = await _settingsService.GetSettingsAsync();
        var lang = language ?? settings.TmdbLanguage;
        if (string.IsNullOrWhiteSpace(lang)) lang = "de-DE";

        try
        {
            var tvShow = await client.GetTvShowAsync(tvShowId, language: lang, cancellationToken: ct);
            if (tvShow?.Seasons == null) return [];

            return tvShow.Seasons
                .OrderBy(s => s.SeasonNumber)
                .Select(s => new TmdbSeasonItem
                {
                    SeasonNumber = s.SeasonNumber,
                    Name = s.Name ?? string.Empty,
                    EpisodeCount = s.EpisodeCount,
                    AirDate = s.AirDate,
                    Overview = s.Overview ?? string.Empty,
                    PosterPath = s.PosterPath
                }).ToList();
        }
        catch
        {
            return [];
        }
    }

    public async Task<List<TmdbEpisodeItem>> GetSeasonEpisodesAsync(int tvShowId, int seasonNumber, string? language = null, CancellationToken ct = default)
    {
        var client = await GetClientAsync();
        if (client == null)
        {
            return [];
        }

        var settings = await _settingsService.GetSettingsAsync();
        var lang = language ?? settings.TmdbLanguage;
        if (string.IsNullOrWhiteSpace(lang)) lang = "de-DE";

        try
        {
            var season = await client.GetTvSeasonAsync(tvShowId, seasonNumber, language: lang, cancellationToken: ct);
            if (season?.Episodes == null) return [];

            return season.Episodes
                .OrderBy(e => e.EpisodeNumber)
                .Select(e => new TmdbEpisodeItem
                {
                    EpisodeNumber = (int)e.EpisodeNumber,
                    SeasonNumber = seasonNumber,
                    Title = string.IsNullOrWhiteSpace(e.Name) ? $"Episode {e.EpisodeNumber}" : e.Name,
                    AirDate = e.AirDate,
                    Overview = e.Overview ?? string.Empty,
                    VoteAverage = e.VoteAverage
                }).ToList();
        }
        catch
        {
            return [];
        }
    }
}
