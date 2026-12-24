using MediaTaqqer.Core.FileSystem;
using MediaTaqqer.Core.Media;
using MediaTaqqer.Library.Compliance;
using MediaTaqqer.Library.MediaTools;
using MediaTaqqer.Library.Settings;
using Xunit;

namespace MediaTaqqer.Library.Tests;

public sealed class MkvComplianceServiceTests : IDisposable
{
    private readonly TempDirectory _settingsDir = new();
    private readonly FakeProcessRunner _runner = new();
    private readonly MkvComplianceService _compliance;

    public MkvComplianceServiceTests()
    {
        var settings = new SettingsService(_settingsDir.Combine("settings.json"));
        var mkvTool = new MkvToolService(settings, _runner, TestAccess.Everything);
        var fileService = new FileService(TestAccess.Everything);
        _compliance = new MkvComplianceService(mkvTool, fileService);
    }

    public void Dispose() => _settingsDir.Dispose();

    private static FileComplianceResult FixableResult(string path) => new()
    {
        FilePath = path,
        Violations =
        [
            new ComplianceViolation
            {
                FilePath = path,
                IsAutoFixable = true,
                FixEdits = [new TrackEdit { TrackId = 1, TrackUid = 11, Property = "flag-default", Value = "1" }]
            }
        ]
    };

    [Fact]
    public async Task AutoFixAsync_FailureOfOneFile_IsReportedAndOtherFilesAreStillFixed()
    {
        _runner.Handler = (_, args) => args[0].EndsWith("bad.mkv", StringComparison.Ordinal)
            ? new ProcessResult(2, "Error: Datei gesperrt", string.Empty)
            : new ProcessResult(0, string.Empty, string.Empty);

        var bad = FixableResult(@"C:\media\bad.mkv");
        var good = FixableResult(@"C:\media\good.mkv");

        var result = await _compliance.AutoFixAsync([bad, good]);

        Assert.Equal(1, result.SuccessCount);
        var error = Assert.Single(result.Errors);
        Assert.Equal(@"C:\media\bad.mkv", error.File);
        Assert.Contains("Datei gesperrt", error.Error);

        // Fehlgeschlagene Datei behält ihre Verstöße, erfolgreiche nicht
        Assert.NotEmpty(bad.Violations);
        Assert.Empty(good.Violations);
    }

    [Fact]
    public async Task AutoFixAsync_AllSucceed_ReturnsNoErrors()
    {
        var result = await _compliance.AutoFixAsync([FixableResult(@"C:\media\a.mkv"), FixableResult(@"C:\media\b.mkv")]);

        Assert.Equal(2, result.SuccessCount);
        Assert.False(result.HasErrors);
    }

    [Fact]
    public void CheckFile_DefaultAudioWrong_DetectsViolationAndGeneratesFix()
    {
        var info = new MkvFileInfo
        {
            FilePath = @"C:\movie.mkv",
            Tracks =
            [
                new MkvTrack { Id = 1, Type = TrackType.Audio, Language = "eng", IsDefault = true, Uid = 11 },
                new MkvTrack { Id = 2, Type = TrackType.Audio, Language = "ger", IsDefault = false, Uid = 22 }
            ]
        };

        var rule = new ComplianceRule
        {
            Type = ComplianceRuleType.DefaultAudio,
            Language = "ger",
            IsEnabled = true
        };

        var result = _compliance.CheckFile(info, [rule]);

        Assert.False(result.Passed);
        Assert.Single(result.Violations);
        var violation = result.Violations[0];
        Assert.True(violation.IsAutoFixable);
        Assert.Equal(2, violation.FixEdits.Count);

        // Track 2 (ger) -> default=1
        Assert.Contains(violation.FixEdits, e => e.TrackId == 2 && e.Property == "flag-default" && e.Value == "1");
        // Track 1 (eng) -> default=0
        Assert.Contains(violation.FixEdits, e => e.TrackId == 1 && e.Property == "flag-default" && e.Value == "0");
    }

    [Fact]
    public void CheckFile_ForcedSubNotDefault_DetectsViolationAndFixesIt()
    {
        var info = new MkvFileInfo
        {
            FilePath = @"C:\movie.mkv",
            Tracks =
            [
                new MkvTrack { Id = 1, Type = TrackType.Subtitles, Language = "ger", IsDefault = false, IsForced = true, Name = "Forced", Uid = 33 },
                new MkvTrack { Id = 2, Type = TrackType.Subtitles, Language = "ger", IsDefault = true, IsForced = false, Name = "Full", Uid = 44 }
            ]
        };

        var rule = new ComplianceRule
        {
            Type = ComplianceRuleType.DefaultSubtitle,
            Language = "ger",
            MustBeForced = true,
            IsEnabled = true
        };

        var result = _compliance.CheckFile(info, [rule]);

        Assert.False(result.Passed);
        Assert.Single(result.Violations);
        var violation = result.Violations[0];
        Assert.True(violation.IsAutoFixable);

        // Track 1 (forced) -> default=1
        Assert.Contains(violation.FixEdits, e => e.TrackId == 1 && e.Property == "flag-default" && e.Value == "1");
        // Track 2 (full) -> default=0
        Assert.Contains(violation.FixEdits, e => e.TrackId == 2 && e.Property == "flag-default" && e.Value == "0");
    }

    [Fact]
    public void CheckFile_MissingGermanAudio_ReportsNonAutoFixableViolation()
    {
        var info = new MkvFileInfo
        {
            FilePath = @"C:\movie.mkv",
            Tracks =
            [
                new MkvTrack { Id = 1, Type = TrackType.Audio, Language = "eng", IsDefault = true, Uid = 11 }
            ]
        };

        var rule = new ComplianceRule
        {
            Type = ComplianceRuleType.DefaultAudio,
            Language = "ger",
            IsEnabled = true
        };

        var result = _compliance.CheckFile(info, [rule]);

        Assert.False(result.Passed);
        Assert.Single(result.Violations);
        Assert.False(result.Violations[0].IsAutoFixable);
    }

    // ---------- Mehrere Standardspuren ----------

    private static MkvTrack Audio(int id, string language, bool isDefault = false, bool commentary = false) =>
        new() { Id = id, Uid = (ulong)id, Type = TrackType.Audio, Language = language, IsDefault = isDefault, IsCommentary = commentary };

    private static MkvTrack Sub(int id, string language, bool isDefault = false, bool forced = false, bool sdh = false) =>
        new() { Id = id, Uid = (ulong)id, Type = TrackType.Subtitles, Language = language, IsDefault = isDefault, IsForced = forced, IsHearingImpaired = sdh };

    private static MkvFileInfo Mkv(params MkvTrack[] tracks) => new() { FilePath = "film.mkv", Tracks = [.. tracks] };

    private static ComplianceRule Rule(ComplianceRuleType type, bool forced = true) =>
        new() { Type = type, Language = "ger", MustBeForced = forced };

    /// <summary>Wendet die Korrekturen an, damit geprüft werden kann, ob die Datei danach wirklich in Ordnung ist.</summary>
    private static void Apply(MkvFileInfo info, FileComplianceResult result)
    {
        foreach (var edit in result.Violations.SelectMany(v => v.FixEdits))
        {
            var track = info.Tracks.Single(t => t.Id == edit.TrackId);
            if (edit.Property == "flag-default") track.IsDefault = edit.Value == "1";
            if (edit.Property == "flag-forced") track.IsForced = edit.Value == "1";
        }
    }

    [Fact]
    public void DefaultAudio_AllTracksAreDefault_IsReportedAndFixedToOne()
    {
        var info = Mkv(Audio(1, "ger", isDefault: true), Audio(2, "eng", isDefault: true));
        var rule = Rule(ComplianceRuleType.DefaultAudio);

        var result = _compliance.CheckFile(info, [rule]);

        Assert.Contains("2 Audiospuren", Assert.Single(result.Violations).Description);
        Apply(info, result);
        Assert.Equal([1], info.Tracks.Where(t => t.IsDefault).Select(t => t.Id));
        Assert.True(_compliance.CheckFile(info, [rule]).Passed);
    }

    [Fact]
    public void DefaultAudio_PrefersMainTrackOverCommentary()
    {
        var info = Mkv(Audio(1, "deu", commentary: true), Audio(2, "deu"), Audio(3, "eng", isDefault: true));

        Apply(info, _compliance.CheckFile(info, [Rule(ComplianceRuleType.DefaultAudio)]));

        Assert.Equal([2], info.Tracks.Where(t => t.IsDefault).Select(t => t.Id));
    }

    [Fact]
    public void DefaultSubtitle_ForcedAndFullAreDefault_IsReportedAndFixed()
    {
        var info = Mkv(Sub(1, "ger", isDefault: true, forced: true), Sub(2, "ger", isDefault: true));
        var rules = new[] { Rule(ComplianceRuleType.DefaultSubtitle), Rule(ComplianceRuleType.OnlyForcedSubDefault) };

        var result = _compliance.CheckFile(info, rules);

        Assert.Equal(2, result.Violations.Count);
        Apply(info, result);
        Assert.True(_compliance.CheckFile(info, rules).Passed);
    }

    [Fact]
    public void OnlyForcedSubDefault_ReportsEveryFullDefault()
    {
        var info = Mkv(Sub(1, "ger", isDefault: true, forced: true), Sub(2, "ger", isDefault: true), Sub(3, "eng", isDefault: true));

        var result = _compliance.CheckFile(info, [Rule(ComplianceRuleType.OnlyForcedSubDefault)]);

        Assert.Equal([2, 3], result.Violations.SelectMany(v => v.FixEdits).Select(e => e.TrackId));
    }

    [Fact]
    public void DefaultSubtitle_WithoutForced_ChoosesFullSubtitle()
    {
        var info = Mkv(Sub(1, "ger", forced: true), Sub(2, "ger", sdh: true), Sub(3, "ger"), Sub(4, "eng", isDefault: true));
        var rule = Rule(ComplianceRuleType.DefaultSubtitle, forced: false);

        Apply(info, _compliance.CheckFile(info, [rule]));

        Assert.Equal([3], info.Tracks.Where(t => t.IsDefault).Select(t => t.Id));
        Assert.True(_compliance.CheckFile(info, [rule]).Passed);
    }

    // ---------- Externe Untertitel ----------

    [Fact]
    public void ForcedSubExists_AcceptsExternalFile()
    {
        var rule = Rule(ComplianceRuleType.ForcedSubExists);

        Assert.True(_compliance.CheckFile(Mkv(), [rule], [new ExternalSubtitle("film.de.forced.srt", "de", true)]).Passed);
        Assert.False(_compliance.CheckFile(Mkv(), [rule], [new ExternalSubtitle("film.de.srt", "de", false)]).Passed);
        Assert.False(_compliance.CheckFile(Mkv(), [rule], [new ExternalSubtitle("film.en.forced.srt", "en", true)]).Passed);
        Assert.False(_compliance.CheckFile(Mkv(), [rule], [new ExternalSubtitle("film.forced.srt", null, true)]).Passed);
    }

    [Fact]
    public void DefaultSubtitle_ExternalForced_OnlyRemovesEmbeddedDefault()
    {
        var info = Mkv(Sub(1, "eng", isDefault: true));
        var rule = Rule(ComplianceRuleType.DefaultSubtitle);
        ExternalSubtitle[] external = [new("film.de.forced.srt", "de", true)];

        var result = _compliance.CheckFile(info, [rule], external);

        Assert.True(Assert.Single(result.Violations).IsAutoFixable);
        Apply(info, result);
        Assert.True(_compliance.CheckFile(info, [rule], external).Passed);
    }

    [Fact]
    public async Task ScanFolderAsync_UsesSubtitlesNextToTheVideo()
    {
        using var temp = new TempDirectory();
        temp.CreateFile("Film (2020).mkv");
        temp.CreateFile("Film (2020).ger.forced.srt");
        _runner.Handler = (_, _) => new ProcessResult(0, """{"tracks":[]}""", string.Empty);

        var result = await _compliance.ScanFolderAsync(temp.Path, [Rule(ComplianceRuleType.ForcedSubExists)]);

        Assert.True(Assert.Single(result.Results).Passed);
    }

    // ---------- Abbrechen ----------

    [Fact]
    public async Task ScanFolderAsync_Cancelled_KeepsPartialResult()
    {
        using var temp = new TempDirectory();
        temp.CreateFile("a.mkv");
        temp.CreateFile("b.mkv");
        using var cts = new CancellationTokenSource();
        _runner.Handler = (_, _) =>
        {
            cts.Cancel();
            return new ProcessResult(0, """{"tracks":[]}""", string.Empty);
        };

        var result = await _compliance.ScanFolderAsync(temp.Path, [], ct: cts.Token);

        Assert.True(result.WasCancelled);
        Assert.Equal("a.mkv", Assert.Single(result.Results).FileName);
    }

    [Fact]
    public async Task ScanFolderAsync_CancelledBeforeStart_ReturnsEmptyResult()
    {
        using var temp = new TempDirectory();

        var result = await _compliance.ScanFolderAsync(temp.Path, [], ct: new CancellationToken(canceled: true));

        Assert.True(result.WasCancelled);
        Assert.Empty(result.Results);
    }

    [Fact]
    public async Task AutoFixAsync_Cancelled_FinishesCurrentFileAndLeavesTheRest()
    {
        using var cts = new CancellationTokenSource();
        _runner.Handler = (_, _) =>
        {
            cts.Cancel();
            return new ProcessResult(0, string.Empty, string.Empty);
        };
        var first = FixableResult("a.mkv");
        var second = FixableResult("b.mkv");

        var result = await _compliance.AutoFixAsync([first, second], ct: cts.Token);

        Assert.True(result.WasCancelled);
        Assert.Equal(1, result.SuccessCount);
        Assert.Single(_runner.Calls);
        // Der Abbruch darf mkvpropedit nicht mitten im Schreiben beenden
        Assert.False(Assert.Single(_runner.Tokens).CanBeCanceled);
        Assert.Empty(first.Violations);
        Assert.NotEmpty(second.Violations);
    }
}
