using MediaTaqqer.Models;
using MediaTaqqer.Services;
using Xunit;

namespace MediaTaqqer.Tests;

public class MkvToolServiceTests
{
    private readonly MkvToolService _service = new(new SettingsService());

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

        Assert.Contains("\"C:\\test.mkv\"", args);
        Assert.Contains("--edit track:@1002 --set language=\"ger\" --set flag-default=\"1\"", args);
        Assert.Contains("--edit track:@1003 --set flag-forced=\"1\"", args);
    }
}

