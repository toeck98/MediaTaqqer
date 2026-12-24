using MediaTaqqer.Core.Import;
using MediaTaqqer.Library.Import;

namespace MediaTaqqer.Library.Tests;

/// <summary>Der ganze Weg vom Eingangsordner zum Vorschlag, mit einem kleinen TMDb-Bestand.</summary>
public sealed class ImportAnalyzerTests : IDisposable
{
    private readonly ImportFixture _fixture = new();

    public void Dispose() => _fixture.Dispose();

    private void Add(string path, int? minutes = null) => _fixture.Add(path, minutes);

    private Task<List<ImportItem>> AnalyzeAsync() => _fixture.AnalyzeAsync();

    private async Task<ImportItem> AnalyzeSingleAsync(string path, int? minutes = null)
    {
        Add(path, minutes);
        return Assert.Single(await AnalyzeAsync());
    }

    private static string Describe(ImportItem item) => item.Candidate.Title is not { } title
        ? "offen"
        : string.Join(' ', new[] { title.DisplayName }.Concat(item.Candidate.Episodes.Select(e => $"S{e.Season:00}E{e.Number:00}")));

    [Fact]
    public async Task MixedFolder_IsProposedWithoutTyping()
    {
        Add("Dark.S01.German.DL.1080p.WEB.x264-GRP/Dark.S01E01.German.DL.1080p.WEB.x264-GRP.mkv");
        Add("Dark.S01.German.DL.1080p.WEB.x264-GRP/Dark.S01E02.German.DL.1080p.WEB.x264-GRP.mkv");
        Add("Inception.2010.German.DL.1080p.BluRay.x264-GRP/grp-inception.mkv", 148);
        Add("Inception.2010.German.DL.1080p.BluRay.x264-GRP/Sample/grp-inception-sample.mkv", 1);
        Add("Die Verurteilten (1994).mkv", 142);
        Add("Dune.2021.German.1080p.WEB.x264-GRP.mkv", 155);

        var items = await AnalyzeAsync();

        Assert.Equal(
            ["Dark (2017) S01E01", "Dark (2017) S01E02", "Die Verurteilten (1994)", "Dune (2021)", "Inception (2010)"],
            items.Where(i => !i.IsClutter).Select(Describe).Order());
        Assert.All(items, i => Assert.True(i.Level == ImportLevel.Sure, $"{i.File.FileName}: {string.Join(", ", i.Issues.Select(x => x.Message))}"));
        Assert.Single(items, i => i.IsClutter);

        // Beide Folgen gehören zur selben Serie, eine Suche genügt
        Assert.Single(_fixture.Server.Requests, r => r.StartsWith("/3/search/tv"));
    }

    [Theory]
    [InlineData("Money Heist - Staffel 1 Folge 3.mkv", "Haus des Geldes (2017) S01E03")]
    [InlineData("La.casa.de.papel.S01E03.mkv", "Haus des Geldes (2017) S01E03")]
    [InlineData("Das Buero S01E02.mkv", "Das Büro (2005) S01E02")]
    [InlineData("Das Büro/Specials/02.mkv", "Das Büro (2005) S00E02")]
    [InlineData("Irgendwas [tvdbid-1001] S02E08.mkv", "Dark (2017) S02E08")]
    [InlineData("Dark S01E01-E02.mkv", "Dark (2017) S01E01 S01E02", 100)]
    public async Task KnownNames_AreSure(string path, string expected, int? minutes = null)
    {
        var item = await AnalyzeSingleAsync(path, minutes);

        Assert.Equal(expected, Describe(item));
        Assert.Equal(ImportLevel.Sure, item.Level);
    }

    [Theory]
    [InlineData("Dune.mkv", "Dune (2021)", "heißen so", 155)]
    [InlineData("Dune (1985).mkv", "Dune (1984)", "Jahr weicht ab", 137)]
    [InlineData("Inception.mkv", "Inception (2010)", "fehlt das Jahr", 148)]
    [InlineData("Inception (2010) [tmdbid-999].mkv", "Inception (2010)", "gibt es bei TMDb nicht", 148)]
    [InlineData("Dune Teil Eins (1995).mkv", "Dune Teil Eins (2005)", "Jahr weicht ab", 100)]
    [InlineData("Incepton (2010).mkv", "Inception (2010)", "nur ähnlich", 148)]
    [InlineData("The Office S01E01.mkv", "Das Büro (2005) S01E01", "heißen so", null)]
    [InlineData("Dark - 12.mkv", "Dark (2017) S02E02", "durchgezählt", null)]
    [InlineData("Dark S01E01.mkv", "Dark (2017) S01E01", "Doppelfolge", 100)]
    [InlineData("Staffel 2/Dark S01E01.mkv", "Dark (2017) S01E01", "der Ordner Staffel 2", null)]
    public async Task UncertainMatches_NeedConfirmation(string path, string expected, string reason, int? minutes)
    {
        var item = await AnalyzeSingleAsync(path, minutes);

        Assert.Equal(expected, Describe(item));
        Assert.Equal(ImportLevel.Check, item.Level);
        Assert.Contains(reason, string.Join(" ", item.Issues.Select(i => i.Message)));
    }

    [Theory]
    [InlineData("Ganz anderer Film (2015).mkv", "nichts")]
    [InlineData("Dark S01E11.mkv", "Folge 11 gibt es bei TMDb in Staffel 1 nicht")]
    [InlineData("Dark S04E01.mkv", "Staffel 4 gibt es bei TMDb nicht")]
    [InlineData("Dark - 40.mkv", "hinter der letzten Folge")]
    [InlineData("S01E01.mkv", "kein Titel")]
    public async Task UnknownEpisodesOrTitles_StayOpen(string path, string reason)
    {
        var item = await AnalyzeSingleAsync(path);

        Assert.Equal(ImportLevel.Open, item.Level);
        Assert.False(item.IsMatched);
        Assert.Contains(reason, string.Join(" ", item.Issues.Select(i => i.Message)));
    }

    [Fact]
    public async Task ManualChoice_IsRememberedForTheNextEpisode()
    {
        var item = await AnalyzeSingleAsync("The Office S01E01.mkv");
        var corrected = await _fixture.Analyzer.ApplyChoiceAsync(item, new ManualChoice(MediaKind.Show, 4));
        Assert.Equal("The Office (2001) S01E01", Describe(corrected));
        Assert.Equal(ImportLevel.Sure, corrected.Level);

        Add("The.Office.S01E02.1080p.WEB.x264-GRP.mkv");
        var next = Assert.Single(await AnalyzeAsync(), i => i.File.FileName.Contains("E02"));
        Assert.Equal("The Office (2001) S01E02", Describe(next));
        Assert.Equal(ImportLevel.Sure, next.Level);
    }

    [Fact]
    public async Task ManualEpisodes_AreUsedAsChosen()
    {
        var item = await AnalyzeSingleAsync("Dark.mkv");

        var corrected = await _fixture.Analyzer.ApplyChoiceAsync(item, new ManualChoice(MediaKind.Show, 1, 2, [7]));

        Assert.Equal("Dark (2017) S02E07", Describe(corrected));
        Assert.Equal(ImportLevel.Sure, corrected.Level);
    }

    [Theory]
    [InlineData("dvd", "Dark S01E01.mkv", "Dark (2017) S01E02")]
    [InlineData("dvd", "Dark S01E02-E03.mkv", null)] // Folgen aus zwei Staffeln, siehe Zielplan
    [InlineData("dvd", "Dark S02E01.mkv", "Dark (2017) S01E03")]
    [InlineData("dvd", "Dark S00E01.mkv", "Dark (2017) S01E10")]
    [InlineData("absolut", "Dark - 3.mkv", "Dark (2017) S02E05")]
    [InlineData("absolut", "Dark S01E04.mkv", "Dark (2017) S03E01")]
    [InlineData("absolut", "Dark - 9.mkv", null)]
    public async Task OtherEpisodeOrders_AreTranslatedAndRemembered(string order, string name, string? expected)
    {
        var item = await AnalyzeSingleAsync(name);
        await _fixture.Analyzer.ApplyChoiceAsync(item, new ManualChoice(MediaKind.Show, 1, OrderId: order));

        var again = Assert.Single(await AnalyzeAsync());
        if (expected == null)
        {
            Assert.NotEqual(ImportLevel.Sure, again.Level);
            return;
        }

        Assert.Equal(expected, Describe(again));
        Assert.Equal(ImportLevel.Sure, again.Level);

        // Zurück zur Zählung von TMDb
        await _fixture.Analyzer.ApplyChoiceAsync(item, new ManualChoice(MediaKind.Show, 1));
        Assert.Null(_fixture.Decisions.FindOrder(1));
    }

    [Theory]
    [InlineData("Dark S01E02 Titel 5.mkv", ImportLevel.Check)]
    [InlineData("Dark S01E02 Titel 2.mkv", ImportLevel.Sure)]
    [InlineData("Dark S01E02 Unbekannter Name.mkv", ImportLevel.Sure)]
    public async Task EpisodeTitleInTheName_IsCompared(string name, ImportLevel expected)
    {
        var item = await AnalyzeSingleAsync(name);

        Assert.Equal(expected, item.Level);
        Assert.Equal("Dark (2017) S01E02", Describe(item));
    }
}
