using System.Net;
using MediaTaqqer.Library.Online;
using MediaTaqqer.Library.Settings;
using Xunit;

namespace MediaTaqqer.Library.Tests;

/// <summary>Fehler von TMDb dürfen nie wie „keine Treffer“ aussehen.</summary>
public sealed class TMDbErrorTests : IDisposable
{
    private readonly TempDirectory _temp = new();
    private readonly StubTmdbServer _server = new();

    public void Dispose()
    {
        _server.Dispose();
        _temp.Dispose();
    }

    private async Task<TMDbService> CreateServiceAsync(string apiKey = "key")
    {
        var settings = new SettingsService(_temp.Combine("settings.json"));
        await settings.SaveSettingsAsync(new AppSettings { TmdbApiKey = apiKey });
        return _server.CreateService(settings);
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, """{"status_code":7,"status_message":"Invalid API key"}""", "lehnt den API-Key ab")]
    [InlineData(HttpStatusCode.InternalServerError, """{"status_code":11,"status_message":"internal"}""", "Störung")]
    [InlineData(HttpStatusCode.NotFound, """{"status_code":34,"status_message":"not found"}""", "kennt den angefragten Eintrag nicht")]
    [InlineData(HttpStatusCode.OK, "<html>Anmeldung</html>", "unerwartet geantwortet")]
    public async Task EveryRequest_ReportsTheReason(HttpStatusCode status, string body, string expected)
    {
        _server.Status = status;
        _server.Body = body;
        var service = await CreateServiceAsync();

        Func<Task>[] requests =
        [
            () => service.SearchTvShowsAsync("Show"),
            () => service.SearchMoviesAsync("Film"),
            () => service.GetTvShowSeasonsAsync(1),
            () => service.GetSeasonEpisodesAsync(1, 1)
        ];

        foreach (var request in requests)
        {
            var error = await Assert.ThrowsAsync<TmdbException>(request);
            Assert.Contains(expected, error.Message);
        }
    }

    [Fact]
    public async Task Search_RequestLimit_IsReported()
    {
        // Nur eine Anfrage: TMDbLib wartet beim Limit jedes Mal zwei Sekunden, bevor es aufgibt
        _server.Status = HttpStatusCode.TooManyRequests;
        _server.Body = """{"status_code":25,"status_message":"limit"}""";
        var service = await CreateServiceAsync();

        var error = await Assert.ThrowsAsync<TmdbException>(() => service.SearchTvShowsAsync("Show"));

        Assert.Contains("Anfragelimit", error.Message);
    }

    [Fact]
    public async Task Search_ServerUnreachable_ReportsConnectionProblem()
    {
        var service = await CreateServiceAsync();
        _server.Dispose();

        var error = await Assert.ThrowsAsync<TmdbException>(() => service.SearchTvShowsAsync("Show"));

        Assert.Contains("nicht erreichbar", error.Message);
    }

    [Fact]
    public async Task Search_WithoutApiKey_SaysSo()
    {
        var service = await CreateServiceAsync(apiKey: "");

        var error = await Assert.ThrowsAsync<TmdbException>(() => service.SearchTvShowsAsync("Show"));

        Assert.Contains("API-Key", error.Message);
    }

    [Fact]
    public async Task Search_NoMatches_IsStillAnEmptyResultAndNoError()
    {
        _server.Body = """{"page":1,"results":[],"total_pages":1,"total_results":0}""";
        var service = await CreateServiceAsync();

        Assert.Empty(await service.SearchTvShowsAsync("Gibt es nicht"));
    }

    [Fact]
    public async Task CheckApiKey_AcceptedKey_DoesNotThrow()
    {
        _server.Body = """{"images":{"base_url":"http://image.invalid/"},"change_keys":[]}""";
        var service = await CreateServiceAsync(apiKey: "");

        // Geprüft wird der eingegebene Key, nicht der gespeicherte
        await service.CheckApiKeyAsync("neuer-key");
    }

    [Fact]
    public async Task CheckApiKey_RejectedOrEmptyKey_Throws()
    {
        _server.Status = HttpStatusCode.Unauthorized;
        _server.Body = """{"status_code":7,"status_message":"Invalid API key"}""";
        var service = await CreateServiceAsync();

        Assert.Contains("lehnt den API-Key ab", (await Assert.ThrowsAsync<TmdbException>(() => service.CheckApiKeyAsync("falsch"))).Message);
        await Assert.ThrowsAsync<TmdbException>(() => service.CheckApiKeyAsync("  "));
    }
}
