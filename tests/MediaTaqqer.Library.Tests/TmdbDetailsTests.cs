using System.Net;
using MediaTaqqer.Library.Online;
using MediaTaqqer.Library.Settings;

namespace MediaTaqqer.Library.Tests;

/// <summary>Titelsprache, Zwischenspeicher und IDs. Die Antworten sind nach der TMDb-Dokumentation nachgebaut.</summary>
public sealed class TmdbDetailsTests : IDisposable
{
    private readonly TempDirectory _temp = new();
    private readonly StubTmdbServer _server = new();
    private readonly OnlineCache _cache;

    public TmdbDetailsTests() => _cache = new OnlineCache(_temp.Combine(OnlineCache.FileName));

    public void Dispose()
    {
        _cache.Dispose();
        _temp.Dispose();
    }

    private async Task<TMDbService> CreateServiceAsync(string language = "de-DE")
    {
        var settings = new SettingsService(_temp.Combine("settings.json"));
        await settings.SaveSettingsAsync(new AppSettings { TmdbApiKey = "geheimer-key", TmdbLanguage = language });
        return _server.CreateService(settings, _cache);
    }

    private static string Show(string translations) =>
        $$$$"""
        {"id":1,"name":"Attack on Titan","original_name":"進撃の巨人","original_language":"ja","first_air_date":"2013-04-07",
         "seasons":[{"id":10,"season_number":1,"name":"Staffel 1","episode_count":2}],
         "external_ids":{"imdb_id":"tt2560140","tvdb_id":267440},
         "alternative_titles":{"results":[{"iso_3166_1":"JP","title":"Shingeki no Kyojin","type":"Romaji"}]},
         "translations":{"translations":[{{{{translations}}}}]}}
        """;

    private static string Translation(string language, string country, string name) =>
        $$$$"""{"iso_639_1":"{{{{language}}}}","iso_3166_1":"{{{{country}}}}","name":"x","english_name":"x","data":{"name":"{{{{name}}}}"}}""";

    [Theory]
    [InlineData("Angriff der Titanen", "Angriff der Titanen")]
    [InlineData("", "進撃の巨人")]
    public async Task Show_UsesTheTranslationOrTheOriginalTitle(string german, string expected)
    {
        _server.Body = Show($"{Translation("en", "US", "Attack on Titan")},{Translation("de", "DE", german)}");

        var show = await (await CreateServiceAsync()).GetTvShowAsync(1);

        Assert.Equal(expected, show.Title);
        Assert.Equal("進撃の巨人", show.OriginalTitle);
        Assert.Equal("ja", show.OriginalLanguage);
        Assert.Equal(2013, show.Year);
        Assert.Equal("tt2560140", show.ImdbId);
        Assert.Equal(267440, show.TvdbId);
        Assert.Contains("Shingeki no Kyojin", show.AlternativeTitles);
        Assert.Contains("Attack on Titan", show.AlternativeTitles);
        Assert.Equal(1, Assert.Single(show.Seasons).SeasonNumber);
    }

    [Fact]
    public async Task Show_WithoutTranslationInThatLanguage_UsesTheOriginalTitle()
    {
        _server.Body = Show(Translation("en", "US", "Attack on Titan"));

        Assert.Equal("進撃の巨人", (await (await CreateServiceAsync()).GetTvShowAsync(1)).Title);
        Assert.Equal("Attack on Titan", (await (await CreateServiceAsync("en-US")).GetTvShowAsync(1)).Title);
    }

    [Fact]
    public async Task Movie_ReadsGermanTitleAndRuntime()
    {
        _server.Body = """
            {"id":2,"title":"Die Verurteilten","original_title":"The Shawshank Redemption","original_language":"en","release_date":"1994-09-23",
             "runtime":142,"imdb_id":"tt0111161","alternative_titles":{"titles":[]},
             "translations":{"translations":[{"iso_639_1":"de","iso_3166_1":"DE","name":"Deutsch","english_name":"German","data":{"title":"Die Verurteilten"}}]}}
            """;

        var movie = await (await CreateServiceAsync()).GetMovieAsync(2);

        Assert.Equal("Die Verurteilten", movie.Title);
        Assert.Equal(1994, movie.Year);
        Assert.Equal(TimeSpan.FromMinutes(142), movie.Runtime);
    }

    [Fact]
    public async Task Season_FillsMissingTitlesFromTheOriginalLanguage()
    {
        _server.BodyFor = address => address switch
        {
            _ when address.Contains("/season/1") && address.Contains("language=de-DE") =>
                """{"id":10,"episodes":[{"id":1,"episode_number":1,"name":"Der Anfang","runtime":24},{"id":2,"episode_number":2,"name":"Folge 2"},{"id":3,"episode_number":3,"name":""}]}""",
            _ when address.Contains("/season/1") =>
                """{"id":10,"episodes":[{"id":1,"episode_number":1,"name":"始まり"},{"id":2,"episode_number":2,"name":"その日"},{"id":3,"episode_number":3,"name":"Episode 3"}]}""",
            _ => Show(Translation("de", "DE", ""))
        };

        var episodes = await (await CreateServiceAsync()).GetSeasonEpisodesAsync(1, 1);

        Assert.Equal(["Der Anfang", "その日", "Episode 3"], episodes.Select(e => e.Title));
        Assert.Equal([true, true, false], episodes.Select(e => e.HasRealTitle));
        Assert.Equal(TimeSpan.FromMinutes(24), episodes[0].Runtime);
    }

    [Fact]
    public async Task Find_ReturnsShowOrMovie()
    {
        _server.Body = """{"movie_results":[],"tv_results":[{"id":1429,"name":"x"}],"person_results":[]}""";

        Assert.Equal(new TmdbFindResult(1429, null), await (await CreateServiceAsync()).FindAsync(ExternalIdSource.Tvdb, "267440"));
    }

    [Fact]
    public async Task RepeatedRequests_AreAnsweredFromTheCacheEvenAfterRestart()
    {
        _server.Body = """{"page":1,"results":[{"id":1,"name":"Dark"}],"total_pages":1,"total_results":1}""";
        await (await CreateServiceAsync()).SearchTvShowsAsync("Dark");
        var again = await (await CreateServiceAsync()).SearchTvShowsAsync("Dark");

        Assert.Equal("Dark", Assert.Single(again).Name);
        Assert.Single(_server.Requests);

        _cache.Clear();
        await (await CreateServiceAsync()).SearchTvShowsAsync("Dark");
        Assert.Equal(2, _server.Requests.Count);
    }

    [Fact]
    public async Task ApiKey_IsNeitherStoredNorAnsweredFromTheCache()
    {
        _server.Body = """{"images":{"base_url":"http://image.invalid/"},"change_keys":[],"page":1,"results":[]}""";
        var service = await CreateServiceAsync();
        await service.SearchMoviesAsync("Film");
        await service.CheckApiKeyAsync("geheimer-key");
        await service.CheckApiKeyAsync("geheimer-key");

        Assert.Equal(3, _server.Requests.Count);
        _cache.Dispose();
        foreach (var file in Directory.EnumerateFiles(_temp.Path, OnlineCache.FileName + "*"))
        {
            Assert.DoesNotContain("geheimer-key", await File.ReadAllTextAsync(file));
        }
    }

    [Theory]
    [InlineData(HttpStatusCode.NotFound, """{"status_code":34}""")]
    [InlineData(HttpStatusCode.OK, "<html>Anmeldung</html>")]
    public async Task Failures_AreNotRemembered(HttpStatusCode status, string body)
    {
        var service = await CreateServiceAsync();
        (_server.Status, _server.Body) = (status, body);
        await Assert.ThrowsAsync<TmdbException>(() => service.GetMovieAsync(2));

        (_server.Status, _server.Body) = (HttpStatusCode.OK, """{"id":2,"title":"Film","original_title":"Film"}""");
        Assert.Equal("Film", (await service.GetMovieAsync(2)).Title);
    }
}
