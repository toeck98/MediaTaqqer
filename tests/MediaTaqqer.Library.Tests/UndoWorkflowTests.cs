using MediaTaqqer.Core.FileSystem;
using MediaTaqqer.Core.Matching;
using MediaTaqqer.Core.Media;
using MediaTaqqer.Core.Naming;
using MediaTaqqer.Library.History;
using Xunit;

namespace MediaTaqqer.Library.Tests;

/// <summary>
/// Undo/Redo nach FolderPacker, GoPro-Rename und Serien-Umbenennung inkl. Aufräumen leerer Verzeichnisse.
/// Verglichen werden komplette Verzeichnisbäume (Dateien UND Ordner) vor der Operation und nach dem Undo.
/// </summary>
public class UndoWorkflowTests
{
    private readonly FolderPackerService _packer = new(TestAccess.Operations, TestAccess.Everything);
    private readonly RenameService _renamer = new(TestAccess.Operations);
    private readonly GoProRenameService _goPro = new(TestAccess.Operations, TestAccess.Everything);
    private readonly UndoService _undo = new(TestAccess.Operations);

    /// <summary>Alle Dateien und Ordner relativ zum Temp-Verzeichnis, Ordner mit '/' am Ende, sortiert.</summary>
    private static string[] Tree(TempDirectory temp) =>
        Directory.GetFileSystemEntries(temp.Path, "*", SearchOption.AllDirectories)
            .Select(p => Path.GetRelativePath(temp.Path, p).Replace('\\', '/') + (Directory.Exists(p) ? "/" : string.Empty))
            .OrderBy(p => p, StringComparer.Ordinal)
            .ToArray();

    /// <summary>Staffel-Szenario: zwei Release-Ordner und ein bereits existierender, leerer Zielordner.</summary>
    private static string[] CreateSeasonScenario(TempDirectory temp)
    {
        Directory.CreateDirectory(temp.Combine("Staffel"));
        temp.CreateFile("ep1/Show.S01E01.mkv", "video-1");
        temp.CreateFile("ep1/Show.S01E01.ger.srt", "untertitel-1");
        temp.CreateFile("ep1/sample.txt", "muell");
        temp.CreateFile("ep2/Show.S01E02.mkv", "video-2");
        return Tree(temp);
    }

    private async Task<PackerExecutionResult> PackSeasonAsync(TempDirectory temp)
    {
        var plan = _packer.PlanConsolidation([temp.Combine("ep1"), temp.Combine("ep2")], temp.Combine("Staffel"));
        var result = await _packer.ExecutePackingAsync(plan, deleteEmptySourceFolders: true);
        _undo.RecordOperation("Staffelordner packen", result.MovedFiles, result.CreatedDirectories);
        return result;
    }

    // ---------- FolderPacker ----------

    [Fact]
    public async Task Undo_AfterPackingSeason_RestoresFilesAndSourceFoldersAndRemovesCreatedTrash()
    {
        using var temp = new TempDirectory();
        var before = CreateSeasonScenario(temp);

        var packed = await PackSeasonAsync(temp);

        // Vorbedingung: wirklich gepackt, Quellordner weg, trash neu angelegt
        Assert.Empty(packed.Errors);
        Assert.Equal(4, packed.MovedFiles.Count);
        Assert.False(Directory.Exists(temp.Combine("ep1")));
        Assert.False(Directory.Exists(temp.Combine("ep2")));
        Assert.True(File.Exists(temp.Combine("Staffel", "trash", "sample.txt")));
        // Nur 'trash' wurde angelegt - der Zielordner 'Staffel' existierte schon
        Assert.Equal(new[] { temp.Combine("Staffel", "trash") }, packed.CreatedDirectories.ToArray());

        var undo = await _undo.UndoAsync();

        Assert.True(undo.Success, undo.Message);
        Assert.Equal(4, undo.RestoredCount);
        Assert.Equal(new[] { temp.Combine("Staffel", "trash") }, undo.RemovedDirectories.ToArray());
        Assert.Contains("leere", undo.Message);
        // Exakt der Zustand vor dem Packen: gleiche Dateien, gleiche Ordner (Staffel bleibt, trash weg, ep1/ep2 zurück)
        Assert.Equal(before, Tree(temp));
        Assert.Equal("video-1", File.ReadAllText(temp.Combine("ep1", "Show.S01E01.mkv")));
        Assert.Equal("untertitel-1", File.ReadAllText(temp.Combine("ep1", "Show.S01E01.ger.srt")));
    }

    [Fact]
    public async Task Undo_WithCleanupDisabled_KeepsEmptyCreatedDirectories()
    {
        using var temp = new TempDirectory();
        CreateSeasonScenario(temp);
        await PackSeasonAsync(temp);

        var undo = await _undo.UndoAsync(cleanupEmptyDirectories: false);

        Assert.True(undo.Success, undo.Message);
        Assert.Empty(undo.RemovedDirectories);
        Assert.True(Directory.Exists(temp.Combine("Staffel", "trash")));
        Assert.Empty(Directory.GetFileSystemEntries(temp.Combine("Staffel", "trash")));
    }

    [Fact]
    public async Task Undo_DoesNotRemoveCreatedDirectoryThatIsNoLongerEmpty()
    {
        using var temp = new TempDirectory();
        CreateSeasonScenario(temp);
        await PackSeasonAsync(temp);
        // Nach dem Packen legt der Benutzer eigene Dateien in 'trash' ab
        temp.CreateFile("Staffel/trash/eigene-datei.txt", "wichtig");

        var undo = await _undo.UndoAsync();

        Assert.True(undo.Success, undo.Message);
        Assert.Empty(undo.RemovedDirectories);
        Assert.Equal("wichtig", File.ReadAllText(temp.Combine("Staffel", "trash", "eigene-datei.txt")));
    }

    [Fact]
    public async Task Undo_NeverRemovesPreExistingDestinationFolder()
    {
        using var temp = new TempDirectory();
        CreateSeasonScenario(temp);
        await PackSeasonAsync(temp);

        await _undo.UndoAsync();

        // 'Staffel' war vor dem Packen schon da (vom Benutzer gewählt) und ist nach dem Undo leer - bleibt aber erhalten
        Assert.True(Directory.Exists(temp.Combine("Staffel")));
        Assert.Empty(Directory.GetFileSystemEntries(temp.Combine("Staffel")));
    }

    [Fact]
    public async Task RedoAfterUndo_PacksAgain_ThenUndoRestoresOnceMore()
    {
        using var temp = new TempDirectory();
        var before = CreateSeasonScenario(temp);
        await PackSeasonAsync(temp);
        var afterPacking = Tree(temp);

        await _undo.UndoAsync();
        var redo = await _undo.RedoAsync();

        Assert.True(redo.Success, redo.Message);
        // Wieder gepackt; die vom Undo neu angelegten (jetzt leeren) Quellordner werden aufgeräumt
        Assert.Equal(afterPacking, Tree(temp));
        Assert.False(Directory.Exists(temp.Combine("ep1")));

        var secondUndo = await _undo.UndoAsync();

        Assert.True(secondUndo.Success, secondUndo.Message);
        Assert.Equal(before, Tree(temp));
    }

    [Fact]
    public async Task Undo_AfterMoviePacking_RestoresMoviesAndRemovesCreatedMovieFolder()
    {
        using var temp = new TempDirectory();
        var root = temp.Combine("Filme");
        Directory.CreateDirectory(root);
        temp.CreateFile("Filme/Inception (2010).mkv", "film");
        temp.CreateFile("Filme/Inception (2010).srt", "sub");
        var before = Tree(temp);

        var files = (await new FileService(TestAccess.Everything).ScanDirectoryAsync(root)).Files;
        var plan = _packer.PlanMoviePacking(root, files);
        var packed = await _packer.ExecutePackingAsync(plan, deleteEmptySourceFolders: false);
        _undo.RecordOperation("Filme in Einzelordner packen", packed.MovedFiles, packed.CreatedDirectories);

        Assert.True(File.Exists(temp.Combine("Filme", "Inception (2010)", "Inception (2010).mkv")));
        Assert.Equal(new[] { temp.Combine("Filme", "Inception (2010)") }, packed.CreatedDirectories.ToArray());

        var undo = await _undo.UndoAsync();

        Assert.True(undo.Success, undo.Message);
        Assert.Equal(before, Tree(temp));
    }

    [Fact]
    public async Task PartialPackingAfterCancel_CanBeUndoneWithTheRecordedFiles()
    {
        using var temp = new TempDirectory();
        var before = CreateSeasonScenario(temp);
        var plan = _packer.PlanConsolidation([temp.Combine("ep1"), temp.Combine("ep2")], temp.Combine("Staffel"));
        using var cts = new CancellationTokenSource();

        var result = await _packer.ExecutePackingAsync(
            plan, deleteEmptySourceFolders: false, new SyncProgress(() => cts.Cancel()), cts.Token);
        _undo.RecordOperation("Staffelordner packen", result.MovedFiles, result.CreatedDirectories);

        Assert.True(result.WasCancelled);
        Assert.Single(result.MovedFiles);

        var undo = await _undo.UndoAsync();

        Assert.True(undo.Success, undo.Message);
        Assert.Equal(before, Tree(temp));
    }

    private sealed class SyncProgress(Action onReport) : IProgress<int>
    {
        public void Report(int value) => onReport();
    }

    // ---------- GoPro ----------

    [Fact]
    public async Task Undo_AfterGoProRename_RestoresOriginalClipNames()
    {
        using var temp = new TempDirectory();
        temp.CreateFile("GX010001.MP4", "kapitel-1");
        temp.CreateFile("GX020001.MP4", "kapitel-2");
        temp.CreateFile("GX010002.MP4", "clip-2");
        var before = Tree(temp);

        var plan = _goPro.PlanGoProRename(temp.Path, "Dive");
        var renamed = await _goPro.ExecuteGoProRenameAsync(plan);
        _undo.RecordOperation("GoPro-Umbenennung", renamed.RenamedFiles);

        Assert.Equal(3, renamed.RenamedFiles.Count);
        Assert.Equal(new[] { "Dive #1.mp4", "Dive #2.mp4", "Dive #3.mp4" }, Tree(temp));

        var undo = await _undo.UndoAsync();

        Assert.True(undo.Success, undo.Message);
        Assert.Equal(3, undo.RestoredCount);
        Assert.Equal(before, Tree(temp));
        Assert.Equal("kapitel-2", File.ReadAllText(temp.Combine("GX020001.MP4")));
    }

    [Fact]
    public async Task RedoAfterGoProUndo_RenamesAgain()
    {
        using var temp = new TempDirectory();
        temp.CreateFile("GX010001.MP4");
        var plan = _goPro.PlanGoProRename(temp.Path, "Dive");
        var renamed = await _goPro.ExecuteGoProRenameAsync(plan);
        _undo.RecordOperation("GoPro-Umbenennung", renamed.RenamedFiles);

        await _undo.UndoAsync();
        var redo = await _undo.RedoAsync();

        Assert.True(redo.Success, redo.Message);
        Assert.Equal(new[] { "Dive #1.mp4" }, Tree(temp));
    }

    [Fact]
    public async Task GoProRename_OnlyReportsFilesThatWereActuallyRenamed()
    {
        using var temp = new TempDirectory();
        temp.CreateFile("GX010001.MP4");
        temp.CreateFile("GX010002.MP4");
        var plan = _goPro.PlanGoProRename(temp.Path, "Dive");
        // Ziel von Clip 2 ist bereits belegt: File.Move überschreibt nie -> Fehler, aber Clip 1 ist umbenannt
        temp.CreateFile("Dive #2.mp4", "belegt");

        var result = await _goPro.ExecuteGoProRenameAsync(plan);

        Assert.Equal(1, result.SuccessCount);
        Assert.Single(result.Errors);
        var renamed = Assert.Single(result.RenamedFiles);
        Assert.EndsWith("GX010001.MP4", renamed.OldPath);
        Assert.EndsWith("Dive #1.mp4", renamed.NewPath);
    }

    // ---------- Serien-Umbenennung (Season-Ordner) ----------

    private async Task<RenameExecutionResult> RenameIntoSeasonFolderAsync(TempDirectory temp)
    {
        var files = new[] { "a.mkv", "b.mkv" }
            .Select(name => new MediaFile
            {
                FullPath = temp.Combine(name),
                FileName = name,
                DirectoryPath = temp.Path,
                Extension = ".mkv"
            })
            .ToList();
        var episodes = new List<Episode>
        {
            new() { EpisodeNumber = 1, Title = "Eins" },
            new() { EpisodeNumber = 2, Title = "Zwei" }
        };
        var profile = new SeriesProfile { SeriesName = "Show", SeasonNumber = 1, CreateSeasonFolders = true };

        var result = await _renamer.ExecuteRenamesAsync(_renamer.GeneratePreview(EpisodeMatcher.AssignInOrder(files, episodes), profile));
        _undo.RecordOperation("Umbenennung", result.SuccessfulRenames, result.CreatedDirectories);
        return result;
    }

    [Fact]
    public async Task Undo_AfterRenameIntoNewSeasonFolder_RemovesTheSeasonFolderItCreated()
    {
        using var temp = new TempDirectory();
        temp.CreateFile("a.mkv", "a");
        temp.CreateFile("b.mkv", "b");
        var before = Tree(temp);

        var result = await RenameIntoSeasonFolderAsync(temp);

        Assert.Equal(new[] { temp.Combine("Season 01") }, result.CreatedDirectories.ToArray());
        Assert.True(File.Exists(temp.Combine("Season 01", "Show S01E01 Eins.mkv")));

        var undo = await _undo.UndoAsync();

        Assert.True(undo.Success, undo.Message);
        Assert.Equal(before, Tree(temp));
    }

    [Fact]
    public async Task Undo_AfterRenameIntoExistingSeasonFolder_KeepsTheFolder()
    {
        using var temp = new TempDirectory();
        temp.CreateFile("a.mkv", "a");
        temp.CreateFile("b.mkv", "b");
        Directory.CreateDirectory(temp.Combine("Season 01"));
        var before = Tree(temp);

        var result = await RenameIntoSeasonFolderAsync(temp);

        Assert.Empty(result.CreatedDirectories);

        var undo = await _undo.UndoAsync();

        Assert.True(undo.Success, undo.Message);
        Assert.Empty(undo.RemovedDirectories);
        Assert.Equal(before, Tree(temp));
    }

    // ---------- Hilfsfunktion CreateDirectoryTracked ----------

    [Fact]
    public void CreateDirectoryTracked_ReportsOnlyNewlyCreatedDirectoriesOutermostFirst()
    {
        using var temp = new TempDirectory();
        Directory.CreateDirectory(temp.Combine("a"));
        var created = new List<string>();

        TestAccess.Operations.CreateDirectoryTracked(temp.Combine("a", "b", "c"), created);

        Assert.Equal(new[] { temp.Combine("a", "b"), temp.Combine("a", "b", "c") }, created.ToArray());
        Assert.True(Directory.Exists(temp.Combine("a", "b", "c")));
    }

    [Fact]
    public void CreateDirectoryTracked_ExistingDirectory_ReportsNothing()
    {
        using var temp = new TempDirectory();
        Directory.CreateDirectory(temp.Combine("vorhanden"));
        var created = new List<string>();

        TestAccess.Operations.CreateDirectoryTracked(temp.Combine("vorhanden"), created);

        Assert.Empty(created);
    }

    // ---------- UndoService allgemein ----------

    [Fact]
    public async Task Undo_RecordedWithoutCreatedDirectories_DoesNotDeleteAnyDirectory()
    {
        using var temp = new TempDirectory();
        temp.CreateFile("neu/datei.mkv", "x");
        _undo.RecordOperation("Ohne Ordnerliste", [(temp.Combine("alt.mkv"), temp.Combine("neu", "datei.mkv"))]);

        var undo = await _undo.UndoAsync();

        Assert.True(undo.Success, undo.Message);
        Assert.Empty(undo.RemovedDirectories);
        Assert.True(Directory.Exists(temp.Combine("neu")));
        Assert.True(File.Exists(temp.Combine("alt.mkv")));
    }
}
