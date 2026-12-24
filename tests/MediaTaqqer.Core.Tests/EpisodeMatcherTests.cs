using MediaTaqqer.Core.Matching;
using MediaTaqqer.Core.Media;
using Xunit;

namespace MediaTaqqer.Core.Tests;

public class EpisodeMatcherTests
{
    private static MediaFile FileNamed(string name) => new()
    {
        FileName = name,
        FullPath = "/media/" + name,
        DirectoryPath = "/media",
        Extension = Path.GetExtension(name)
    };

    private static List<Episode> Episodes(params int[] numbers) =>
        numbers.Select(n => new Episode { EpisodeNumber = n, Title = $"Titel {n}" }).ToList();

    private static List<EpisodeAssignment> Match(IEnumerable<string> names, List<Episode> episodes, int season = 1) =>
        EpisodeMatcher.MatchByNumber(names.Select(FileNamed), episodes, season);

    [Fact]
    public void MissingFile_DoesNotShiftFollowingFiles()
    {
        var result = Match(["Show.S01E01.mkv", "Show.S01E02.mkv", "Show.S01E04.mkv"], Episodes(1, 2, 3, 4));

        Assert.Equal([1, 2, 4], result.Select(a => a.Episode!.EpisodeNumber));
    }

    [Fact]
    public void FileWithoutSeason_IsOnlyMatchedInTheFirstSeason()
    {
        Assert.Equal(5, Match(["Show - Folge 5.mkv"], Episodes(5))[0].Episode!.EpisodeNumber);

        var later = Match(["Show - Folge 5.mkv"], Episodes(5), season: 2)[0];
        Assert.Null(later.Episode);
        Assert.Contains("keine Staffel", later.Reason);
    }

    [Fact]
    public void MissingFile_IsReportedAsEpisodeWithoutFile()
    {
        var episodes = Episodes(1, 2, 3, 4);
        var result = Match(["Show.S01E01.mkv", "Show.S01E02.mkv", "Show.S01E04.mkv"], episodes);

        Assert.Equal([3], EpisodeMatcher.FindMissing(episodes, result).Select(e => e.EpisodeNumber));
    }

    [Fact]
    public void EpisodeMissingInList_LeavesOnlyThatFileOpen()
    {
        var result = Match(["Show.S01E01.mkv", "Show.S01E02.mkv", "Show.S01E03.mkv"], Episodes(1, 3));

        Assert.Null(result[1].Episode);
        Assert.Contains("Folge 2 steht nicht in der Liste", result[1].Reason);
        Assert.Equal(3, result[2].Episode!.EpisodeNumber);
    }

    [Fact]
    public void OtherSeason_StaysOpenAndNamesBothSeasons()
    {
        var result = Assert.Single(Match(["Show.S02E01.mkv"], Episodes(1)));

        Assert.Null(result.Episode);
        Assert.Contains("Staffel 2", result.Reason);
        Assert.Contains("Staffel 1", result.Reason);
    }

    [Fact]
    public void DoubleEpisodeFile_CombinesSeparatelyListedEpisodesWithoutShifting()
    {
        var episodes = Episodes(1, 2, 3);
        var result = Match(["Show.S01E01E02.mkv", "Show.S01E03.mkv"], episodes);

        Assert.Equal(1, result[0].Episode!.EpisodeNumber);
        Assert.Equal(2, result[0].Episode!.SecondEpisodeNumber);
        Assert.Equal("Titel 1 & Titel 2", result[0].Episode!.Title);
        Assert.Equal(3, result[1].Episode!.EpisodeNumber);
        Assert.Empty(EpisodeMatcher.FindMissing(episodes, result));
    }

    [Fact]
    public void MergedListEntry_TakesFileWithFirstNumberButNotSecond()
    {
        List<Episode> episodes = [new() { EpisodeNumber = 1, SecondEpisodeNumber = 2, Title = "Doppelt" }];
        var result = Match(["Show.S01E01.mkv", "Show.S01E02.mkv"], episodes);

        Assert.Same(episodes[0], result[0].Episode);
        Assert.Null(result[1].Episode);
        Assert.Contains("Doppelfolge", result[1].Reason);
    }

    [Fact]
    public void DoubleEpisodeFile_WithPartlyMissingEpisode_StaysOpen()
    {
        var result = Assert.Single(Match(["Show.S01E01E02.mkv"], Episodes(1)));

        Assert.Null(result.Episode);
        Assert.Contains("Folge 2", result.Reason);
    }

    [Theory]
    [InlineData("Pilot.mkv")]
    [InlineData("Film.2019.1920x1080.mkv")]
    public void FileWithoutNumber_StaysOpen(string name)
    {
        var result = Assert.Single(Match([name], Episodes(1)));

        Assert.Null(result.Episode);
        Assert.Contains("Keine Folgennummer", result.Reason);
    }

    [Fact]
    public void EpisodeListedTwice_StaysOpen()
    {
        var result = Assert.Single(Match(["Show.S01E01.mkv"], Episodes(1, 1)));

        Assert.Null(result.Episode);
        Assert.Contains("mehrfach", result.Reason);
    }

    [Fact]
    public void AssignInOrder_MarksPairsAsManualAndLeavesSurplusFilesOpen()
    {
        var result = EpisodeMatcher.AssignInOrder([FileNamed("a.mkv"), FileNamed("b.mkv")], Episodes(1));

        Assert.True(result[0].IsManual);
        Assert.Equal(1, result[0].Episode!.EpisodeNumber);
        Assert.Null(result[1].Episode);
    }
}
