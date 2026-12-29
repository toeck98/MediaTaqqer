using System.Globalization;
using MediaTaqqer.Core.Import;
using MediaTaqqer.Services;

namespace MediaTaqqer.Tests;

public sealed class CategoryStylesTests
{
    [Fact]
    public void Keys_AreUnique()
    {
        Assert.Equal(CategoryStyles.Icons.Count, CategoryStyles.Icons.Select(i => i.Key).Distinct().Count());
        Assert.Equal(CategoryStyles.Icons.Count, CategoryStyles.Icons.Select(i => i.Value).Distinct().Count());
        Assert.Equal(CategoryStyles.Colors.Count, CategoryStyles.Colors.Select(c => c.Key).Distinct().Count());
    }

    [Theory]
    [InlineData(null, MediaKind.Show, "tv")]
    [InlineData("", MediaKind.Movie, "movie")]
    [InlineData("gibt-es-nicht", MediaKind.Movie, "movie")]
    [InlineData("anime", MediaKind.Movie, "anime")]
    public void UnknownIcon_FallsBackToTheKind(string? key, MediaKind kind, string expected)
    {
        Assert.Equal(expected, CategoryStyles.GetIconKey(key, kind));
        Assert.Equal(CategoryStyles.Icons.Single(i => i.Key == expected).Value, CategoryStyles.GetIcon(key, kind));
    }

    [Fact]
    public void UnknownColor_IsNone()
    {
        Assert.Null(CategoryStyles.GetColor(null));
        Assert.Null(CategoryStyles.GetColor("gibt-es-nicht"));
        Assert.StartsWith("#", CategoryStyles.GetColor("teal"));
    }

    /// <summary>Symbole brauchen nach WCAG mindestens 3:1. Die Gründe stammen aus dem Farbschema in MainLayout.</summary>
    [Theory]
    [InlineData("#ffffff")]
    [InlineData("#f5f5f5")]
    [InlineData("#1e2330")]
    [InlineData("#161a24")]
    public void Colors_AreReadableOnLightAndDark(string background)
    {
        foreach (var color in CategoryStyles.Colors)
        {
            var (first, second) = (GetLuminance(color.Value), GetLuminance(background));
            var contrast = (Math.Max(first, second) + 0.05) / (Math.Min(first, second) + 0.05);
            Assert.True(contrast >= 3, $"{color.Label} auf {background}: {contrast:0.00}");
        }
    }

    private static double GetLuminance(string color)
    {
        double Channel(int start)
        {
            var value = int.Parse(color.AsSpan(start, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture) / 255.0;
            return value <= 0.04045 ? value / 12.92 : Math.Pow((value + 0.055) / 1.055, 2.4);
        }

        return 0.2126 * Channel(1) + 0.7152 * Channel(3) + 0.0722 * Channel(5);
    }
}
