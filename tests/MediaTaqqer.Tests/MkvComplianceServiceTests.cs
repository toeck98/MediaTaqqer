using MediaTaqqer.Models;
using MediaTaqqer.Services;
using Xunit;

namespace MediaTaqqer.Tests;

public sealed class MkvComplianceServiceTests : IDisposable
{
    private readonly TempDirectory _settingsDir = new();
    private readonly FakeProcessRunner _runner = new();
    private readonly MkvComplianceService _compliance;

    public MkvComplianceServiceTests()
    {
        var settings = new SettingsService(_settingsDir.Combine("settings.json"));
        var mkvTool = new MkvToolService(settings, _runner);
        var fileService = new FileService();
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
}

