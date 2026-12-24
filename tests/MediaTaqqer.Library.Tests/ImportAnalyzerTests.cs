using MediaTaqqer.Core.FileSystem;
using MediaTaqqer.Core.Import;
using MediaTaqqer.Core.Media;
using MediaTaqqer.Library.Data;
using MediaTaqqer.Library.Import;
using MediaTaqqer.Library.MediaTools;
using MediaTaqqer.Library.Settings;

namespace MediaTaqqer.Library.Tests;

/// <summary>Der ganze Weg vom Eingangsordner zum Vorschlag, mit einem kleinen TMDb-Bestand.</summary>
public sealed class ImportAnalyzerTests : IDisposable
{
    /// <summary>Liefert je Datei die im Test festgelegte Laufzeit, sonst 50 Minuten.</summary>
    private sealed class FakeDetailsReader() : MediaDetailsReader(null!, TestAccess.Everything)
    {
        public Dictionary<string, int> Minutes { get; } = [];

        public override Task<MediaDetails?> ReadAsync(string filePath, CancellationToken ct = default) => Task.FromResult<MediaDetails?>(new MediaDetails
        {
            Duration = TimeSpan.FromMinutes(Minutes.GetValueOrDefault(Path.GetFileName(filePath), 50)),
            AudioTrackCount = 1
        });
    }

    private readonly TempDirectory _temp = new();
    private readonly StubTmdbServer _server = new();
    private readonly AppDatabase _database;
    private readonly FakeDetailsReader _details = new();
    private readonly ImportAnalyzer _analyzer;
    private readonly string _inbox;

    public ImportAnalyzerTests()
    {
        _inbox = _temp.Combine("eingang");
        Directory.CreateDirectory(_inbox);
        _database = new AppDatabase(_temp.Combine(AppDatabase.FileName));
        var settings = new SettingsService(_temp.Combine("settings.json"));
        settings.SaveSettingsAsync(new AppSettings { TmdbApiKey = "key" }).GetAwaiter().GetResult();

        var tmdb = _server.CreateService(settings);
        var decisions = new ImportDecisions(_database);
        _analyzer = new ImportAnalyzer(
            new FileService(TestAccess.Everything), _details, new TitleMatcher(tmdb, decisions), new EpisodeResolver(tmdb), decisions);

        _server.BodyFor = new TmdbCatalog()
            .AddShow(1, "Dark", 2017, new() { [1] = TmdbCatalog.Episodes(10), [2] = TmdbCatalog.Episodes(8), [3] = TmdbCatalog.Episodes(8) }, runtime: 50)
            .AddShow(2, "Haus des Geldes", 2017, new() { [1] = TmdbCatalog.Episodes(13) }, original: "La casa de papel", language: "es", others: ["Money Heist"])
            .AddShow(3, "Das Büro", 2005, new() { [0] = TmdbCatalog.Episodes(3), [1] = TmdbCatalog.Episodes(6) }, original: "The Office", popularity: 90)
            .AddShow(4, "The Office", 2001, new() { [1] = TmdbCatalog.Episodes(6) }, popularity: 20)
            .AddMovie(10, "Inception", 2010, runtime: 148)
            .AddMovie(11, "Die Verurteilten", 1994, original: "The Shawshank Redemption", runtime: 142)
            .AddMovie(12, "Dune", 1984, popularity: 20, runtime: 137)
            .AddMovie(13, "Dune", 2021, popularity: 80, runtime: 155)
            .AddMovie(14, "Dune Teil Eins", 2005, runtime: 100)
            .AddMovie(15, "Dune Buggy", 1995)
            .Answer;
    }

    public void Dispose()
    {
        _database.Dispose();
        _temp.Dispose();
    }

    private void Add(string path, int? minutes = null)
    {
        File.SetLastWriteTime(_temp.CreateFile(Path.Combine("eingang", path)), new DateTime(2020, 1, 1));
        if (minutes != null) _details.Minutes[Path.GetFileName(path)] = minutes.Value;
    }

    private async Task<List<ImportItem>> AnalyzeAsync() => (await _analyzer.AnalyzeAsync(_inbox)).Items;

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
        Assert.Single(_server.Requests, r => r.StartsWith("/3/search/tv"));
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
        var corrected = await _analyzer.ApplyChoiceAsync(item, new ManualChoice(MediaKind.Show, 4));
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

        var corrected = await _analyzer.ApplyChoiceAsync(item, new ManualChoice(MediaKind.Show, 1, 2, [7]));

        Assert.Equal("Dark (2017) S02E07", Describe(corrected));
        Assert.Equal(ImportLevel.Sure, corrected.Level);
    }
}
