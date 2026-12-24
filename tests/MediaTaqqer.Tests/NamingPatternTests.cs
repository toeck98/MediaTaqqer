using MediaTaqqer.Models;
using MediaTaqqer.Services;
using Xunit;

namespace MediaTaqqer.Tests;

/// <summary>Konfigurierbares Jellyfin-Namensmuster (<see cref="SeriesProfile.NamingPattern"/>).</summary>
public class NamingPatternTests
{
    private static readonly RenameService Service = new();

    private static RenameJob Preview(string? pattern, Episode episode, Action<SeriesProfile>? configure = null)
    {
        var file = new MediaFile
        {
            FullPath = @"C:\Media\ep.mkv",
            FileName = "ep.mkv",
            DirectoryPath = @"C:\Media",
            Extension = ".mkv"
        };

        var profile = new SeriesProfile
        {
            SeriesName = "Breaking Bad",
            SeasonNumber = 1,
            Type = MediaType.Series,
            CreateSeasonFolders = false,
            NamingPattern = pattern
        };
        configure?.Invoke(profile);

        return Assert.Single(Service.GeneratePreview(EpisodeMatcher.AssignInOrder([file], [episode]), profile));
    }

    private static Episode Pilot() => new() { EpisodeNumber = 1, Title = "Pilot" };

    // ---------- Standard bleibt die Jellyfin-Konvention ----------

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(SeriesProfile.DefaultNamingPattern)]
    [InlineData("{Series} S{Season}E{Episode} {Title}")]                 // bisheriger Standard in den Einstellungen
    [InlineData("{SeriesName} S{Season:D2}E{Episode:D2} {Title}")]      // explizite D2-Schreibweise
    public void GeneratePreview_DefaultOrEquivalentPattern_KeepsJellyfinConvention(string? pattern)
    {
        var job = Preview(pattern, Pilot());

        Assert.Equal("Breaking Bad S01E01 Pilot.mkv", job.NewFileName);
        Assert.Equal(RenameStatus.Ok, job.Status);
    }

    [Fact]
    public void GeneratePreview_DefaultPattern_DoubleEpisodeStaysJellyfinStandard()
    {
        var job = Preview(null, new Episode { EpisodeNumber = 1, SecondEpisodeNumber = 2, Title = "Doppel" });

        Assert.Equal("Breaking Bad S01E01-E02 Doppel.mkv", job.NewFileName);
    }

    [Fact]
    public void GeneratePreview_DefaultPattern_WithoutTitleHasNoTrailingSpace()
    {
        var job = Preview(null, new Episode { EpisodeNumber = 4, Title = "" });

        Assert.Equal("Breaking Bad S01E04.mkv", job.NewFileName);
    }

    [Fact]
    public void GeneratePreview_DefaultPattern_HonorsEpisodePadding()
    {
        var job = Preview(null, Pilot(), p => p.EpisodeNumberPadding = 3);

        Assert.Equal("Breaking Bad S01E001 Pilot.mkv", job.NewFileName);
    }

    // ---------- Eigene Muster ----------

    [Theory]
    [InlineData("{SeriesName} - S{Season:D2}E{Episode:D2} - {Title}", "Breaking Bad - S01E01 - Pilot.mkv")]
    [InlineData("{Title} ({SeriesName} {Season}x{Episode})", "Pilot (Breaking Bad 01x01).mkv")]
    [InlineData("{seriesname} s{SEASON:D2}e{episode:D3} {TITLE}", "Breaking Bad s01e001 Pilot.mkv")]
    [InlineData("{SeriesName} S{Season:D3}E{Episode:00} {Title}", "Breaking Bad S001E01 Pilot.mkv")]
    [InlineData("S{Season:D2}E{Episode:D2} {SeriesName}", "S01E01 Breaking Bad.mkv")]
    public void GeneratePreview_CustomPattern_ReplacesPlaceholders(string pattern, string expected)
    {
        var job = Preview(pattern, Pilot());

        Assert.Equal(expected, job.NewFileName);
        Assert.Equal(RenameStatus.Ok, job.Status);
    }

    [Fact]
    public void GeneratePreview_ExplicitFormat_OverridesProfilePadding()
    {
        var job = Preview("{SeriesName} S{Season}E{Episode:D2} {Title}", Pilot(), p => p.EpisodeNumberPadding = 3);

        Assert.Equal("Breaking Bad S01E01 Pilot.mkv", job.NewFileName);
    }

    [Fact]
    public void GeneratePreview_CustomPattern_DoubleEpisodeExpandsEpisodePlaceholder()
    {
        var job = Preview(
            "{SeriesName} - S{Season:D2}E{Episode:D2} - {Title}",
            new Episode { EpisodeNumber = 1, SecondEpisodeNumber = 2, Title = "Doppel" });

        Assert.Equal("Breaking Bad - S01E01-E02 - Doppel.mkv", job.NewFileName);
    }

    [Fact]
    public void GeneratePreview_SeasonNumberAboveNine_IsNotTruncated()
    {
        var job = Preview(null, new Episode { EpisodeNumber = 12, Title = "Finale" }, p => p.SeasonNumber = 12);

        Assert.Equal("Breaking Bad S12E12 Finale.mkv", job.NewFileName);
    }

    // ---------- {Year} ----------

    [Fact]
    public void GeneratePreview_YearPlaceholder_UsesProfileYear()
    {
        var job = Preview("{SeriesName} ({Year}) S{Season}E{Episode} {Title}", Pilot(), p => p.Year = 2008);

        Assert.Equal("Breaking Bad (2008) S01E01 Pilot.mkv", job.NewFileName);
    }

    [Fact]
    public void GeneratePreview_YearPlaceholderWithoutYear_LeavesNoEmptyBrackets()
    {
        var job = Preview("{SeriesName} ({Year}) S{Season}E{Episode} {Title}", Pilot());

        Assert.Equal("Breaking Bad S01E01 Pilot.mkv", job.NewFileName);
    }

    [Fact]
    public void GeneratePreview_PatternThatYieldsNothing_IsWarningAndNotExecutable()
    {
        var job = Preview("{Year}", Pilot());

        Assert.Equal(RenameStatus.Warning, job.Status);
        Assert.Contains("leeren Dateinamen", job.Message);
        Assert.Equal("ep.mkv", job.NewFileName);
    }

    // ---------- Leere Titel / Trenner ----------

    [Fact]
    public void GeneratePreview_EmptyTitle_TrimsDanglingSeparator()
    {
        var job = Preview("{SeriesName} - S{Season:D2}E{Episode:D2} - {Title}", new Episode { EpisodeNumber = 1, Title = "" });

        Assert.Equal("Breaking Bad - S01E01.mkv", job.NewFileName);
    }

    // ---------- Weitere Bearbeitung nach dem Muster ----------

    [Fact]
    public void GeneratePreview_ReplaceUmlautsAndSanitizingStillApplyAfterPattern()
    {
        var job = Preview(
            "{SeriesName} S{Season}E{Episode} {Title}",
            new Episode { EpisodeNumber = 1, Title = "Käse: Wer? Wie" },
            p => p.ReplaceUmlauts = true);

        Assert.Equal("Breaking Bad S01E01 Kaese Wer Wie.mkv", job.NewFileName);
    }

    [Fact]
    public void GeneratePreview_PathSeparatorInPattern_DoesNotCreateSubfolders()
    {
        var job = Preview("{SeriesName}/S{Season}E{Episode}", Pilot());

        Assert.Equal("Breaking Bad S01E01.mkv", job.NewFileName);
        Assert.Equal(@"C:\Media", job.TargetDirectory);
    }

    [Fact]
    public void GeneratePreview_DocumentaryUsesPatternLikeSeries()
    {
        var job = Preview("{SeriesName} - {Title}", Pilot(), p => p.Type = MediaType.Documentary);

        Assert.Equal("Breaking Bad - Pilot.mkv", job.NewFileName);
    }

    [Fact]
    public void GeneratePreview_Film_IgnoresPatternAndKeepsTitleYearConvention()
    {
        var job = Preview("XYZ {Title} {Season}", Pilot(), p =>
        {
            p.Type = MediaType.Film;
            p.SeriesName = "Inception";
            p.Year = 2010;
        });

        Assert.Equal("Inception (2010).mkv", job.NewFileName);
        Assert.Equal(RenameStatus.Ok, job.Status);
    }

    // ---------- Ungültige Muster ----------

    [Theory]
    [InlineData("{Foo}")]
    [InlineData("{}")]
    [InlineData("{Title")]
    [InlineData("Title}")]
    [InlineData("{Season:Q}")]
    [InlineData("{Title:D2}")]
    [InlineData("{SeriesName:D2}")]
    public void GeneratePreview_InvalidPattern_IsNotExecutableAndExplainsWhy(string pattern)
    {
        var job = Preview(pattern, Pilot());

        Assert.Equal(RenameStatus.Warning, job.Status);
        Assert.Contains("Ungültiges Namensmuster", job.Message);
        // Kein "irgendein" Dateiname: der Originalname bleibt stehen
        Assert.Equal("ep.mkv", job.NewFileName);
    }

    [Fact]
    public void GeneratePreview_InvalidPatternBlocksExecution_ButNotForFilms()
    {
        var film = Preview("{Foo}", Pilot(), p =>
        {
            p.Type = MediaType.Film;
            p.SeriesName = "Heat";
            p.Year = 1995;
        });

        Assert.Equal(RenameStatus.Ok, film.Status);
        Assert.Equal("Heat (1995).mkv", film.NewFileName);
    }

    // ---------- Formatter direkt ----------

    private static readonly NamingValues Values = new("Show", 2, 5, null, "Titel", 1999, 2);

    [Theory]
    [InlineData("", "Show S02E05 Titel")]
    [InlineData("{SeriesName}|{Season}|{Episode}|{Title}|{Year}", "Show|02|05|Titel|1999")]
    [InlineData("{Series}", "Show")]
    [InlineData("{Year:D6}", "001999")]
    [InlineData("{Episode:D4}", "0005")]
    [InlineData("{{{SeriesName}}}", "{Show}")]
    [InlineData("[{Title}] {{x}}", "[Titel] {x}")]
    public void Format_ReplacesPlaceholders(string pattern, string expected)
    {
        Assert.Equal(expected, NamingPatternFormatter.Format(pattern, Values));
    }

    [Fact]
    public void Format_DoubleEpisode_ExpandsEpisodePlaceholderWithEPrefixForSecondNumber()
    {
        var values = Values with { SecondEpisode = 6 };

        Assert.Equal("S02E05-E06", NamingPatternFormatter.Format("S{Season}E{Episode}", values));
        Assert.Equal("05-E06", NamingPatternFormatter.Format("{Episode:D2}", values));
    }

    [Fact]
    public void Format_NonPositivePadding_FallsBackToOneDigit()
    {
        var values = Values with { EpisodePadding = 0 };

        Assert.Equal("S02E5", NamingPatternFormatter.Format("S{Season}E{Episode}", values));
    }

    [Theory]
    [InlineData(null, true)]
    [InlineData("", true)]
    [InlineData(SeriesProfile.DefaultNamingPattern, true)]
    [InlineData("{Series} S{Season}E{Episode} {Title}", true)]
    [InlineData("{SeriesName} - S{Season:D2}E{Episode:D2} - {Title}", true)]
    [InlineData("{{literal}} {Title}", true)]
    [InlineData("{Foo}", false)]
    [InlineData("{Title", false)]
    [InlineData("{Season:Q}", false)]
    [InlineData("{Title:D2}", false)]
    public void TryValidate_ClassifiesPatterns(string? pattern, bool expectedValid)
    {
        var valid = NamingPatternFormatter.TryValidate(pattern, out var error);

        Assert.Equal(expectedValid, valid);
        Assert.Equal(expectedValid, error == null);
    }

    [Fact]
    public void TryValidate_UnknownPlaceholder_NamesThePlaceholderInTheError()
    {
        NamingPatternFormatter.TryValidate("{Staffel}", out var error);

        Assert.NotNull(error);
        Assert.Contains("Staffel", error);
        Assert.Contains("{SeriesName}", error); // Hinweis auf erlaubte Platzhalter
    }

    [Fact]
    public void Format_InvalidPattern_ThrowsFormatException()
    {
        Assert.Throws<FormatException>(() => NamingPatternFormatter.Format("{Nope}", Values));
        Assert.Throws<FormatException>(() => NamingPatternFormatter.Format("{Title", Values));
    }

    [Fact]
    public void DefaultNamingPatternConstants_AreConsistent()
    {
        Assert.Equal(SeriesProfile.DefaultNamingPattern, NamingPatternFormatter.DefaultPattern);
        Assert.Equal(SeriesProfile.DefaultNamingPattern, new AppSettings().JellyfinNamingPattern);
        Assert.True(NamingPatternFormatter.TryValidate(SeriesProfile.DefaultNamingPattern, out _));
    }
}
