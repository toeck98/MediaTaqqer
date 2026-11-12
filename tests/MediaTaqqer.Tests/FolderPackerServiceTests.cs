using MediaTaqqer.Models;
using MediaTaqqer.Services;
using Xunit;

namespace MediaTaqqer.Tests;

public class FolderPackerServiceTests
{
    private readonly FolderPackerService _service = new(new FileService());

    [Fact]
    public void PlanMoviePacking_CreatesIndividualMovieFoldersWithSidecars()
    {
        var movies = new List<MediaFile>
        {
            new()
            {
                FullPath = @"C:\Movies\Inception (2010).mkv",
                FileName = "Inception (2010).mkv",
                DirectoryPath = @"C:\Movies",
                FileSizeBytes = 1000,
                CompanionFiles =
                [
                    @"C:\Movies\Inception (2010).ger.forced.srt",
                    @"C:\Movies\Inception (2010).nfo"
                ]
            }
        };

        var plan = _service.PlanMoviePacking(@"C:\Movies", movies);

        Assert.Equal(3, plan.Count);

        // Hauptfilm
        Assert.Equal(Path.Combine(@"C:\Movies", "Inception (2010)", "Inception (2010).mkv"), plan[0].DestinationPath);
        Assert.True(plan[0].IsVideo);

        // Untertitel
        Assert.Equal(Path.Combine(@"C:\Movies", "Inception (2010)", "Inception (2010).ger.forced.srt"), plan[1].DestinationPath);
        Assert.False(plan[1].IsVideo);

        // NFO
        Assert.Equal(Path.Combine(@"C:\Movies", "Inception (2010)", "Inception (2010).nfo"), plan[2].DestinationPath);
        Assert.False(plan[2].IsVideo);
    }

    [Fact]
    public void PlanConsolidation_FlattensEpisodesAndMovesTrashCorrectly()
    {
        var tempRoot = Path.Combine(Path.GetTempPath(), "MediaTaqqer_Test_" + Guid.NewGuid().ToString("N"));
        var destFolder = Path.Combine(tempRoot, "Staffel 01");
        var ep1Folder = Path.Combine(tempRoot, "Ep01_Release");
        var ep2Folder = Path.Combine(tempRoot, "Ep02_Release");

        try
        {
            Directory.CreateDirectory(destFolder);
            Directory.CreateDirectory(ep1Folder);
            Directory.CreateDirectory(ep2Folder);

            var ep1Video = Path.Combine(ep1Folder, "Show.S01E01.mkv");
            var ep1Nfo = Path.Combine(ep1Folder, "release.nfo");
            var ep2Video = Path.Combine(ep2Folder, "Show.S01E02.mp4");

            File.WriteAllText(ep1Video, "dummy-video-content-1");
            File.WriteAllText(ep1Nfo, "nfo content");
            File.WriteAllText(ep2Video, "dummy-video-content-2");

            var sourceFolders = new List<string> { ep1Folder, ep2Folder };

            var plan = _service.PlanConsolidation(sourceFolders, destFolder, moveNonVideosToTrash: true);

            Assert.Equal(3, plan.Count);

            var videos = plan.Where(p => p.IsVideo).ToList();
            var nonVideos = plan.Where(p => !p.IsVideo).ToList();

            Assert.Equal(2, videos.Count);
            Assert.Single(nonVideos);

            // Videos sollen flach im Zielordner liegen
            Assert.Contains(videos, v => v.DestinationPath == Path.Combine(destFolder, "Show.S01E01.mkv"));
            Assert.Contains(videos, v => v.DestinationPath == Path.Combine(destFolder, "Show.S01E02.mp4"));

            // Nicht-Videos sollen in destFolder/trash landen
            Assert.Equal(Path.Combine(destFolder, "trash", "release.nfo"), nonVideos[0].DestinationPath);
        }
        finally
        {
            if (Directory.Exists(tempRoot))
            {
                Directory.Delete(tempRoot, recursive: true);
            }
        }
    }

    [Fact]
    public void PlanConsolidation_WhenMoveNonVideosToTrashIsFalse_IgnoresNonVideos()
    {
        var tempRoot = Path.Combine(Path.GetTempPath(), "MediaTaqqer_Test_" + Guid.NewGuid().ToString("N"));
        var destFolder = Path.Combine(tempRoot, "Staffel 01");
        var ep1Folder = Path.Combine(tempRoot, "Ep01_Release");

        try
        {
            Directory.CreateDirectory(destFolder);
            Directory.CreateDirectory(ep1Folder);

            var ep1Video = Path.Combine(ep1Folder, "Show.S01E01.mkv");
            var ep1Nfo = Path.Combine(ep1Folder, "release.nfo");

            File.WriteAllText(ep1Video, "video");
            File.WriteAllText(ep1Nfo, "nfo");

            var plan = _service.PlanConsolidation([ep1Folder], destFolder, moveNonVideosToTrash: false);

            Assert.Single(plan);
            Assert.True(plan[0].IsVideo);
            Assert.Equal(Path.Combine(destFolder, "Show.S01E01.mkv"), plan[0].DestinationPath);
        }
        finally
        {
            if (Directory.Exists(tempRoot))
            {
                Directory.Delete(tempRoot, recursive: true);
            }
        }
    }

    [Fact]
    public void PlanConsolidation_EmptyOrInvalidDestination_ReturnsEmptyList()
    {
        var plan = _service.PlanConsolidation([@"C:\SomeFolder"], "");
        Assert.Empty(plan);
    }
}
