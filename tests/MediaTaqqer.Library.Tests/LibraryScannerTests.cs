using MediaTaqqer.Core.Import;
using MediaTaqqer.Core.Media;
using MediaTaqqer.Core.Parsing;
using MediaTaqqer.Library.Catalog;

namespace MediaTaqqer.Library.Tests;

public sealed class LibraryScannerTests : IDisposable
{
    private readonly ImportFixture _fixture = new();

    public void Dispose() => _fixture.Dispose();

    private string Add(string path) => _fixture.Temp.CreateFile(path, path);

    private Task<ScanSummary> ScanAsync() => _fixture.Scanner.ScanAsync();

    private CatalogEntry Get(string title) => Assert.Single(_fixture.Catalog.GetEntries(), e => e.Title.Title == title);

    private static string Describe(CatalogEntry entry) =>
        $"{entry.Title.DisplayName} {entry.Title.MatchState}: {string.Join(' ', entry.Files.Select(f => f.Season == null ? f.FileName : $"S{f.Season:00}{string.Concat(f.Episodes.Select(e => $"E{e:00}"))}"))}";

    private static List<string> Missing(CatalogEntry entry, DateTime? today = null) =>
        LibraryReports.GetMissingEpisodes(entry, today ?? new DateTime(2026, 6, 1)).Select(e => $"S{e.Season:00}E{e.Number:00}").ToList();

    [Fact]
    public async Task ExistingLibrary_IsMatchedToTitles()
    {
        Add("serien/Dark (2017)/Staffel 1/Dark - S01E01.mkv");
        Add("serien/Dark (2017)/Staffel 1/Dark - S01E02-E03.mkv");
        Add("serien/Money Heist/Season 01/Money Heist S01E01.mkv");
        Add("serien/Völlig Unbekannt/Staffel 1/S01E01.mkv");
        Add("filme/Inception (2010)/Inception (2010).mkv");
        Add("filme/Sammlung/Die Verurteilten (1994)/Die Verurteilten (1994).mkv");
        Add("filme/Dune.2021.German.1080p.WEB.x264-GRP.mkv");

        var summary = await ScanAsync();

        Assert.Empty(summary.Problems);
        Assert.Equal((7 - 1, 7, 7), (summary.Titles, summary.Files, summary.ReadFiles));
        Assert.Equal(
            [
                "Dark (2017) Sure: S01E01 S01E02E03",
                "Die Verurteilten (1994) Sure: Die Verurteilten (1994).mkv",
                "Dune (2021) Sure: Dune.2021.German.1080p.WEB.x264-GRP.mkv",
                "Haus des Geldes (2017) Sure: S01E01",
                "Inception (2010) Sure: Inception (2010).mkv",
                "Völlig Unbekannt Open: S01E01"
            ],
            _fixture.Catalog.GetEntries().Select(Describe).Order(StringComparer.Ordinal));
        Assert.True(Get("Dune").Title.IsLooseFile);
        Assert.False(string.IsNullOrEmpty(Get("Völlig Unbekannt").Title.Note));
    }

    [Fact]
    public void Tracks_SurviveTheDatabase()
    {
        var details = new MediaDetails
        {
            Duration = TimeSpan.FromMinutes(42), Width = 1920, Height = 1080, Hdr = HdrFormats.Hdr10, VideoCodec = "HEVC", AudioTrackCount = 1,
            Tracks = [new MkvTrack { Id = 1, Type = TrackType.Audio, Language = "ger", Name = "Deutsch", IsDefault = true }]
        };
        var file = new CatalogFile { Path = "/x.mkv", SizeBytes = 5, ModifiedUtc = new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc), Details = details, Subtitles = ["x.de.srt"] };
        var id = _fixture.Catalog.Save(new CatalogTitle { Kind = MediaKind.Movie, Path = "/x", Title = "X" }, [file], []);

        var read = Assert.Single(_fixture.Catalog.GetEntry(id)!.Files);

        Assert.Equivalent(file, read, strict: true);
    }

    [Fact]
    public async Task SecondScan_ReadsOnlyWhatChanged()
    {
        Add("serien/Dark (2017)/Staffel 1/Dark - S01E01.mkv");
        Add("serien/Dark (2017)/Staffel 1/Dark - S01E02.mkv");
        var movie = Add("filme/Inception (2010)/Inception (2010).mkv");
        await ScanAsync();
        _fixture.TakeReads();
        _fixture.Server.Requests.Clear();

        var second = await ScanAsync();

        Assert.Equal((3, 0), (second.Files, second.ReadFiles));
        Assert.Empty(_fixture.TakeReads());
        Assert.Empty(_fixture.Server.Requests);

        File.WriteAllText(movie, "neue Fassung mit anderer Größe");
        await ScanAsync();
        Assert.Equal(["Inception (2010).mkv"], _fixture.TakeReads());
    }

    [Fact]
    public async Task RenamedFolder_IsRecognizedWithoutReading()
    {
        var file = Add("filme/Inception/Inception.mkv");
        await ScanAsync();
        _fixture.TakeReads();

        Directory.Move(Path.GetDirectoryName(file)!, _fixture.Temp.Combine("filme/Inception (2010)"));
        await ScanAsync();

        Assert.Empty(_fixture.TakeReads());
        var entry = Assert.Single(_fixture.Catalog.GetEntries());
        Assert.EndsWith("Inception (2010)", entry.Title.Path);
        Assert.NotNull(Assert.Single(entry.Files).Details);
    }

    [Fact]
    public async Task SeasonWithGap_ReportsExactlyTheAiredEpisodes()
    {
        foreach (var number in new[] { 1, 2, 4, 5, 6, 7, 9, 10 }) Add($"serien/Dark (2017)/Staffel 1/Dark - S01E{number:00}.mkv");
        await ScanAsync();
        var dark = Get("Dark");

        // Staffel n beginnt am 1. Januar 2017 + n, danach täglich eine Folge
        Assert.Equal(["S01E03", "S01E08"], Missing(dark, new DateTime(2018, 12, 31)));
        Assert.Equal(["S01E03"], Missing(dark, new DateTime(2018, 1, 7)));
        Assert.Equal(["S01E03", "S01E08", "S02E01", "S02E02"], Missing(dark, new DateTime(2019, 1, 2)));
    }

    [Fact]
    public async Task Specials_AreNeverMissing()
    {
        for (var number = 1; number <= 6; number++) Add($"serien/Das Büro (2005)/Staffel 1/S01E{number:00}.mkv");
        await ScanAsync();

        Assert.Empty(Missing(Get("Das Büro")));
    }

    [Fact]
    public async Task ClearedCatalog_IsRebuiltWithoutLoss()
    {
        Add("serien/Dark (2017)/Staffel 1/Dark - S01E01.mkv");
        Add("serien/Büroserie/Staffel 1/S01E01.mkv");
        Add("filme/Inception (2010)/Inception (2010).mkv");
        await ScanAsync();
        await _fixture.Scanner.AssignAsync(Get("Büroserie").Title, 4);
        var before = _fixture.Catalog.GetEntries();

        _fixture.Catalog.Clear();
        Assert.Empty(_fixture.Catalog.GetTitles());
        await ScanAsync();

        var after = _fixture.Catalog.GetEntries();
        Assert.Equal(before.Select(e => e.Title with { Id = 0 }), after.Select(e => e.Title with { Id = 0 }));
        Assert.Equal(before.Select(Describe), after.Select(Describe));
        Assert.Equal(before.Select(e => e.Episodes.Count), after.Select(e => e.Episodes.Count));
        Assert.Equal(TitleMatchState.Manual, Get("The Office").Title.MatchState);
    }

    [Fact]
    public async Task ExtrasAndSystemFolders_AreIgnored()
    {
        Add("filme/Inception (2010)/Inception (2010).mkv");
        Add("filme/Inception (2010)/extras/Making of.mkv");
        Add("filme/Inception (2010)/Trailers/Trailer 1.mkv");
        Add("filme/#recycle/Alt (1999).mkv");
        Add("filme/.papierkorb/Alt (1999)/Alt.mkv");
        Add("filme/Aussen vor/.ignore");
        Add("filme/Aussen vor/Film (2001).mkv");
        Add("serien/@eaDir/x/S01E01.mkv");
        Add("serien/Dark/Staffel 1/S01E01.mkv");
        Add("serien/Dark/Staffel 1/Featurettes/Making of.mkv");

        await ScanAsync();

        Assert.Equal(["Dark", "Inception"], _fixture.Catalog.GetTitles().Select(t => t.Title).Order());
        Assert.All(_fixture.Catalog.GetEntries(), e => Assert.Single(e.Files));
    }

    [Fact]
    public async Task MissingDrive_KeepsTheCatalog()
    {
        Add("serien/Dark (2017)/Staffel 1/Dark - S01E01.mkv");
        await ScanAsync();

        Directory.Move(_fixture.Temp.Combine("serien/Dark (2017)"), _fixture.Temp.Combine("weg"));
        Assert.Single((await ScanAsync()).Problems);
        Assert.Single(_fixture.Catalog.GetTitles());

        Directory.Delete(_fixture.Temp.Combine("serien"));
        Assert.Single((await ScanAsync()).Problems);
        Assert.Single(_fixture.Catalog.GetTitles());
    }

    [Fact]
    public async Task RemovedTitles_DisappearFromTheCatalog()
    {
        Add("filme/Inception (2010)/Inception (2010).mkv");
        Add("filme/Dune (2021)/Dune (2021).mkv");
        await ScanAsync();

        Directory.Delete(_fixture.Temp.Combine("filme/Dune (2021)"), recursive: true);
        await ScanAsync();

        Assert.Equal(["Inception"], _fixture.Catalog.GetTitles().Select(t => t.Title));
    }

    [Fact]
    public async Task WithoutTmdb_FilesAreStillReadAndMatchedLater()
    {
        Add("serien/Dark (2017)/Staffel 1/Dark - S01E01.mkv");
        await _fixture.ConfigureAsync(s => s.TmdbApiKey = "");

        var summary = await ScanAsync();

        Assert.Single(summary.Problems);
        Assert.Equal("Dark (2017) Open: S01E01", Describe(Get("Dark")));

        await _fixture.ConfigureAsync(_ => { });
        await ScanAsync();
        Assert.Equal(TitleMatchState.Sure, Get("Dark").Title.MatchState);
    }

    [Fact]
    public async Task NfoId_WinsOverTheFolderName()
    {
        Add("filme/Irgendein Film/film.mkv");
        _fixture.Temp.CreateFile("filme/Irgendein Film/movie.nfo", "<movie><uniqueid type=\"tmdb\">11</uniqueid></movie>");

        await ScanAsync();

        Assert.Equal(TitleMatchState.Sure, Get("Die Verurteilten").Title.MatchState);
    }

    [Fact]
    public async Task AbsoluteNumbers_BecomeSeasonAndEpisode()
    {
        Add("serien/Dark (2017)/Dark - 012.mkv");
        await ScanAsync();

        Assert.Equal("Dark (2017) Sure: S02E02", Describe(Get("Dark")));
    }

    [Fact]
    public async Task Titles_AreRefreshedAfterAWeek()
    {
        Add("serien/Dark (2017)/Staffel 1/Dark - S01E01.mkv");
        await ScanAsync();
        var first = Get("Dark").Title.RefreshedAt;

        _fixture.Clock.Now += TimeSpan.FromDays(6);
        await ScanAsync();
        Assert.Equal(first, Get("Dark").Title.RefreshedAt);

        _fixture.Clock.Now += TimeSpan.FromDays(2);
        await ScanAsync();
        Assert.Equal(_fixture.Clock.Now, Get("Dark").Title.RefreshedAt);
    }

    [Fact]
    public async Task FolderWithDifferentMovies_IsNotOneMovie()
    {
        Add("filme/Action/Inception.2010.mkv");
        Add("filme/Action/Dune.2021.mkv");
        Add("filme/Die Verurteilten (1994)/Die Verurteilten (1994) - 1080p.mkv");
        Add("filme/Die Verurteilten (1994)/Die Verurteilten (1994) - Langfassung.mkv");
        await ScanAsync();

        Assert.Equal(["Die Verurteilten 2", "Dune 1", "Inception 1"], _fixture.Catalog.GetEntries().Select(e => $"{e.Title.Title} {e.Files.Count}").Order());
    }

    [Fact]
    public async Task SameMovieInTwoFolders_IsReported()
    {
        Add("filme/Inception (2010)/Inception (2010).mkv");
        Add("filme/Alt/inception.2010.mkv");
        Add("filme/Dune (2021)/Dune (2021).mkv");
        await ScanAsync();

        var titles = TitleSummary.CreateAll(_fixture.Catalog.GetEntries(), DateTime.Today);

        Assert.Equal(["Inception", "Inception"], titles.Where(t => t.SameTitle.Count == 1).Select(t => t.Title.Title));
    }

    [Fact]
    public async Task Inbox_FindsFoldersAssignedByHand()
    {
        Add("serien/Büroserie/Staffel 1/S01E01.mkv");
        Add("filme/Dune.2021.German.1080p.mkv");
        await ScanAsync();
        await _fixture.Scanner.AssignAsync(Get("Büroserie").Title, 4);
        _fixture.Add("The.Office.2001.S01E02.mkv");
        _fixture.Add("Dune.2021.2160p.mkv", 155);

        var plan = await _fixture.PlanAsync();

        Assert.Contains(plan, p => p.TitleFolder == _fixture.Temp.Combine("serien", "Büroserie") && !p.IsNewTitleFolder);
        Assert.Contains(plan, p => p.Issues.Any(i => i.Message.Contains("ohne eigenen Ordner")));
    }

    [Fact]
    public async Task Import_UpdatesTheCatalog()
    {
        Add("serien/Dark (2017)/Staffel 1/Dark - S01E01.mkv");
        await ScanAsync();
        _fixture.Add("Dark.S01E02.mkv");
        await _fixture.Session.ReadAsync(_fixture.Inbox);

        await _fixture.Session.ExecuteAsync();

        Assert.Equal("Dark (2017) Sure: S01E01 S01E02", Describe(Get("Dark")));
    }

    [Fact]
    public async Task Duplicates_IgnoreMultiPartMovies()
    {
        Add("filme/Inception (2010)/Inception (2010) - 1080p.mkv");
        Add("filme/Inception (2010)/Inception (2010) - 2160p.mkv");
        Add("filme/Dune (2021)/Dune (2021) CD1.avi");
        Add("filme/Dune (2021)/Dune (2021) CD2.avi");
        Add("serien/Dark (2017)/Staffel 1/Dark - S01E01-E02.mkv");
        Add("serien/Dark (2017)/Staffel 1/Dark - S01E02.mkv");
        Add("serien/Dark (2017)/Staffel 1/Dark - S01E99.mkv");
        await ScanAsync();

        Assert.Equal(2, Assert.Single(LibraryReports.GetDuplicates(Get("Inception"))).Files.Count);
        Assert.Empty(LibraryReports.GetDuplicates(Get("Dune")));
        var episode = Assert.Single(LibraryReports.GetDuplicates(Get("Dark")));
        Assert.Equal((1, 2), (episode.Season, episode.Episode));
        Assert.EndsWith("S01E99.mkv", Assert.Single(LibraryReports.GetUnknownFiles(Get("Dark"))).Path);
    }
}
