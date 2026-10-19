using MediaTaqqer.Models;
using MediaTaqqer.Services;
using Xunit;

namespace MediaTaqqer.Tests;

public class MkvComplianceServiceTests
{
    private readonly MkvComplianceService _compliance;

    public MkvComplianceServiceTests()
    {
        var settings = new SettingsService();
        var mkvTool = new MkvToolService(settings);
        var fileService = new FileService();
        _compliance = new MkvComplianceService(mkvTool, fileService);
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

