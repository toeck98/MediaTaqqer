using MediaTaqqer.Core.Media;
using Xunit;

namespace MediaTaqqer.Core.Tests;

public class ExternalSubtitleParserTests
{
    [Theory]
    [InlineData("Film.srt", null, false)]
    [InlineData("Film.de.srt", "de", false)]
    [InlineData("Film.ger.forced.srt", "de", true)]
    [InlineData("Film.forced.deu.ass", "de", true)]
    [InlineData("Film.de-forced.srt", "de", true)]
    [InlineData("Film.German.Forced.srt", "de", true)]
    [InlineData("Film.pt-BR.srt", "pt", false)]
    [InlineData("Film.en.hi.srt", "en", false)] // hearing impaired
    [InlineData("Film.hi.en.srt", "en", false)]
    [InlineData("Film.hi.srt", "hi", false)] // Hindi
    [InlineData("Film.default.fre.vtt", "fr", false)]
    public void Parse_ReadsLanguageAndForced(string fileName, string? language, bool forced)
    {
        var subtitle = ExternalSubtitleParser.Parse("Film", fileName);

        Assert.Equal(language, subtitle.Language);
        Assert.Equal(forced, subtitle.IsForced);
    }

    [Fact]
    public void Parse_IgnoresLanguageCodesInTheVideoName()
    {
        // „No“ und „It“ sind auch Sprachcodes, gehören hier aber zum Titel
        Assert.Null(ExternalSubtitleParser.Parse("Dr. No It", "Dr. No It.srt").Language);
    }
}
