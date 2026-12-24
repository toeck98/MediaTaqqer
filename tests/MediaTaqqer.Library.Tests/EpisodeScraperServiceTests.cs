using MediaTaqqer.Core.Media;
using MediaTaqqer.Library.Online;
using Xunit;

namespace MediaTaqqer.Library.Tests;

public class EpisodeScraperServiceTests
{
    private readonly StubHttpClientFactory _httpClientFactory = new();
    private readonly EpisodeScraperService _service;

    public EpisodeScraperServiceTests()
    {
        _service = new EpisodeScraperService(_httpClientFactory);
    }

    [Fact]
    public void ParseWunschlisteHtml_ExtractsEpisodes()
    {
        var html = """
            <html>
                <body>
                    <span class="epl1">1</span>
                    <span class="epl3">Pilot</span>
                    <span class="epl1">2</span>
                    <span class="epl3">Katzenjammer &ouml;ffentlich</span>
                </body>
            </html>
            """;

        var list = _service.ParseWunschlisteHtml(html);

        Assert.Equal(2, list.Count);
        Assert.Equal(1, list[0].EpisodeNumber);
        Assert.Equal("Pilot", list[0].Title);
        Assert.Equal(2, list[1].EpisodeNumber);
        Assert.Equal("Katzenjammer öffentlich", list[1].Title);
    }

    [Fact]
    public async Task ScrapeWunschlisteAsync_UsesNamedClientFromFactory()
    {
        const string html = """<span class="epl1">1</span><span class="epl3">Pilot</span>""";
        var requestedUris = new List<Uri?>();
        _httpClientFactory.Responder = request =>
        {
            requestedUris.Add(request.RequestUri);
            return new HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content = new StringContent(html) };
        };

        var episodes = await _service.ScrapeWunschlisteAsync("https://www.wunschliste.de/serie/episoden");

        var episode = Assert.Single(episodes);
        Assert.Equal("Pilot", episode.Title);
        // Der Client kommt von der Factory (benannt), der Scraper erzeugt keinen eigenen HttpClient
        Assert.Equal(new[] { EpisodeScraperService.HttpClientName }, _httpClientFactory.RequestedNames.ToArray());
        Assert.Equal("https://www.wunschliste.de/serie/episoden", Assert.Single(requestedUris)!.ToString());
    }

    [Fact]
    public async Task ScrapeWunschlisteAsync_HttpError_Throws()
    {
        _httpClientFactory.Responder = _ => new HttpResponseMessage(System.Net.HttpStatusCode.NotFound);

        await Assert.ThrowsAsync<HttpRequestException>(
            () => _service.ScrapeWunschlisteAsync("https://www.wunschliste.de/gibt-es-nicht"));
    }

    [Fact]
    public async Task ScrapeWunschlisteAsync_EmptyUrl_ThrowsWithoutCreatingClient()
    {
        await Assert.ThrowsAsync<ArgumentException>(() => _service.ScrapeWunschlisteAsync("  "));

        Assert.Empty(_httpClientFactory.RequestedNames);
    }
}
