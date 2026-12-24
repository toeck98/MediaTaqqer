using MediaTaqqer.Core.Media;
using MediaTaqqer.Core.Naming;
using Xunit;

namespace MediaTaqqer.Core.Tests;

public class SceneParserTests
{
    [Theory]
    // Serientitel, die selbst Zahlen sind oder enthalten, dürfen nicht abgeschnitten werden
    [InlineData("1923.S01E02.1080p.WEB-DL.x264-GRP.mkv", "1923", 1, 2)]
    [InlineData("24.S03E05.720p.HDTV.x264-GRP.mkv", "24", 3, 5)]
    [InlineData("Warehouse.13.S02E04.German.DL.1080p.mkv", "Warehouse 13", 2, 4)]
    [InlineData("Warehouse_13_S02E04_720p.mkv", "Warehouse 13", 2, 4)]
    [InlineData("Warehouse 13 - 2x04 - Titel.mkv", "Warehouse 13", 2, 4)]
    [InlineData("Show.1x05.mkv", "Show", 1, 5)]
    [InlineData("Show.s01e07.mkv", "Show", 1, 7)]
    public void ParseSceneFileName_NumbersInSeriesTitle_AreKept(string fileName, string expectedTitle, int season, int episode)
    {
        var parsed = RenameService.ParseSceneFileName(fileName);

        Assert.Equal(expectedTitle, parsed.CleanTitle);
        Assert.Equal(season, parsed.Season);
        Assert.Equal(episode, parsed.Episode);
        Assert.Null(parsed.SecondEpisode);
    }

    [Theory]
    [InlineData("24.2001.1080p.BluRay.x264-GRP.mkv", "24 2001")]
    [InlineData("1923.2022.2160p.WEB-DL.mkv", "1923 2022")]
    [InlineData("Warehouse.13.2009.720p.BluRay-GRP.mkv", "Warehouse 13 2009")]
    // Tags mit Unterstrich als Trenner (für \b wäre '_' ein Wortzeichen)
    [InlineData("Warehouse_13_1080p_x264.mkv", "Warehouse 13")]
    // Bindestrich im Titel ist kein Release-Gruppen-Trenner, solange es keine Scene-Tags gibt
    [InlineData("Spider-Man.mkv", "Spider-Man")]
    [InlineData("Warehouse-13.mkv", "Warehouse-13")]
    [InlineData("Spider-Man.2002.1080p.BluRay.x264-GRP.mkv", "Spider-Man 2002")]
    public void ParseSceneFileName_WithoutEpisodeMarker_CleansTagsButKeepsTitleNumbers(string fileName, string expectedTitle)
    {
        var parsed = RenameService.ParseSceneFileName(fileName);

        Assert.Equal(expectedTitle, parsed.CleanTitle);
        Assert.Null(parsed.Season);
        Assert.Null(parsed.Episode);
    }

    [Theory]
    [InlineData("Box2640.mkv", "Box2640")]       // 'x264' liegt mitten in einem Wort
    [InlineData("Webster.mkv", "Webster")]       // 'web' ist Teil eines Wortes
    [InlineData("Avcado Days.mkv", "Avcado Days")]
    public void ParseSceneFileName_TagsInsideWords_AreNotRemoved(string fileName, string expectedTitle)
    {
        Assert.Equal(expectedTitle, RenameService.ParseSceneFileName(fileName).CleanTitle);
    }

    [Theory]
    [InlineData("Movie.1920x1080.mkv")]
    [InlineData("Movie.1280x720.x264.mkv")]
    [InlineData("Movie.720x480.mkv")]
    public void ParseSceneFileName_ResolutionIsNotMistakenForSeasonAndEpisode(string fileName)
    {
        var parsed = RenameService.ParseSceneFileName(fileName);

        Assert.Null(parsed.Season);
        Assert.Null(parsed.Episode);
    }

    [Theory]
    [InlineData("Show.S01E01E02.mkv", 1, 1, 2)]
    [InlineData("Show.S01E01-E02.mkv", 1, 1, 2)]
    [InlineData("Show.S01E01-02.1080p.mkv", 1, 1, 2)]
    [InlineData("Show.S02E10E11.German.mkv", 2, 10, 11)]
    [InlineData("Show.1x01-02.mkv", 1, 1, 2)]
    [InlineData("Show S03E04-E05 Titel.mkv", 3, 4, 5)]
    public void ParseSceneFileName_DoubleEpisodes_AreRecognized(string fileName, int season, int episode, int second)
    {
        var parsed = RenameService.ParseSceneFileName(fileName);

        Assert.Equal("Show", parsed.CleanTitle);
        Assert.Equal(season, parsed.Season);
        Assert.Equal(episode, parsed.Episode);
        Assert.Equal(second, parsed.SecondEpisode);
    }

    [Theory]
    [InlineData("Show.S01E01-720p.mkv")]
    [InlineData("Show.S01E01-1080p.mkv")]
    [InlineData("Show.S01E01-480i.mkv")]
    [InlineData("Show.1x01-1080p.mkv")]
    [InlineData("Show.S01E05-E02.mkv")]          // zweite Nummer nicht größer -> keine Doppelfolge
    [InlineData("Show.S01E01.x264-GRP.mkv")]
    public void ParseSceneFileName_ResolutionOrReleaseGroupAfterEpisode_IsNotSecondEpisode(string fileName)
    {
        var parsed = RenameService.ParseSceneFileName(fileName);

        Assert.NotNull(parsed.Episode);
        Assert.Null(parsed.SecondEpisode);
    }

    [Fact]
    public void ParseSceneFileName_SingleEpisodeKeepsEpisodeNumberDespiteTrailingTags()
    {
        var parsed = RenameService.ParseSceneFileName("Show.S01E01-720p.mkv");

        Assert.Equal(1, parsed.Season);
        Assert.Equal(1, parsed.Episode);
    }
}
