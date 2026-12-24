using MediaTaqqer.Core.FileSystem;
using MediaTaqqer.Core.Matching;
using MediaTaqqer.Core.Media;
using MediaTaqqer.Core.Naming;
using Xunit;

namespace MediaTaqqer.Core.Tests;

/// <summary>
/// Kooperativer Abbruch von Batch-Operationen: Es wird zwischen zwei Dateien abgebrochen und ein Teilergebnis
/// geliefert (keine Exception), damit bereits erfolgte Änderungen bekannt bleiben (Undo, UI-Meldung).
/// </summary>
public class CancellationTests
{
    /// <summary>Synchroner IProgress (Progress&lt;T&gt; würde asynchron posten) - macht den Abbruchzeitpunkt deterministisch.</summary>
    private sealed class SyncProgress<T>(Action<T> onReport) : IProgress<T>
    {
        public void Report(T value) => onReport(value);
    }

    private static string[] FileNamesIn(string directory) =>
        Directory.GetFiles(directory).Select(f => Path.GetFileName(f)).OrderBy(n => n, StringComparer.Ordinal).ToArray();

    private static List<RenameJob> CreateRenameJobs(TempDirectory temp, RenameService service)
    {
        var files = new[] { "a.mkv", "b.mkv", "c.mkv" }
            .Select(name => new MediaFile
            {
                FullPath = temp.CreateFile(name),
                FileName = name,
                DirectoryPath = temp.Path,
                Extension = ".mkv"
            })
            .ToList();

        var episodes = new List<Episode>
        {
            new() { EpisodeNumber = 1, Title = "Eins" },
            new() { EpisodeNumber = 2, Title = "Zwei" },
            new() { EpisodeNumber = 3, Title = "Drei" }
        };
        var profile = new SeriesProfile { SeriesName = "Show", SeasonNumber = 1, CreateSeasonFolders = false };

        return service.GeneratePreview(EpisodeMatcher.AssignInOrder(files, episodes), profile);
    }

    // ---------- RenameService ----------

    [Fact]
    public async Task ExecuteRenamesAsync_WithoutCancellation_RunsAllJobsAndIsNotMarkedCancelled()
    {
        using var temp = new TempDirectory();
        var service = new RenameService(TestAccess.Operations);
        var jobs = CreateRenameJobs(temp, service);

        var result = await service.ExecuteRenamesAsync(jobs);

        Assert.False(result.WasCancelled);
        Assert.Equal(3, result.SuccessCount);
        Assert.All(jobs, j => Assert.Equal(RenameStatus.Done, j.Status));
    }

    [Fact]
    public async Task ExecuteRenamesAsync_AlreadyCancelled_RenamesNothingAndDoesNotThrow()
    {
        using var temp = new TempDirectory();
        var service = new RenameService(TestAccess.Operations);
        var jobs = CreateRenameJobs(temp, service);
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        var result = await service.ExecuteRenamesAsync(jobs, ct: cts.Token);

        Assert.True(result.WasCancelled);
        Assert.Equal(0, result.SuccessCount);
        Assert.Empty(result.SuccessfulRenames);
        Assert.Equal(new[] { "a.mkv", "b.mkv", "c.mkv" }, FileNamesIn(temp.Path));
    }

    [Fact]
    public async Task ExecuteRenamesAsync_CancelledAfterFirstJob_ReturnsPartialResultForUndo()
    {
        using var temp = new TempDirectory();
        var service = new RenameService(TestAccess.Operations);
        var jobs = CreateRenameJobs(temp, service);
        using var cts = new CancellationTokenSource();
        var progress = new SyncProgress<int>(_ => cts.Cancel()); // nach dem ersten abgeschlossenen Job

        var result = await service.ExecuteRenamesAsync(jobs, progress, cts.Token);

        Assert.True(result.WasCancelled);
        Assert.Equal(1, result.SuccessCount);
        // Teilergebnis enthält genau die erfolgte Umbenennung (für den Undo-Verlauf)
        var rename = Assert.Single(result.SuccessfulRenames);
        Assert.EndsWith("a.mkv", rename.OldPath);
        Assert.Equal(RenameStatus.Done, jobs[0].Status);
        // Restliche Jobs unangetastet: weiterhin ausführbar
        Assert.Equal(RenameStatus.Ok, jobs[1].Status);
        Assert.Equal(RenameStatus.Ok, jobs[2].Status);
        Assert.Equal(new[] { "Show S01E01 Eins.mkv", "b.mkv", "c.mkv" }, FileNamesIn(temp.Path));
    }

    [Fact]
    public async Task ExecuteRenamesAsync_ReportsProgressAfterEveryJob()
    {
        using var temp = new TempDirectory();
        var service = new RenameService(TestAccess.Operations);
        var jobs = CreateRenameJobs(temp, service);
        var reported = new List<int>();

        await service.ExecuteRenamesAsync(jobs, new SyncProgress<int>(reported.Add));

        Assert.Equal(new[] { 33, 66, 100 }, reported.ToArray());
    }

    // ---------- FolderPackerService ----------

    private static List<PackerPlanItem> CreatePackPlan(TempDirectory temp, string destination)
    {
        Directory.CreateDirectory(destination);
        return new[] { "a.mkv", "b.mkv", "c.mkv" }
            .Select(name => new PackerPlanItem
            {
                SourcePath = temp.CreateFile(Path.Combine("quelle", name)),
                DestinationPath = Path.Combine(destination, name),
                SourceFolder = temp.Combine("quelle"),
                IsVideo = true
            })
            .ToList();
    }

    [Fact]
    public async Task ExecutePackingAsync_AlreadyCancelled_MovesNothingAndDoesNotThrow()
    {
        using var temp = new TempDirectory();
        var destination = temp.Combine("ziel");
        var plan = CreatePackPlan(temp, destination);
        var service = new FolderPackerService(TestAccess.Operations, TestAccess.Everything);
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        var result = await service.ExecutePackingAsync(plan, deleteEmptySourceFolders: false, ct: cts.Token);

        Assert.True(result.WasCancelled);
        Assert.Equal(0, result.SuccessCount);
        Assert.Empty(Directory.GetFiles(destination));
        Assert.Equal(3, Directory.GetFiles(temp.Combine("quelle")).Length);
    }

    [Fact]
    public async Task ExecutePackingAsync_CancelledAfterFirstFile_ReturnsPartialResult()
    {
        using var temp = new TempDirectory();
        var destination = temp.Combine("ziel");
        var plan = CreatePackPlan(temp, destination);
        var service = new FolderPackerService(TestAccess.Operations, TestAccess.Everything);
        using var cts = new CancellationTokenSource();
        var progress = new SyncProgress<int>(_ => cts.Cancel());

        var result = await service.ExecutePackingAsync(plan, deleteEmptySourceFolders: false, progress, cts.Token);

        Assert.True(result.WasCancelled);
        Assert.Equal(1, result.SuccessCount);
        Assert.Single(result.MovedFiles);
        Assert.Equal(new[] { "a.mkv" }, FileNamesIn(destination));
        Assert.Equal(new[] { "b.mkv", "c.mkv" }, FileNamesIn(temp.Combine("quelle")));
    }

    [Fact]
    public async Task ExecutePackingAsync_WithoutCancellation_IsNotMarkedCancelled()
    {
        using var temp = new TempDirectory();
        var destination = temp.Combine("ziel");
        var plan = CreatePackPlan(temp, destination);
        var service = new FolderPackerService(TestAccess.Operations, TestAccess.Everything);

        var result = await service.ExecutePackingAsync(plan, deleteEmptySourceFolders: false);

        Assert.False(result.WasCancelled);
        Assert.Equal(3, result.SuccessCount);
    }
}
