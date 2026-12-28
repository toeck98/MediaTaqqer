using System.Net;
using System.Text;
using MediaTaqqer.Core.FileSystem;
using MediaTaqqer.Core.Import;
using MediaTaqqer.Library.Catalog;
using MediaTaqqer.Library.Jellyfin;
using MediaTaqqer.Library.Settings;

namespace MediaTaqqer.Library.Tests;

/// <summary>Antworten sind Jellyfin 12.4 nachgebildet.</summary>
public sealed class JellyfinTests : IDisposable
{
    private readonly TempDirectory _temp = new();
    private readonly List<(string Address, string? Authorization, string Body)> _requests = [];
    private Func<string, HttpResponseMessage> _answer = _ => Json("{}");

    public void Dispose() => _temp.Dispose();

    private static HttpResponseMessage Json(string body, HttpStatusCode status = HttpStatusCode.OK) =>
        new(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    private JellyfinClient CreateClient() => new(new StubHttpClientFactory
    {
        Responder = request =>
        {
            var address = request.RequestUri!.PathAndQuery;
            _requests.Add((address, request.Headers.Authorization?.ToString(), request.Content?.ReadAsStringAsync().Result ?? string.Empty));
            return _answer(address);
        }
    });

    private static JellyfinSettings Connection(params (string Local, string Remote)[] paths) => new()
    {
        Url = "http://jellyfin:8096/basis/", ApiKey = "geheim", Paths = paths.Select(p => new JellyfinPath { Local = p.Local, Remote = p.Remote }).ToList()
    };

    private static LibraryCategory Category(string path, MediaKind kind = MediaKind.Show) => new() { Kind = kind, Folders = [new CategoryFolder { Path = path }] };

    private static LibraryFolder Library(string path, MediaKind kind = MediaKind.Show) => new(Category(path, kind), path);

    private JellyfinPathMapper CreateMapper(string remote = "/data/serien") =>
        new(Connection((_temp.Combine("serien"), remote)), new CategorySet([Category(_temp.Combine("serien"))]));

    [Theory]
    [InlineData("/data/serien", "/data/serien/Dark/Season 01/x.mkv")]
    [InlineData("/data/serien/", "/data/serien/Dark/Season 01/x.mkv")]
    [InlineData("/", "/Dark/Season 01/x.mkv")]
    [InlineData(@"D:\Serien", @"D:\Serien\Dark\Season 01\x.mkv")]
    [InlineData(@"\\nas\serien\", @"\\nas\serien\Dark\Season 01\x.mkv")]
    public void Paths_TranslateBothWays(string remoteFolder, string expected)
    {
        var mapper = CreateMapper(remoteFolder);
        var local = _temp.Combine("serien", "Dark", "Season 01", "x.mkv");

        Assert.Equal(expected, mapper.ToRemote(local));
        Assert.Equal(local, mapper.ToLocal(expected));
    }

    [Fact]
    public void Paths_OutsideTheLibraryOrInTheRecycleBin_AreNotTranslated()
    {
        var mapper = CreateMapper();

        Assert.Null(mapper.ToRemote(_temp.Combine("serien2", "x.mkv")));
        Assert.Null(mapper.ToRemote(_temp.Combine("serien", RecycleBin.FolderName, "x.mkv")));
        Assert.Null(mapper.ToLocal("/data/serien2/x.mkv"));
    }

    [Fact]
    public void Propose_PrefersTheSameNameOfTheRightKind()
    {
        JellyfinFolder[] folders = [new("Filme", "movies", ["/data/filme"]), new("Serien", "tvshows", ["/data/serien", "/data/anime"])];

        Assert.Equal("/data/serien", JellyfinPathMapper.Propose(Library("/media/Serien"), folders));
        Assert.Equal("/data/filme", JellyfinPathMapper.Propose(Library("/media/movies", MediaKind.Movie), folders));
        Assert.Null(JellyfinPathMapper.Propose(Library("/media/shows"), folders));
    }

    [Fact]
    public async Task Items_IncludeAllVersions()
    {
        _answer = address => address.Contains("Ids=")
            ? Json("""{"Items":[{"Id":"m","Type":"Movie","MediaSources":[{"Path":"/f/A - 1080p.mkv"},{"Path":"/f/A - 720p.mkv"}]}]}""")
            : Json("""
                {"Items":[
                  {"Id":"m","Type":"Movie","Name":"A","Path":"/f/A - 1080p.mkv","MediaSourceCount":2,"ProviderIds":{"Imdb":"tt1","Tmdb":"10"}},
                  {"Id":"e","Type":"Episode","Name":"E","Path":"/s/E.mkv","SeriesId":"s","SeriesName":"S","ParentIndexNumber":2,"IndexNumber":3,"IndexNumberEnd":4,"ProviderIds":{}},
                  {"Id":"v","Type":"Episode","Name":"nur angekündigt"}]}
                """);

        var items = await CreateClient().GetItemsAsync(Connection());

        Assert.Equal(["m", "e"], items.Select(i => i.Id));
        Assert.Equal(10, items[0].TmdbId);
        Assert.Equal(["/f/A - 1080p.mkv", "/f/A - 720p.mkv"], items[0].Paths);
        Assert.Equal((2, 3, 4, null), (items[1].Season, items[1].Episode, items[1].LastEpisode, items[1].TmdbId));
        Assert.All(_requests, r => Assert.Equal("MediaBrowser Token=\"geheim\"", r.Authorization));
        Assert.StartsWith("/basis/Items?", _requests[0].Address);
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, "", "lehnt den API-Schlüssel ab")]
    [InlineData(HttpStatusCode.Redirect, "", "leitet auf https://neu/ um")]
    [InlineData(HttpStatusCode.OK, "<html>", "antwortet nicht wie Jellyfin")]
    public async Task Errors_AreExplained(HttpStatusCode status, string body, string expected)
    {
        _answer = _ =>
        {
            var response = Json(body, status);
            if (status == HttpStatusCode.Redirect) response.Headers.Location = new Uri("https://neu/?x=1");
            return response;
        };

        var ex = await Assert.ThrowsAsync<JellyfinException>(() => CreateClient().GetInfoAsync(Connection()));

        Assert.Contains(expected, ex.Message);
    }

    private CatalogFile File(string name, int season, params int[] episodes) =>
        new() { Path = _temp.Combine("serien", "Dark", name), SizeBytes = 1, ModifiedUtc = default, Season = season, Episodes = episodes };

    private CatalogEntry Dark(params CatalogFile[] files) => new(
        new CatalogTitle { Id = 5, Kind = MediaKind.Show, Path = _temp.Combine("serien", "Dark"), Title = "Dark", Year = 2017, TmdbId = 1, MatchState = TitleMatchState.Sure }, files, []);

    private static JellyfinItem Series(int? tmdbId) => new() { Id = "s", Type = JellyfinItemType.Series, Name = "Andere", TmdbId = tmdbId, Paths = ["/data/serien/Dark"] };

    private static JellyfinItem Episode(string name, int? season, int? episode, int? last = null) => new()
    {
        Id = name, Type = JellyfinItemType.Episode, SeriesId = "s", SeriesName = "Dark", Season = season, Episode = episode, LastEpisode = last, Paths = [$"/data/serien/Dark/{name}"]
    };

    private List<JellyfinFinding> Compare(CatalogEntry entry, JellyfinItem[] items, Func<string, bool>? exists = null, string location = "/data/serien") =>
        JellyfinCheck.Compare([entry], [new JellyfinFolder("Serien", "tvshows", [location])], items, CreateMapper(), exists ?? (_ => true));

    [Fact]
    public void Compare_WithoutDifferences_FindsNothing()
    {
        Assert.Empty(Compare(Dark(File("1.mkv", 1, 1), File("2.mkv", 1, 2, 3)), [Series(1), Episode("1.mkv", 1, 1), Episode("2.mkv", 1, 2, 3)]));
    }

    [Fact]
    public void Compare_FindsEveryKindOfDifference()
    {
        var gone = _temp.Combine("serien", "Dark", "weg.mkv");
        var findings = Compare(
            Dark(File("1.mkv", 1, 1), File("2.mkv", 1, 2), File("3.mkv", 1, 3), File("4.mkv", 1, 4)),
            [Series(99), Episode("1.mkv", 1, 1), Episode("2.mkv", 1, 5), Episode("3.mkv", null, null), Episode("weg.mkv", 1, 9)],
            path => path != gone);

        Assert.Equal(
            [JellyfinFindingKind.WrongTitle, JellyfinFindingKind.WrongEpisode, JellyfinFindingKind.WrongEpisode, JellyfinFindingKind.Missing, JellyfinFindingKind.Stale],
            findings.Select(f => f.Kind));
        Assert.Contains("„Andere“ (TMDb 99 statt 1)", findings[0].Message);
        Assert.Contains("S01E05 statt S01E02", findings[1].Message);
        Assert.Contains("keine Folge statt S01E03", findings[2].Message);
        Assert.EndsWith("4.mkv", findings[3].Message);
        Assert.Equal([gone], findings[4].Paths);
    }

    [Fact]
    public void Compare_UnidentifiedSeries()
    {
        Assert.Equal(JellyfinFindingKind.Unidentified, Assert.Single(Compare(Dark(File("1.mkv", 1, 1)), [Series(null), Episode("1.mkv", 1, 1)])).Kind);
    }

    [Fact]
    public void Compare_WrongMapping_IsOneFindingInsteadOfThousands()
    {
        Assert.Equal(JellyfinFindingKind.UnknownFolder, Assert.Single(Compare(Dark(File("1.mkv", 1, 1)), [], location: "/anders")).Kind);
    }

    [Fact]
    public void Compare_DisconnectedDrive_ReportsNothing()
    {
        Assert.Empty(Compare(Dark(File("1.mkv", 1, 1)), [Series(1), Episode("1.mkv", 1, 1)], _ => false));
    }

    [Fact]
    public async Task Updater_ReportsMovesAndUndo_AndKeepsThemWhenJellyfinIsDown()
    {
        using var history = new HistoryFixture();
        var settings = new SettingsService(_temp.Combine("settings.json"));
        var library = _temp.Combine("serien");
        var connection = Connection((library, "/data/serien"));
        await settings.SaveSettingsAsync(new AppSettings { Jellyfin = connection, Libraries = [new LibrarySettings { Path = library }] });
        using var updater = new JellyfinUpdater(history.History, settings, CreateClient());

        var source = _temp.CreateFile("eingang/neu.mkv", "x");
        var target = _temp.Combine("serien", "Dark", "1.mkv");
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        using (var recording = history.History.Begin("Test")) TestAccess.Operations.MoveFile(source, target, recording);

        _answer = _ => Json("", HttpStatusCode.ServiceUnavailable);
        await Assert.ThrowsAsync<JellyfinException>(() => updater.SendAsync());
        Assert.NotNull(updater.LastError);

        _answer = _ => new HttpResponseMessage(HttpStatusCode.NoContent);
        Assert.Equal(1, await updater.SendAsync());
        Assert.Equal("/basis/Library/Media/Updated", _requests[^1].Address);
        Assert.Contains("""{"Path":"/data/serien/Dark/1.mkv","UpdateType":"Created"}""", _requests[^1].Body);
        Assert.Equal(0, await updater.SendAsync());

        Assert.Empty((await history.UndoLatestAsync()).Errors);
        Assert.Equal(1, await updater.SendAsync());
        Assert.Contains("Deleted", _requests[^1].Body);
    }

    [Fact]
    public async Task Updater_SwitchedOff_ForgetsChanges()
    {
        using var history = new HistoryFixture();
        var settings = new SettingsService(_temp.Combine("settings.json"));
        using var updater = new JellyfinUpdater(history.History, settings, CreateClient());
        var file = _temp.CreateFile("serien/a.mkv", "x");
        using (var recording = history.History.Begin("Test")) TestAccess.Operations.MoveFile(file, _temp.Combine("serien", "b.mkv"), recording);

        Assert.Equal(0, await updater.SendAsync());
        Assert.Empty(_requests);
    }

    [Fact]
    public void Settings_AreCopiedDeeply_AndChecked()
    {
        var settings = new AppSettings { Jellyfin = Connection(("a", "b")) };
        settings.Clone().Jellyfin.Paths[0].Remote = "c";

        Assert.Equal("b", settings.Jellyfin.GetRemotePath("a"));
        Assert.Null(settings.Jellyfin.GetProblem());
        Assert.Null(new JellyfinSettings().GetProblem());
        Assert.NotNull(new JellyfinSettings { Url = "jellyfin:8096", ApiKey = "x" }.GetProblem());
        Assert.NotNull(new JellyfinSettings { Url = "http://jellyfin" }.GetProblem());
    }
}
