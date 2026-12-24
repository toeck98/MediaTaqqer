using MediaTaqqer.Core.Matching;
using MediaTaqqer.Core.Media;
using MediaTaqqer.Core.Naming;
using Xunit;

namespace MediaTaqqer.Core.Tests;

public class EpisodeListTextTests
{
    [Fact]
    public void ParseTextList_SingleEpisodes_ParsedCorrectly()
    {
        var input = """
            01. Pilot
            02. Die Katze im Sack
            03. Und das Ende vom Lied
            """;

        var result = EpisodeListText.Parse(input);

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

        var result = EpisodeListText.Parse(input);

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

        var result = EpisodeListText.Parse(input);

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

        var merged = EpisodeListText.Merge(list, 0, 1);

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
        var clean = FileNameSanitizer.SanitizeTitle(dirty);

        Assert.DoesNotContain(":", clean);
        Assert.DoesNotContain("/", clean);
        Assert.DoesNotContain("?", clean);
        Assert.DoesNotContain("*", clean);
        Assert.DoesNotContain("<", clean);
        Assert.DoesNotContain(">", clean);
        Assert.Equal("Titel Mit Ungültigen Zeichen Mehr Test", clean);
    }
}
