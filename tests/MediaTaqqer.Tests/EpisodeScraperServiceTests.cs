using MediaTaqqer.Models;
using MediaTaqqer.Services;
using Xunit;

namespace MediaTaqqer.Tests;

public class EpisodeScraperServiceTests
{
    private readonly StubHttpClientFactory _httpClientFactory = new();
    private readonly EpisodeScraperService _service;

    public EpisodeScraperServiceTests()
    {
        _service = new EpisodeScraperService(_httpClientFactory);
    }

    [Fact]
    public void ParseTextList_SingleEpisodes_ParsedCorrectly()
    {
        var input = """
            01. Pilot
            02. Die Katze im Sack
            03. Und das Ende vom Lied
            """;

        var result = _service.ParseTextList(input);

        Assert.Equal(3, result.Count);
        Assert.Equal(1, result[0].EpisodeNumber);
        Assert.Equal("Pilot", result[0].Title);
        Assert.Equal(2, result[1].EpisodeNumber);
        Assert.Equal("Die Katze im Sack", result[1].Title);
        Assert.Equal(3, result[2].EpisodeNumber);
        Assert.Equal("Und das Ende vom Lied", result[2].Title);
    }

    [Fact]
    public void ParseTextList_DoubleEpisodes_ParsedCorrectly()
    {
        var input = """
            01-02. Doppelfolge Auftakt
            03. Dritte Folge
            """;

        var result = _service.ParseTextList(input);

        Assert.Equal(2, result.Count);
        Assert.True(result[0].IsDoubleEpisode);
        Assert.Equal(1, result[0].EpisodeNumber);
        Assert.Equal(2, result[0].SecondEpisodeNumber);
        Assert.Equal("Doppelfolge Auftakt", result[0].Title);
        Assert.Equal("01-02", result[0].FormattedEpisodeNumber());
    }

    [Fact]
    public void ParseTextList_LinesWithoutNumbers_AutoIncrements()
    {
        var input = """
            Erste Folge
            Zweite Folge
            Dritte Folge
            """;

        var result = _service.ParseTextList(input);

        Assert.Equal(3, result.Count);
        Assert.Equal(1, result[0].EpisodeNumber);
        Assert.Equal("Erste Folge", result[0].Title);
        Assert.Equal(2, result[1].EpisodeNumber);
        Assert.Equal(3, result[2].EpisodeNumber);
    }

    [Fact]
    public void MergeEpisodes_CombinesTwoConsecutiveEpisodes()
    {
        var list = new List<Episode>
        {
            new() { EpisodeNumber = 1, Title = "Teil 1" },
            new() { EpisodeNumber = 2, Title = "Teil 2" },
            new() { EpisodeNumber = 3, Title = "Folge 3" }
        };

        var merged = _service.MergeEpisodes(list, 0, 1);

        Assert.Equal(2, merged.Count);
        Assert.Equal(1, merged[0].EpisodeNumber);
        Assert.Equal(2, merged[0].SecondEpisodeNumber);
        Assert.Equal("Teil 1 & Teil 2", merged[0].Title);
        Assert.True(merged[0].IsDoubleEpisode);
        Assert.Equal(3, merged[1].EpisodeNumber);
    }

    [Fact]
    public void SanitizeTitle_RemovesInvalidCharacters()
    {
        var dirty = "Titel: Mit / Ungültigen? Zeichen* & Mehr <Test>";
        var clean = EpisodeScraperService.SanitizeTitle(dirty);

        Assert.DoesNotContain(":", clean);
        Assert.DoesNotContain("/", clean);
        Assert.DoesNotContain("?", clean);
        Assert.DoesNotContain("*", clean);
        Assert.DoesNotContain("<", clean);
        Assert.DoesNotContain(">", clean);
        Assert.Equal("Titel Mit Ungültigen Zeichen Mehr Test", clean);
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
