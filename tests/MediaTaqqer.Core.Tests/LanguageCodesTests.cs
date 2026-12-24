using MediaTaqqer.Core.Media;
using Xunit;

namespace MediaTaqqer.Core.Tests;

public class LanguageCodesTests
{
    [Theory]
    [InlineData("ger", "de")]
    [InlineData("deu", "GER")]
    [InlineData("fre", "fra")]
    [InlineData("chi", "zh")]
    [InlineData("cze", "ces")]
    [InlineData("jpn", "ja")]
    [InlineData("pt-BR", "por")]
    [InlineData("de-AT", "ger")]
    [InlineData("gsw", "gsw")] // ohne zweistelligen Code
    [InlineData("", "und")]
    [InlineData(null, "und")]
    public void AreSame_RecognizesAllSpellings(string? first, string? second) =>
        Assert.True(LanguageCodes.AreSame(first, second));

    [Theory]
    [InlineData("ger", "gre")] // Deutsch / Griechisch
    [InlineData("slo", "slv")] // Slowakisch / Slowenisch
    [InlineData("swe", "swa")] // Schwedisch / Swahili
    [InlineData("ger", "und")]
    public void AreSame_KeepsSimilarCodesApart(string first, string second) =>
        Assert.False(LanguageCodes.AreSame(first, second));
}
