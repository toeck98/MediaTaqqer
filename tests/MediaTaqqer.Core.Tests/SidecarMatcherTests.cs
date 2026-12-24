using MediaTaqqer.Core.FileSystem;
using Xunit;

namespace MediaTaqqer.Core.Tests;

public class SidecarMatcherTests
{
    [Theory]
    [InlineData("Episode 1", "Episode 1.srt", true)]
    [InlineData("Episode 1", "Episode 1.ger.forced.srt", true)]
    [InlineData("Episode 1", "Episode 1-thumb.jpg", true)]
    [InlineData("Episode 1", "Episode 1_ger.srt", true)]
    [InlineData("Episode 1", "episode 1.SRT", true)]
    [InlineData("Episode 1", "Episode 1", true)]
    // Regression: Präfix-Treffer ohne Trennzeichen dürfen nicht zugeordnet werden
    [InlineData("Episode 1", "Episode 10.srt", false)]
    [InlineData("Episode 1", "Episode 10.ger.forced.srt", false)]
    [InlineData("Episode 1", "Episode 1b.srt", false)]
    [InlineData("Episode 1", "Episode 2.srt", false)]
    [InlineData("", "Episode 1.srt", false)]
    public void BelongsTo_RequiresSeparatorOrEndAfterBaseName(string videoBaseName, string candidate, bool expected)
    {
        Assert.Equal(expected, SidecarMatcher.BelongsTo(videoBaseName, candidate));
    }

    [Theory]
    [InlineData("Episode 1", "Episode 1.ger.forced.srt", ".ger.forced.srt")]
    [InlineData("Episode 1", "Episode 1.nfo", ".nfo")]
    [InlineData("Episode 1", "Episode 1-thumb.jpg", "-thumb.jpg")]
    // Nicht zugehörig: nur die Endung, nie ein abgeschnittener Rest wie '0.srt'
    [InlineData("Episode 1", "Episode 10.srt", ".srt")]
    public void GetSuffix_ReturnsRestOrOnlyExtension(string videoBaseName, string candidate, string expected)
    {
        Assert.Equal(expected, SidecarMatcher.GetSuffix(videoBaseName, candidate));
    }

    [Theory]
    [InlineData("a.srt", true)]
    [InlineData("a.ass", true)]
    [InlineData("a.ssa", true)]
    [InlineData("a.sup", true)]
    [InlineData("a.vtt", true)]
    [InlineData("a.SRT", true)]
    [InlineData("a.nfo", true)]
    [InlineData("a.txt", false)]
    [InlineData("a.jpg", false)]
    [InlineData("a.mkv", false)]
    public void IsProtectedFile_CoversSubtitlesAndNfo(string fileName, bool expected)
    {
        Assert.Equal(expected, SidecarMatcher.IsProtectedFile(fileName));
    }
}
