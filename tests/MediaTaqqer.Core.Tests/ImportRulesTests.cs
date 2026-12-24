using MediaTaqqer.Core.Import;
using MediaTaqqer.Core.Media;
using MediaTaqqer.Core.Parsing;

namespace MediaTaqqer.Core.Tests;

public class ImportRulesTests
{
    private static readonly DateTime LongAgo = new(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    private static ImportCandidate Episode(string name = "Dark S01E01.mkv", int minutes = 50, params int[] numbers) => new()
    {
        File = new MediaFile { FileName = name, FullPath = "/eingang/" + name, DirectoryPath = "/eingang", LastWriteTime = LongAgo },
        Name = ReleaseNameParser.Parse(name),
        Details = new MediaDetails { Duration = TimeSpan.FromMinutes(minutes), AudioTrackCount = 1 },
        Title = new TitleInfo { Kind = MediaKind.Show, TmdbId = 1, Title = "Dark" },
        Episodes = (numbers.Length == 0 ? [1] : numbers).Select(n => new EpisodeInfo(1, n, $"Titel {n}", Runtime: TimeSpan.FromMinutes(50))).ToList()
    };

    private static ImportCandidate Movie(int minutes, string name = "Film (2020).mkv") => Episode(name, minutes) with
    {
        Title = new TitleInfo { Kind = MediaKind.Movie, TmdbId = 1, Title = "Film", Runtime = TimeSpan.FromMinutes(120) },
        Episodes = []
    };

    private static (ImportLevel Level, string Text) Check(ImportCandidate candidate)
    {
        var issues = ImportRules.Default().CheckAll(candidate);
        return (issues.Count == 0 ? ImportLevel.Sure : issues.Max(i => i.Level), string.Join(" | ", issues.Select(i => i.Message)));
    }

    [Fact]
    public void OrdinaryFiles_RaiseNoIssue()
    {
        Assert.Equal((ImportLevel.Sure, ""), Check(Episode()));
        Assert.Equal((ImportLevel.Sure, ""), Check(Episode(minutes: 98, numbers: [1, 2])));
        Assert.Equal((ImportLevel.Sure, ""), Check(Movie(125)));
    }

    [Theory]
    [InlineData(2, "Beispielvideo")]
    [InlineData(99, "Doppelfolge")]
    public void EpisodeRuntime_IsCompared(int minutes, string expected)
    {
        var (level, text) = Check(Episode(minutes: minutes));

        Assert.Equal(ImportLevel.Check, level);
        Assert.Contains(expected, text);
    }

    [Fact]
    public void DoubleEpisodeThatIsTooShort_NeedsConfirmation() => Assert.Contains("zu kurz", Check(Episode(minutes: 50, numbers: [1, 2])).Text);

    [Fact]
    public void MovieRuntime_IsCompared()
    {
        Assert.Contains("Beispielvideo", Check(Movie(3)).Text);
        Assert.Contains("passt nicht", Check(Movie(80)).Text);

        // Eine längere Fassung darf abweichen
        Assert.Equal(ImportLevel.Sure, Check(Movie(170, "Film (2020) Extended.mkv")).Level);
    }

    [Theory]
    [InlineData("Dark S01E01a.mkv", "Teil a")]
    [InlineData("Film (2020) CD1.mkv", "Teil 1")]
    public void SplitFiles_NeedConfirmation(string name, string expected) => Assert.Contains(expected, Check(Episode(name)).Text);

    [Fact]
    public void EpisodeWithoutTitle_NeedsConfirmation() =>
        Assert.Contains("keinen Titel", Check(Episode() with { Episodes = [new EpisodeInfo(1, 1, "Folge 1", HasTitle: false)] }).Text);

    [Theory]
    [InlineData("Dark S01.mkv", "ganze Staffel")]
    [InlineData("Dark 2024-03-15.mkv", "Sendedatum 15.03.2024")]
    [InlineData("Dark.mkv", "Keine Folgennummer")]
    public void FilesWithoutEpisode_StayOpen(string name, string expected)
    {
        var (level, text) = Check(Episode(name) with { Episodes = [] });

        Assert.Equal(ImportLevel.Open, level);
        Assert.Contains(expected, text);
    }

    [Fact]
    public void UnreadableOrSilentFiles_AreReported()
    {
        Assert.Equal(ImportLevel.Check, Check(Episode() with { Details = null }).Level);
        Assert.Equal(ImportLevel.Blocked, Check(Episode() with { Details = new MediaDetails { AudioTrackCount = 0 } }).Level);
    }

    [Fact]
    public void FreshOrPartialFiles_AreBlocked()
    {
        using var temp = new TempDirectory();
        var path = temp.CreateFile("Dark S01E01.mkv");
        var file = new MediaFile { FileName = "Dark S01E01.mkv", FullPath = path, DirectoryPath = temp.Path, LastWriteTime = DateTime.Now };
        Assert.Contains("gerade erst", Check(Episode() with { File = file }).Text);

        file.LastWriteTime = LongAgo;
        Assert.Equal(ImportLevel.Sure, Check(Episode() with { File = file }).Level);

        temp.CreateFile("Dark S01E01.mkv.part");
        Assert.Equal(ImportLevel.Blocked, Check(Episode() with { File = file }).Level);
    }

    [Fact]
    public void Contradictions_NoLongerMatterAfterAManualChoice()
    {
        var candidate = Episode() with { NameConflicts = ["Der Dateiname nennt Staffel 1, der Ordner Staffel 2."] };

        Assert.Equal(ImportLevel.Check, Check(candidate).Level);
        Assert.Equal(ImportLevel.Sure, Check(candidate with { IsManual = true }).Level);
    }

    private sealed class BrokenRule : IImportRule
    {
        public IEnumerable<ImportIssue> Check(ImportCandidate candidate) => throw new InvalidOperationException("kaputt");
    }

    [Fact]
    public void BrokenRule_NeverMakesAFileSure() =>
        Assert.Equal(ImportLevel.Check, Assert.Single(new IImportRule[] { new BrokenRule() }.CheckAll(Episode())).Level);
}
