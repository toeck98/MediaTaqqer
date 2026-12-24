using MediaTaqqer.Library.Settings;
using TMDbLib.Client;

namespace MediaTaqqer.Library.Online;

public class TMDbService
{
    private static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(20);

    private readonly SettingsService _settingsService;
    private readonly Func<string, TMDbClient> _createClient;
    private TMDbClient? _client;
    private string? _cachedApiKey;

    public TMDbService(SettingsService settingsService)
        : this(settingsService, apiKey => new TMDbClient(apiKey) { Timeout = RequestTimeout })
    {
    }

    /// <summary>Mit eigener Client-Erzeugung (z. B. für Tests gegen einen lokalen Server).</summary>
    public TMDbService(SettingsService settingsService, Func<string, TMDbClient> createClient)
    {
        _settingsService = settingsService;
        _createClient = createClient;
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

    /// <summary>Prüft einen API-Key mit einer echten Anfrage. Kehrt nur zurück, wenn TMDb den Key annimmt.</summary>
    /// <exception cref="TmdbException">Der Key fehlt, wird abgelehnt oder TMDb ist nicht erreichbar.</exception>
    public async Task CheckApiKeyAsync(string apiKey, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(apiKey))
        {
            throw new TmdbException("Es ist kein API-Key eingetragen.");
        }

        using var client = _createClient(apiKey.Trim());
        await RequestAsync(async () => await client.GetConfigAsync().WaitAsync(ct), ct);
    }

    /// <summary>Führt eine Anfrage aus und übersetzt Fehler; nur ein vom Aufrufer gewünschter Abbruch bleibt ein Abbruch.</summary>
    private static async Task<T> RequestAsync<T>(Func<Task<T?>> request, CancellationToken ct) where T : class
    {
        try
        {
            // TMDbLib liefert null, wenn TMDb mit 404 antwortet
            return await request() ?? throw new TmdbException("TMDb kennt den angefragten Eintrag nicht.");
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex) when (ex is not TmdbException)
        {
            throw TmdbException.From(ex);
        }
    }

    private async Task<TMDbClient> GetClientAsync()
    {
        var settings = await _settingsService.GetSettingsAsync();
        var apiKey = settings.TmdbApiKey;
        if (string.IsNullOrWhiteSpace(apiKey))
        {
            throw new TmdbException("Kein TMDb API-Key hinterlegt.");
        }

        if (_client == null || _cachedApiKey != apiKey)
        {
            _cachedApiKey = apiKey;
            _client = _createClient(apiKey);
        }

        return _client;
    }

    public async Task<List<TmdbShowItem>> SearchTvShowsAsync(string query, string? language = null, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(query))
        {
            return [];
        }

        var client = await GetClientAsync();

        var settings = await _settingsService.GetSettingsAsync();
        var lang = language ?? settings.TmdbLanguage;
        if (string.IsNullOrWhiteSpace(lang)) lang = "de-DE";

        var results = await RequestAsync(() => client.SearchTvShowAsync(query, page: 1, language: lang, cancellationToken: ct), ct);
        if (results.Results == null) return [];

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

    public async Task<List<TmdbMovieItem>> SearchMoviesAsync(string query, string? language = null, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(query))
        {
            return [];
        }

        var client = await GetClientAsync();

        var settings = await _settingsService.GetSettingsAsync();
        var lang = language ?? settings.TmdbLanguage;
        if (string.IsNullOrWhiteSpace(lang)) lang = "de-DE";

        var results = await RequestAsync(() => client.SearchMovieAsync(query, page: 1, language: lang, cancellationToken: ct), ct);
        if (results.Results == null) return [];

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

    public async Task<List<TmdbSeasonItem>> GetTvShowSeasonsAsync(int tvShowId, string? language = null, CancellationToken ct = default)
    {
        var client = await GetClientAsync();
        var settings = await _settingsService.GetSettingsAsync();
        var lang = language ?? settings.TmdbLanguage;
        if (string.IsNullOrWhiteSpace(lang)) lang = "de-DE";

        var tvShow = await RequestAsync(() => client.GetTvShowAsync(tvShowId, language: lang, cancellationToken: ct), ct);
        if (tvShow.Seasons == null) return [];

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

    public async Task<List<TmdbEpisodeItem>> GetSeasonEpisodesAsync(int tvShowId, int seasonNumber, string? language = null, CancellationToken ct = default)
    {
        var client = await GetClientAsync();
        var settings = await _settingsService.GetSettingsAsync();
        var lang = language ?? settings.TmdbLanguage;
        if (string.IsNullOrWhiteSpace(lang)) lang = "de-DE";

        var season = await RequestAsync(() => client.GetTvSeasonAsync(tvShowId, seasonNumber, language: lang, cancellationToken: ct), ct);
        if (season.Episodes == null) return [];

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
}
