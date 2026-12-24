using System.Text;
using MediaTaqqer.Core.Import;
using MediaTaqqer.Core.Media;
using MediaTaqqer.Core.Naming;
using MediaTaqqer.Core.Parsing;

namespace MediaTaqqer.Core.Tests;

public class LibraryNamingTests
{
    private static readonly LibraryNaming Naming = new(new LibraryNamingSettings());

    private static TitleInfo Movie(string title, int? year = 2020) => new() { Kind = MediaKind.Movie, TmdbId = 7, Title = title, Year = year };
    private static TitleInfo Show(string title, int? year = 2017) => new() { Kind = MediaKind.Show, TmdbId = 7, Title = title, Year = year };
    private static EpisodeInfo Episode(int number, string title, int season = 1) => new(season, number, title);

    [Theory]
    [InlineData("Dune", 2021, "Dune (2021) [tmdbid-7]")]
    [InlineData("Spider-Man: No Way Home", 2021, "Spider-Man - No Way Home (2021) [tmdbid-7]")]
    [InlineData("Face/Off", 1997, "Face-Off (1997) [tmdbid-7]")]
    [InlineData("Wer hat Angst vorm \"schwarzen Mann\"?", null, "Wer hat Angst vorm schwarzen Mann [tmdbid-7]")]
    [InlineData("#Zeitgeist & 100% <Liebe>", 2014, "#Zeitgeist & 100% (Liebe) (2014) [tmdbid-7]")]
    [InlineData("12:08 Jenseits", 2006, "12-08 Jenseits (2006) [tmdbid-7]")]
    public void MovieFolder(string title, int? year, string expected) => Assert.Equal(expected, Naming.GetMovieFolder(Movie(title, year)));

    [Fact]
    public void MovieFile_StartsWithTheFolderName()
    {
        Assert.Equal("Dune (2021)", LibraryNaming.GetMovieFile("Dune (2021)"));
        Assert.Equal("Dune (2021) - 1080p", LibraryNaming.GetMovieFile("Dune (2021)", "1080p"));
    }

    [Fact]
    public void ShowAndSeasonFolders()
    {
        Assert.Equal("Dark (2017) [tmdbid-7]", Naming.GetShowFolder(Show("Dark")));
        Assert.Equal("Season 00", Naming.GetSeasonFolder(Show("Dark"), 0));
        Assert.Equal("Season 12", Naming.GetSeasonFolder(Show("Dark"), 12));
    }

    [Fact]
    public void EpisodeFiles()
    {
        var show = Show("Dark");

        Assert.Equal("Dark S01E05 Wahrheiten", Naming.GetEpisodeFile(show, [Episode(5, "Wahrheiten")]));
        Assert.Equal("Dark S01E123 Titel", Naming.GetEpisodeFile(show, [Episode(123, "Titel")]));
        Assert.Equal("Dark S01E05", Naming.GetEpisodeFile(show, [Episode(5, "")]));
        Assert.Equal("Dark S01E01-E02 Pilot", Naming.GetEpisodeFile(show, [Episode(1, "Pilot (1)"), Episode(2, "Pilot (2)")]));
        Assert.Equal("Dark S01E01-E02 Lügen & Geheimnisse", Naming.GetEpisodeFile(show, [Episode(1, "Lügen"), Episode(2, "Geheimnisse")]));
        Assert.Equal("Dark S01E01-E03 A & B & C", Naming.GetEpisodeFile(show, [Episode(1, "A"), Episode(2, "B"), Episode(3, "C")]));
        Assert.Equal("Dark S01E01-E03-E07 A & B & C", Naming.GetEpisodeFile(show, [Episode(1, "A"), Episode(3, "B"), Episode(7, "C")]));
    }

    [Fact]
    public void TitlesWithBraces_AreNotReadAsPlaceholders() =>
        Assert.Equal("Dark S01E01 {Serie}", Naming.GetEpisodeFile(Show("Dark"), [Episode(1, "{Serie}")]));

    [Fact]
    public void FolderNamesNeverEndWithADotOrDeviceName()
    {
        var naming = new LibraryNaming(new LibraryNamingSettings { ShowFolder = "{Serie}" });

        Assert.Equal("S.W.A.T", naming.GetShowFolder(Show("S.W.A.T.")));
        Assert.Equal("Con_", naming.GetShowFolder(Show("Con")));
    }

    [Fact]
    public void OverlongTitles_AreShortenedButKeepNumberAndId()
    {
        var name = Naming.GetEpisodeFile(Show("Dark"), [Episode(5, string.Concat(Enumerable.Repeat("Übergröße 😀 ", 40)))]);
        Assert.StartsWith("Dark S01E05 Übergröße", name);
        Assert.EndsWith("…", name);
        Assert.InRange(Encoding.UTF8.GetByteCount(name), 150, NameTemplate.MaxBytes);
        Assert.DoesNotContain('\uFFFD', Encoding.UTF8.GetString(Encoding.UTF8.GetBytes(name)));

        Assert.EndsWith("(2020) [tmdbid-7]", Naming.GetMovieFolder(Movie(new string('x', 400))));
    }

    [Fact]
    public void MissingIds_LeaveNoEmptyBrackets()
    {
        var naming = new LibraryNaming(new LibraryNamingSettings { Movie = "{Titel} ({Jahr}) [imdbid-{ImdbId}]" });
        Assert.Equal("Dune", naming.GetMovieFolder(Movie("Dune", null)));
    }

    [Fact]
    public void UmlautsAreReplacedOnRequest() =>
        Assert.Equal("Loewenzahn (1981) [tmdbid-7]", new LibraryNaming(new LibraryNamingSettings(), replaceUmlauts: true).GetShowFolder(Show("Löwenzahn", 1981)));

    [Theory]
    [InlineData("Film.2020.Extended.1080p.mkv", 3840, 1600, HdrFormats.None, "Extended 2160p")]
    [InlineData("Film.2020.1080p.mkv", null, null, HdrFormats.None, "1080p")]
    [InlineData("Film.mkv", null, null, HdrFormats.None, "Version 2")]
    public void VersionLabel_PrefersTheRealResolution(string file, int? width, int? height, HdrFormats hdr, string expected) =>
        Assert.Equal(expected, LibraryNaming.GetVersionLabel(ReleaseNameParser.Parse(file), new MediaDetails { Width = width, Height = height, Hdr = hdr }));

    [Theory]
    [InlineData("", "leer")]
    [InlineData("{Serie}/{Titel}", "genau einen Namen")]
    [InlineData("{Serie} S{Staffel:00}E{Nummer}", "Unbekannter Platzhalter {Nummer}")]
    [InlineData("{Serie} S{Staffel:00}E{Folge:00", "unvollständig")]
    [InlineData("{Serie} S{Staffel:00}", "{Folge} fehlt")]
    [InlineData("{serie} S{staffel}E{folge:000}", null)]
    public void EpisodeTemplates_AreChecked(string template, string? expected)
    {
        var problem = LibraryNaming.GetEpisodeProblem(template);
        if (expected == null) Assert.Null(problem);
        else Assert.Contains(expected, problem);
    }

    [Fact]
    public void DefaultTemplates_AreValid() => Assert.Null(LibraryNaming.GetProblem(new LibraryNamingSettings()));
}
