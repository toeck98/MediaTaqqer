using MediaTaqqer.Core.FileSystem;
using MediaTaqqer.Core.Media;
using MediaTaqqer.Core.Naming;
using Xunit;

namespace MediaTaqqer.Core.Tests;

public class FolderPackerServiceTests
{
    private readonly FolderPackerService _service = new(TestAccess.Operations, TestAccess.Everything);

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
            var ep1Junk = Path.Combine(ep1Folder, "release.txt");
            var ep2Video = Path.Combine(ep2Folder, "Show.S01E02.mp4");

            File.WriteAllText(ep1Video, "dummy-video-content-1");
            File.WriteAllText(ep1Junk, "junk content");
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

            // Sonstige Nicht-Videos sollen in destFolder/trash landen
            Assert.Equal(Path.Combine(destFolder, "trash", "release.txt"), nonVideos[0].DestinationPath);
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

    [Fact]
    public void PlanConsolidation_SubtitlesAndNfo_AreNeverMovedToTrash()
    {
        using var temp = new TempDirectory();
        var dest = temp.Combine("Staffel 01");
        var src = temp.Combine("Ep01_Release");
        Directory.CreateDirectory(dest);

        temp.CreateFile("Ep01_Release/Show.S01E01.mkv");
        // Gehören zum Video -> wandern flach mit ins Ziel
        temp.CreateFile("Ep01_Release/Show.S01E01.ger.forced.srt");
        temp.CreateFile("Ep01_Release/Show.S01E01.nfo");
        // Generische Untertitel/NFO ohne Bezug zu einem Video -> bleiben unangetastet (nie in den Müll)
        temp.CreateFile("Ep01_Release/release.nfo");
        temp.CreateFile("Ep01_Release/Subs/English.srt");
        temp.CreateFile("Ep01_Release/Subs/German.ass");
        temp.CreateFile("Ep01_Release/Subs/forced.sup");
        temp.CreateFile("Ep01_Release/Subs/web.vtt");
        // Echter Müll -> trash
        temp.CreateFile("Ep01_Release/sample.txt");

        var plan = _service.PlanConsolidation([src], dest, moveNonVideosToTrash: true);

        // Nichts Geschütztes darf im trash-Ordner landen
        var trashRoot = Path.Combine(dest, "trash");
        Assert.DoesNotContain(plan, p =>
            p.DestinationPath.StartsWith(trashRoot, StringComparison.OrdinalIgnoreCase) &&
            SidecarMatcher.IsProtectedFile(p.SourceFileName));

        var planned = plan.Select(p => p.SourceFileName).OrderBy(n => n, StringComparer.Ordinal).ToArray();
        Assert.Equal(
            new[] { "Show.S01E01.ger.forced.srt", "Show.S01E01.mkv", "Show.S01E01.nfo", "sample.txt" },
            planned);

        Assert.Equal(Path.Combine(dest, "Show.S01E01.ger.forced.srt"),
            plan.Single(p => p.SourceFileName == "Show.S01E01.ger.forced.srt").DestinationPath);
        Assert.Equal(Path.Combine(dest, "trash", "sample.txt"),
            plan.Single(p => p.SourceFileName == "sample.txt").DestinationPath);
    }

    [Fact]
    public void PlanConsolidation_ExcludesTrashFolderAndFilesAlreadyInDestination()
    {
        using var temp = new TempDirectory();
        var dest = temp.Combine("Staffel 01");

        temp.CreateFile("Staffel 01/Already.S01E00.mkv");          // schon im Ziel
        temp.CreateFile("Staffel 01/trash/old.mkv");                // alter Müll
        temp.CreateFile("Staffel 01/trash/old.txt");
        temp.CreateFile("Staffel 01/Ep01_Release/Show.S01E01.mkv"); // soll eingeplant werden

        // Quellordner enthält das Ziel (z. B. Staffelordner selbst als Quelle gewählt)
        var plan = _service.PlanConsolidation([dest], dest, moveNonVideosToTrash: true);

        var item = Assert.Single(plan);
        Assert.Equal("Show.S01E01.mkv", item.SourceFileName);
        Assert.Equal(Path.Combine(dest, "Show.S01E01.mkv"), item.DestinationPath);
    }

    [Fact]
    public async Task ExecutePackingAsync_KeepsUnrelatedSubtitlesInPlaceAndMovesSidecarsWithVideo()
    {
        using var temp = new TempDirectory();
        var dest = temp.Combine("Staffel 01");
        var src = temp.Combine("Ep01_Release");
        Directory.CreateDirectory(dest);

        temp.CreateFile("Ep01_Release/Show.S01E01.mkv");
        temp.CreateFile("Ep01_Release/Show.S01E01.ger.srt");
        temp.CreateFile("Ep01_Release/Subs/English.srt");
        temp.CreateFile("Ep01_Release/sample.txt");

        var plan = _service.PlanConsolidation([src], dest, moveNonVideosToTrash: true);
        var result = await _service.ExecutePackingAsync(plan, deleteEmptySourceFolders: true);

        Assert.Empty(result.Errors);
        Assert.True(File.Exists(Path.Combine(dest, "Show.S01E01.mkv")));
        Assert.True(File.Exists(Path.Combine(dest, "Show.S01E01.ger.srt")));
        Assert.True(File.Exists(Path.Combine(dest, "trash", "sample.txt")));
        // Untertitel ohne Video-Bezug: unangetastet, Quellordner wird deshalb nicht gelöscht
        Assert.True(File.Exists(Path.Combine(src, "Subs", "English.srt")));
        Assert.False(Directory.Exists(Path.Combine(dest, "trash", "Subs")));
    }

    [Fact]
    public async Task ExecutePackingAsync_SourceFileVanished_IsReportedAsError()
    {
        using var temp = new TempDirectory();
        var dest = temp.Combine("Dest");
        Directory.CreateDirectory(dest);

        var plan = new List<PackerPlanItem>
        {
            new()
            {
                SourcePath = temp.Combine("gone.mkv"),
                DestinationPath = Path.Combine(dest, "gone.mkv"),
                SourceFolder = temp.Path,
                IsVideo = true
            }
        };

        var result = await _service.ExecutePackingAsync(plan, deleteEmptySourceFolders: false);

        Assert.Equal(0, result.SuccessCount);
        Assert.Single(result.Errors);
    }
}
