using MediaTaqqer.Core.FileSystem;
using MediaTaqqer.Core.Import;

namespace MediaTaqqer.Core.Tests;

public sealed class LibraryIndexTests : IDisposable
{
    private readonly TempDirectory _temp = new();

    private static readonly TitleInfo Show = new()
    {
        Kind = MediaKind.Show, TmdbId = 71446, Title = "Haus des Geldes", OriginalTitle = "La casa de papel", OtherTitles = ["Money Heist"], Year = 2017,
        ImdbId = "tt6468322", TvdbId = 327417
    };

    public void Dispose() => _temp.Dispose();

    private FolderMatch Find(params string[] folders)
    {
        foreach (var folder in folders) Directory.CreateDirectory(_temp.Combine(folder));
        return LibraryIndex.Read(_temp.Path, TestAccess.Everything).Find(Show);
    }

    [Theory]
    [InlineData("Haus des Geldes (2017) [tmdbid-71446]")]
    [InlineData("Ganz anders [tvdbid-327417]")]
    [InlineData("Haus des Geldes (2017)")]
    [InlineData("La Casa de Papel (2017)")]
    [InlineData("money heist (2017)")]
    public void ExistingFolder_IsFoundWithoutDoubt(string folder)
    {
        var match = Find("Dark (2017)", folder, "Zoo");

        Assert.Equal(_temp.Combine(folder), match.Path);
        Assert.Null(match.Issue);
    }

    [Theory]
    [InlineData("Haus des Geldes (2022)")]
    [InlineData("Haus des Geldes (2017) [tmdbid-112836]")]
    [InlineData("Haus des Geldes - Korea")]
    [InlineData(".Haus des Geldes (2017)")]
    public void FoldersOfOtherTitles_AreIgnored(string folder) => Assert.Null(Find(folder).Path);

    [Theory]
    [InlineData(null, true)]
    [InlineData("lost+found/", true)]
    [InlineData(".mediataqqer-papierkorb/", true)]
    [InlineData("liesmich.txt", true)]
    [InlineData("Dark (2017)/", false)]
    [InlineData("Dune (2021).mkv", false)]
    public void LibraryWithoutTitles_IsEmpty(string? entry, bool isEmpty)
    {
        if (entry?.EndsWith('/') == true) Directory.CreateDirectory(_temp.Combine(entry.TrimEnd('/')));
        else if (entry != null) _temp.CreateFile(entry);

        Assert.Equal(isEmpty, LibraryIndex.Read(_temp.Path, TestAccess.Everything).IsEmpty);
        Assert.Equal(isEmpty, LibraryIndex.IsEmptyLibrary(_temp.Path));
    }

    [Fact]
    public void FolderWithoutYear_NeedsConfirmation()
    {
        var match = Find("Haus des Geldes");

        Assert.Equal(_temp.Combine("Haus des Geldes"), match.Path);
        Assert.Equal(ImportLevel.Check, match.Issue!.Level);
    }

    [Theory]
    [InlineData("<tvshow><uniqueid type=\"tmdb\" default=\"true\">71446</uniqueid></tvshow>", true)]
    [InlineData("<tvshow><actor><tmdbid>71446</tmdbid></actor><imdb_id>tt6468322</imdb_id></tvshow>", true)]
    [InlineData("https://www.themoviedb.org/tv/71446-la-casa-de-papel", true)]
    [InlineData("<tvshow><tmdbid>112836</tmdbid></tvshow>", false)]
    public void Nfo_ConfirmsOrExcludesAFolder(string nfo, bool belongs)
    {
        _temp.CreateFile(Path.Combine("Haus des Geldes", "tvshow.nfo"), nfo);
        var match = Find();

        Assert.Equal(belongs ? _temp.Combine("Haus des Geldes") : null, match.Path);
        Assert.Null(match.Issue);
    }

    [Fact]
    public void Nfo_FindsAFolderWithAnUnrelatedName()
    {
        _temp.CreateFile(Path.Combine("HdG", "tvshow.nfo"), "<tvshow><tvdbid>327417</tvdbid></tvshow>");
        Assert.Equal(_temp.Combine("HdG"), Find("Dark").Path);
    }

    [Fact]
    public void SeveralFolders_NeedADecision()
    {
        Assert.Contains("Mehrere Ordner", Find("Haus des Geldes (2017)", "Money Heist (2017)").Issue!.Message);
        // Die ID schlägt alle Namen
        Assert.Null(Find("X [tmdbid-71446]").Issue);
    }

    [Theory]
    [InlineData("Staffel 1", 1, true)]
    [InlineData("Season 01", 1, true)]
    [InlineData("1. Staffel", 1, true)]
    [InlineData("s1", 1, true)]
    [InlineData("Specials", 0, true)]
    [InlineData("Season 10", 1, false)]
    [InlineData("Extras", 0, false)]
    public void SeasonFolders_AreRecognized(string folder, int season, bool isFound)
    {
        Directory.CreateDirectory(_temp.Combine(folder));
        Assert.Equal(isFound ? _temp.Combine(folder) : null, LibraryIndex.FindSeasonFolder(_temp.Path, season));
    }

    [Theory]
    [InlineData("Staffel 1", 2, "Staffel 2")]
    [InlineData("Season 01", 12, "Season 12")]
    [InlineData("1. Staffel", 2, "2. Staffel")]
    [InlineData("Staffel 1", 0, null)]
    [InlineData("Specials", 1, null)]
    public void NewSeasonFolders_FollowTheExistingStyle(string existing, int season, string? expected)
    {
        Directory.CreateDirectory(_temp.Combine(existing));
        Assert.Equal(expected, LibraryIndex.GetSeasonFolderLike(_temp.Path, season));
    }

    [Fact]
    public void Seasons_AreReadWithTheirEpisodes()
    {
        _temp.CreateFile("Staffel 1/Dark S01E01.mkv");
        _temp.CreateFile("Staffel 1/02.mkv");
        _temp.CreateFile("Staffel 1/Sample/Dark S01E09.mkv");
        _temp.CreateFile("Specials/Dark S00E01.mkv");
        _temp.CreateFile("Dark S02E03-E04.mkv");
        _temp.CreateFile("Season 03/notiz.txt");

        var seasons = LibraryIndex.ReadSeasons(_temp.Path);

        Assert.Equal([0, 1, 2], seasons.Keys.Order());
        Assert.Contains(1, seasons[1]);
        Assert.DoesNotContain(9, seasons[1]);
        Assert.Equal([3, 4], seasons[2].Order());
        Assert.Empty(LibraryIndex.ReadSeasons(_temp.Combine("fehlt")));
    }

    [Fact]
    public void FlatShows_StayFlat()
    {
        Assert.Null(LibraryIndex.FindSeasonFolder(_temp.Path, 1));
        _temp.CreateFile("Dark S01E01.mkv");
        Assert.Equal(_temp.Path, LibraryIndex.FindSeasonFolder(_temp.Path, 1));

        Directory.CreateDirectory(_temp.Combine("Season 02"));
        Assert.Null(LibraryIndex.FindSeasonFolder(_temp.Path, 1));
    }
}
