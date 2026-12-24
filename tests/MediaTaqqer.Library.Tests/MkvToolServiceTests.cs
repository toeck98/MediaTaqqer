using MediaTaqqer.Core.Media;
using MediaTaqqer.Library.MediaTools;
using MediaTaqqer.Library.Settings;
using Xunit;

namespace MediaTaqqer.Library.Tests;

public sealed class MkvToolServiceTests : IDisposable
{
    private readonly TempDirectory _settingsDir = new();
    private readonly FakeProcessRunner _runner = new();
    private readonly MkvToolService _service;

    public MkvToolServiceTests()
    {
        _service = new MkvToolService(new SettingsService(_settingsDir.Combine("settings.json")), _runner, TestAccess.Everything);
    }

    public void Dispose() => _settingsDir.Dispose();

    [Fact]
    public void ParseMkvMergeJson_ExtractsTracksAndProperties()
    {
        var sampleJson = """
        {
          "container": {
            "properties": {
              "title": "Breaking Bad S01E01",
              "duration": 3600000000000
            }
          },
          "tracks": [
            {
              "id": 0,
              "type": "video",
              "codec": "MPEG-H/HEVC/h.265",
              "properties": {
                "language": "und",
                "default_track": true,
                "forced_track": false,
                "uid": 1001,
                "pixel_dimensions": "1920x1080"
              }
            },
            {
              "id": 1,
              "type": "audio",
              "codec": "AAC",
              "properties": {
                "language": "ger",
                "track_name": "Stereo",
                "default_track": true,
                "forced_track": false,
                "uid": 1002,
                "audio_channels": 2,
                "audio_sampling_frequency": 48000
              }
            },
            {
              "id": 2,
              "type": "subtitles",
              "codec": "SubRip/SRT",
              "properties": {
                "language": "ger",
                "track_name": "Forced",
                "default_track": false,
                "forced_track": true,
                "uid": 1003
              }
            }
          ]
        }
        """;

        var info = _service.ParseMkvMergeJson(@"C:\test.mkv", sampleJson);

        Assert.Equal(@"C:\test.mkv", info.FilePath);
        Assert.Equal("Breaking Bad S01E01", info.Title);
        Assert.Equal(TimeSpan.FromHours(1), info.Duration);
        Assert.Equal(3, info.Tracks.Count);

        // Video
        Assert.Equal(TrackType.Video, info.Tracks[0].Type);
        Assert.Equal("H.265 / HEVC", info.Tracks[0].CodecFriendly);
        Assert.Equal((ulong)1001, info.Tracks[0].Uid);

        // Audio
        Assert.Equal(TrackType.Audio, info.Tracks[1].Type);
        Assert.Equal("ger", info.Tracks[1].Language);
        Assert.True(info.Tracks[1].IsDefault);
        Assert.Contains("2 Kanäle", info.Tracks[1].Properties);

        // Subtitle
        Assert.Equal(TrackType.Subtitles, info.Tracks[2].Type);
        Assert.Equal("ger", info.Tracks[2].Language);
        Assert.True(info.Tracks[2].IsForced);
        Assert.False(info.Tracks[2].IsDefault);
    }

    [Fact]
    public void BuildPropEditArguments_GroupsByTrackAndFormatsCorrectly()
    {
        var edits = new List<TrackEdit>
        {
            new() { TrackId = 1, TrackUid = 1002, Property = "language", Value = "ger" },
            new() { TrackId = 1, TrackUid = 1002, Property = "flag-default", Value = "1" },
            new() { TrackId = 2, TrackUid = 1003, Property = "flag-forced", Value = "1" }
        };

        var args = _service.BuildPropEditArguments(@"C:\test.mkv", edits);

        // Jedes Element ist genau ein Argument (ArgumentList) - kein manuelles Quoting
        Assert.Equal(
            new[]
            {
                @"C:\test.mkv",
                "--edit", "track:=1002", "--set", "language=ger", "--set", "flag-default=1",
                "--edit", "track:=1003", "--set", "flag-forced=1"
            },
            args.ToArray());
    }

    [Fact]
    public void BuildPropEditArguments_TrackNameWithQuotesAndSpaces_StaysSingleUnescapedArgument()
    {
        var edits = new List<TrackEdit>
        {
            new() { TrackId = 1, TrackUid = 1002, Property = "name", Value = "Director's \"Cut\" --edit evil" }
        };

        var args = _service.BuildPropEditArguments(@"C:\My Movies\test file.mkv", edits);

        Assert.Equal(@"C:\My Movies\test file.mkv", args[0]);
        Assert.Contains("name=Director's \"Cut\" --edit evil", args);
        // Der Wert darf keine zusätzlichen Optionen einschleusen
        Assert.Single(args, a => a == "--edit");
    }

    [Fact]
    public void GenerateCommandPreview_QuotesArgumentsWithSpacesForDisplay()
    {
        var edits = new List<TrackEdit>
        {
            new() { TrackId = 1, TrackUid = 1002, Property = "name", Value = "Deutsch Forced" }
        };

        var preview = _service.GenerateCommandPreview(@"C:\My Movies\test.mkv", edits);

        Assert.Equal("mkvpropedit \"C:\\My Movies\\test.mkv\" --edit track:=1002 --set \"name=Deutsch Forced\"", preview);
    }

    [Fact]
    public async Task ApplyBatchEditsAsync_PassesArgumentsToRunner_AndAcceptsWarningExitCode()
    {
        _runner.Handler = (_, _) => new ProcessResult(1, "Warning: irgendwas", string.Empty);
        var edits = new List<TrackEdit> { new() { TrackId = 1, TrackUid = 5, Property = "flag-default", Value = "1" } };

        await _service.ApplyBatchEditsAsync(@"C:\test.mkv", edits);

        var call = Assert.Single(_runner.Calls);
        Assert.Contains("mkvpropedit", call.FileName);
        Assert.Equal(@"C:\test.mkv", call.Arguments[0]);
    }

    [Fact]
    public async Task ApplyBatchEditsAsync_ExitCodeTwo_ThrowsWithToolOutput()
    {
        _runner.Handler = (_, _) => new ProcessResult(2, "Error: Die Datei ist gesperrt.", string.Empty);
        var edits = new List<TrackEdit> { new() { TrackId = 1, Property = "flag-default", Value = "1" } };

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => _service.ApplyBatchEditsAsync(@"C:\test.mkv", edits));

        Assert.Contains("ExitCode 2", ex.Message);
        Assert.Contains("gesperrt", ex.Message);
    }

    [Fact]
    public async Task GetFileInfoAsync_ParsesJsonAndAcceptsWarningExitCode()
    {
        using var temp = new TempDirectory();
        var mkv = temp.CreateFile("test.mkv");
        _runner.Handler = (_, _) => new ProcessResult(1, """{"container":{"properties":{"title":"T"}},"tracks":[]}""", string.Empty);

        var info = await _service.GetFileInfoAsync(mkv);

        Assert.Equal("T", info.Title);
        var call = Assert.Single(_runner.Calls);
        Assert.Equal(new[] { "-J", mkv }, call.Arguments.ToArray());
    }

    [Fact]
    public async Task GetFileInfoAsync_ExitCodeTwo_Throws()
    {
        using var temp = new TempDirectory();
        var mkv = temp.CreateFile("broken.mkv");
        _runner.Handler = (_, _) => new ProcessResult(2, string.Empty, "Error: kein gültiges Matroska-Format");

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => _service.GetFileInfoAsync(mkv));

        Assert.Contains("Matroska", ex.Message);
    }

    [Theory]
    // Regression: 'E-AC-3' enthält 'AC-3' und wurde fälschlich als einfaches AC-3 angezeigt
    [InlineData("E-AC-3", "E-AC3 / DD+")]
    [InlineData("e-ac-3", "E-AC3 / DD+")]
    [InlineData("EAC3", "E-AC3 / DD+")]
    [InlineData("E-AC-3 Atmos", "E-AC3 / DD+")]
    [InlineData("AC-3", "AC3 / Dolby Digital")]
    [InlineData("AC3", "AC3 / Dolby Digital")]
    [InlineData("AAC", "AAC")]
    [InlineData("DTS-HD Master Audio", "DTS-HD")]
    [InlineData("DTS", "DTS")]
    [InlineData("TrueHD", "Dolby TrueHD")]
    [InlineData("FLAC", "FLAC")]
    public void MapFriendlyCodec_DistinguishesEac3FromAc3AndOtherAudioCodecs(string rawCodec, string expected)
    {
        Assert.Equal(expected, MkvToolService.MapFriendlyCodec(rawCodec, TrackType.Audio));
    }

    [Fact]
    public void ParseMkvMergeJson_Eac3AndAc3Tracks_GetDistinctFriendlyCodecs()
    {
        var json = """
        {
          "tracks": [
            { "id": 1, "type": "audio", "codec": "E-AC-3", "properties": { "language": "ger" } },
            { "id": 2, "type": "audio", "codec": "AC-3",   "properties": { "language": "eng" } }
          ]
        }
        """;

        var info = _service.ParseMkvMergeJson(@"C:\test.mkv", json);

        Assert.Equal("E-AC3 / DD+", info.Tracks[0].CodecFriendly);
        Assert.Equal("AC3 / Dolby Digital", info.Tracks[1].CodecFriendly);
    }

    [Fact]
    public void IsSuccessExitCode_TreatsWarningsAsSuccessAndErrorsAsFailure()
    {
        Assert.True(MkvToolService.IsSuccessExitCode(0));
        Assert.True(MkvToolService.IsSuccessExitCode(1));
        Assert.False(MkvToolService.IsSuccessExitCode(2));
    }
}

