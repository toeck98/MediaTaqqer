using MediaTaqqer.Models;
using MediaTaqqer.Services;
using Xunit;

namespace MediaTaqqer.Tests;

public class RenameServiceTests
{
    private readonly RenameService _service = new();

    [Fact]
    public void GeneratePreview_Series_FormatsToJellyfinStandard()
    {
        var files = new List<MediaFile>
        {
            new() { FullPath = @"C:\Media\ep1.mkv", FileName = "ep1.mkv", DirectoryPath = @"C:\Media", Extension = ".mkv" },
            new() { FullPath = @"C:\Media\ep2.mkv", FileName = "ep2.mkv", DirectoryPath = @"C:\Media", Extension = ".mkv" }
        };

        var episodes = new List<Episode>
        {
            new() { EpisodeNumber = 1, Title = "Pilot" },
            new() { EpisodeNumber = 2, Title = "Second" }
        };

        var profile = new SeriesProfile
        {
            SeriesName = "Breaking Bad",
            SeasonNumber = 1,
            Type = MediaType.Series,
            CreateSeasonFolders = true
        };

        var preview = _service.GeneratePreview(files, episodes, profile);

        Assert.Equal(2, preview.Count);
        Assert.Equal("Breaking Bad S01E01 Pilot.mkv", preview[0].NewFileName);
        Assert.Equal(Path.Combine(@"C:\Media", "Season 01"), preview[0].TargetDirectory);
        Assert.Equal(RenameStatus.Ok, preview[0].Status);

        Assert.Equal("Breaking Bad S01E02 Second.mkv", preview[1].NewFileName);
        Assert.Equal(Path.Combine(@"C:\Media", "Season 01"), preview[1].TargetDirectory);
    }

    [Fact]
    public void GeneratePreview_DoubleEpisode_GeneratesDoubleJellyfinFormat()
    {
        var files = new List<MediaFile>
        {
            new() { FullPath = @"C:\Media\ep1.mkv", FileName = "ep1.mkv", DirectoryPath = @"C:\Media", Extension = ".mkv" }
        };

        var episodes = new List<Episode>
        {
            new() { EpisodeNumber = 1, SecondEpisodeNumber = 2, Title = "Doppelfolge" }
        };

        var profile = new SeriesProfile
        {
            SeriesName = "Star Trek",
            SeasonNumber = 2,
            Type = MediaType.Series,
            CreateSeasonFolders = false
        };

        var preview = _service.GeneratePreview(files, episodes, profile);

        Assert.Single(preview);
        Assert.Equal("Star Trek S02E01-E02 Doppelfolge.mkv", preview[0].NewFileName);
        Assert.Equal(@"C:\Media", preview[0].TargetDirectory);
        Assert.Equal(RenameStatus.Ok, preview[0].Status);
    }

    [Fact]
    public void GeneratePreview_WithCompanionFiles_SyncsCompanionRenames()
    {
        var file = new MediaFile
        {
            FullPath = @"C:\Media\episode1.mkv",
            FileName = "episode1.mkv",
            DirectoryPath = @"C:\Media",
            Extension = ".mkv",
            CompanionFiles =
            [
                @"C:\Media\episode1.ger.forced.srt",
                @"C:\Media\episode1.nfo"
            ]
        };

        var episodes = new List<Episode>
        {
            new() { EpisodeNumber = 1, Title = "Test" }
        };

        var profile = new SeriesProfile
        {
            SeriesName = "MyShow",
            SeasonNumber = 1,
            Type = MediaType.Series,
            CreateSeasonFolders = false
        };

        var preview = _service.GeneratePreview([file], episodes, profile);

        Assert.Single(preview);
        var job = preview[0];
        Assert.Equal("MyShow S01E01 Test.mkv", job.NewFileName);
        Assert.Equal(2, job.CompanionRenames.Count);

        Assert.Equal(Path.Combine(@"C:\Media", "MyShow S01E01 Test.ger.forced.srt"), job.CompanionRenames[0].NewPath);
        Assert.Equal(Path.Combine(@"C:\Media", "MyShow S01E01 Test.nfo"), job.CompanionRenames[1].NewPath);
    }

    [Fact]
    public void GeneratePreview_CompanionWithoutSeparatorAfterBaseName_KeepsOnlyExtension()
    {
        // 'Episode 10.srt' beginnt zwar mit 'Episode 1', gehört aber nicht dazu:
        // der Rest '0.srt' darf nicht als Suffix übernommen werden ('NeuerName0.srt').
        var file = new MediaFile
        {
            FullPath = @"C:\Media\Episode 1.mkv",
            FileName = "Episode 1.mkv",
            DirectoryPath = @"C:\Media",
            Extension = ".mkv",
            CompanionFiles =
            [
                @"C:\Media\Episode 1.ger.srt",
                @"C:\Media\Episode 10.srt"
            ]
        };

        var episodes = new List<Episode> { new() { EpisodeNumber = 1, Title = "Test" } };
        var profile = new SeriesProfile
        {
            SeriesName = "MyShow",
            SeasonNumber = 1,
            Type = MediaType.Series,
            CreateSeasonFolders = false
        };

        var job = Assert.Single(_service.GeneratePreview([file], episodes, profile));

        Assert.Equal(Path.Combine(@"C:\Media", "MyShow S01E01 Test.ger.srt"), job.CompanionRenames[0].NewPath);
        Assert.Equal(Path.Combine(@"C:\Media", "MyShow S01E01 Test.srt"), job.CompanionRenames[1].NewPath);
        Assert.DoesNotContain(job.CompanionRenames, c => c.NewPath.Contains("Test0", StringComparison.Ordinal));
    }

    [Fact]
    public void ParseSceneFileName_ExtractsSeriesAndSeasonEpisode()
    {
        var sceneName = "Breaking.Bad.S01E05.Gray.Matter.1080p.BluRay.x264-ROVERS.mkv";
        var parsed = RenameService.ParseSceneFileName(sceneName);

        Assert.Equal("Breaking Bad", parsed.CleanTitle);
        Assert.Equal(1, parsed.Season);
        Assert.Equal(5, parsed.Episode);
    }

    [Fact]
    public void ReplaceGermanUmlauts_WorksCorrectly()
    {
        var text = "Über große Flüsse";
        var replaced = RenameService.ReplaceGermanUmlauts(text);

        Assert.Equal("Ueber grosse Fluesse", replaced);
    }

    [Fact]
    public void SmartSortFiles_SortsByDetectedSeasonAndEpisode()
    {
        var files = new List<MediaFile>
        {
            new() { FileName = "Show.S01E03.mkv", FullPath = @"C:\Show.S01E03.mkv" },
            new() { FileName = "Show.S01E01.mkv", FullPath = @"C:\Show.S01E01.mkv" },
            new() { FileName = "Show.S01E02.mkv", FullPath = @"C:\Show.S01E02.mkv" }
        };

        var sorted = RenameService.SmartSortFiles(files);

        Assert.Equal("Show.S01E01.mkv", sorted[0].FileName);
        Assert.Equal("Show.S01E02.mkv", sorted[1].FileName);
        Assert.Equal("Show.S01E03.mkv", sorted[2].FileName);
    }

    [Fact]
    public void AutoMatchFilesToEpisodes_MatchesFilesToMatchingEpisodeNumbers()
    {
        var files = new List<MediaFile>
        {
            new() { FileName = "Episode_02.mkv", FullPath = @"C:\Episode_02.mkv" },
            new() { FileName = "Show.S01E01.mkv", FullPath = @"C:\Show.S01E01.mkv" }
        };

        var episodes = new List<Episode>
        {
            new() { EpisodeNumber = 1, Title = "Pilot" },
            new() { EpisodeNumber = 2, Title = "Two" }
        };

        var matched = RenameService.AutoMatchFilesToEpisodes(files, episodes);

        Assert.Equal("Show.S01E01.mkv", matched[0].FileName);
        Assert.Equal("Episode_02.mkv", matched[1].FileName);
    }
}
