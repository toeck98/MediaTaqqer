using MediaTaqqer.Core.Matching;

namespace MediaTaqqer.Core.Tests;

public class TitleComparerTests
{
    [Theory]
    [InlineData("Löwenzahn", "Loewenzahn")]
    [InlineData("Löwenzahn", "Lowenzahn")]
    [InlineData("Law & Order", "Law and Order")]
    [InlineData("Bibi & Tina", "Bibi und Tina")]
    [InlineData("Spider-Man: No Way Home", "Spider Man No Way Home")]
    [InlineData("Marvel's Agents of S.H.I.E.L.D.", "Marvels Agents of SHIELD")]
    [InlineData("The Expanse", "Expanse")]
    [InlineData("Die fabelhafte Welt der Amélie", "Die fabelhafte Welt der Amelie")]
    [InlineData("Fußball", "Fussball")]
    [InlineData("進撃の巨人", "進撃の巨人")]
    public void SameTitles_AreEqual(string first, string second)
    {
        Assert.True(TitleComparer.AreEqual(first, second));
        Assert.Equal(1, TitleComparer.GetSimilarity(first, second));
    }

    [Theory]
    [InlineData("Dark", "Dark Matter")]
    [InlineData("Alien", "Aliens")]
    [InlineData("Blade Runner", "Blade Runner 2049")]
    [InlineData("", "")]
    [InlineData("!!!", "???")]
    public void DifferentTitles_AreNotEqual(string first, string second)
    {
        Assert.False(TitleComparer.AreEqual(first, second));
        Assert.True(TitleComparer.GetSimilarity(first, second) < 1);
    }

    [Fact]
    public void Similarity_SeparatesTyposFromOtherTitles()
    {
        Assert.True(TitleComparer.GetSimilarity("Breaking Bad", "Braeking Bad") >= TitleComparer.SimilarityThreshold);
        Assert.True(TitleComparer.GetSimilarity("Breaking Bad", "Better Call Saul") < TitleComparer.SimilarityThreshold);
    }
}
