using System.Globalization;
using MediaTaqqer.Core.Parsing;

namespace MediaTaqqer.Core.Tests.Parsing;

public class ReleaseNameParserTests
{
    private static readonly string CaseFile = Path.Combine(AppContext.BaseDirectory, "Parsing", "release-names.txt");

    private static IEnumerable<string> CaseLines => File.ReadLines(CaseFile).Where(line => !line.StartsWith('#') && line.Contains(" => "));

    public static TheoryData<string> Cases => new(CaseLines);

    [Fact]
    public void Collection_CoversAtLeast200Patterns() => Assert.True(CaseLines.Distinct().Count() >= 200, $"nur {CaseLines.Count()} Muster");

    [Theory]
    [MemberData(nameof(Cases))]
    public void Parse_KnownPattern(string line)
    {
        var (name, expected) = Split(line);
        var actual = ReleaseNameParser.Parse(name);

        Assert.Equal(expected.GetValueOrDefault("t", ""), actual.Title);
        Assert.Equal(expected.GetValueOrDefault("y", ""), $"{actual.Year}");
        Assert.Equal(expected.GetValueOrDefault("s", ""), $"{actual.Season}");
        Assert.Equal(expected.GetValueOrDefault("e", ""), string.Join(',', actual.Episodes));
        Assert.Equal(expected.GetValueOrDefault("a", ""), string.Join(',', actual.AbsoluteEpisodes));
        Assert.Equal(expected.GetValueOrDefault("d", ""), actual.AirDate?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? "");
        Assert.Equal(expected.ContainsKey("pack"), actual.IsSeasonPack);
        Assert.Equal(expected.ContainsKey("sample"), actual.IsSample);
        Assert.Equal(expected.ContainsKey("extra"), actual.IsExtra);
        Assert.Equal(expected.GetValueOrDefault("p", ""), $"{actual.EpisodePart}");
        Assert.Equal(expected.GetValueOrDefault("cd", ""), $"{actual.DiscNumber}");

        foreach (var (key, value) in expected)
        {
            switch (key)
            {
                case "et": Assert.Equal(value, actual.EpisodeTitle); break;
                case "res": Assert.Equal(value, $"{actual.Resolution}"); break;
                case "src": Assert.Equal(value, $"{actual.Source}"); break;
                case "hdr": Assert.Equal(Enum.Parse<HdrFormats>(value), actual.Hdr); break;
                case "lang": Assert.Equal(value, string.Join(',', actual.Languages)); break;
                case "sub": Assert.Equal(value, string.Join(',', actual.SubtitleLanguages)); break;
                case "dl": Assert.True(actual.IncludesOriginalLanguage); break;
                case "ed": Assert.Equal(value, actual.Edition); break;
                case "rev": Assert.True(actual.IsRevised); break;
                case "g": Assert.Equal(value, actual.Group); break;
                case "tmdb": Assert.Equal(value, $"{actual.TmdbId}"); break;
                case "tvdb": Assert.Equal(value, $"{actual.TvdbId}"); break;
                case "imdb": Assert.Equal(value, actual.ImdbId); break;
                case "v": Assert.Contains(value, actual.TitleVariants); break;
            }
        }
    }

    [Theory]
    [InlineData("")]
    [InlineData(".mkv")]
    [InlineData("...")]
    [InlineData("[]")]
    [InlineData("[Gruppe]")]
    [InlineData("1080p.mkv")]
    [InlineData("S99999E99999.mkv")]
    [InlineData("99.99.9999.mkv")]
    public void Parse_OddNames_DoNotThrow(string name) => Assert.NotNull(ReleaseNameParser.Parse(name));

    private static (string Name, Dictionary<string, string> Expected) Split(string line)
    {
        var parts = line.Split(" => ");
        var expected = new Dictionary<string, string>();
        // Ein Titel darf selbst ein Semikolon enthalten, getrennt wird deshalb nur an „; “
        foreach (var entry in parts[1].Split("; "))
        {
            var pair = entry.Split('=', 2);
            expected[pair[0].Trim()] = pair.Length > 1 ? pair[1] : "";
        }

        return (parts[0], expected);
    }
}
