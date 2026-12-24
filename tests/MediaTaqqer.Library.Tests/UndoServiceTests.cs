using MediaTaqqer.Library.History;
using Xunit;

namespace MediaTaqqer.Library.Tests;

public class UndoServiceTests : IDisposable
{
    private readonly UndoService _service = new(TestAccess.Operations);
    private readonly string _tempDir;

    public UndoServiceTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "MediaTaqqer_Undo_Tests_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDir);
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
        {
            try { Directory.Delete(_tempDir, recursive: true); } catch { }
        }
    }

    [Fact]
    public void RecordOperation_PushesToUndoStackAndEnablesUndo()
    {
        Assert.False(_service.CanUndo);

        _service.RecordOperation("Test Op", [(@"C:\old.mkv", @"C:\new.mkv")]);

        Assert.True(_service.CanUndo);
        Assert.False(_service.CanRedo);
        Assert.Equal("Test Op", _service.NextUndoDescription);
    }

    [Fact]
    public async Task UndoAsync_RestoresFilesToOriginalLocation()
    {
        var originalPath = Path.Combine(_tempDir, "Original.mkv");
        var renamedPath = Path.Combine(_tempDir, "Renamed.mkv");

        await File.WriteAllTextAsync(renamedPath, "dummy video content");

        _service.RecordOperation("Rename test", [(originalPath, renamedPath)]);

        var result = await _service.UndoAsync();

        Assert.True(result.Success);
        Assert.Equal(1, result.RestoredCount);
        Assert.True(File.Exists(originalPath));
        Assert.False(File.Exists(renamedPath));

        Assert.False(_service.CanUndo);
        Assert.True(_service.CanRedo);
    }

    [Fact]
    public async Task RedoAsync_ReappliesOperation()
    {
        var originalPath = Path.Combine(_tempDir, "Original2.mkv");
        var renamedPath = Path.Combine(_tempDir, "Renamed2.mkv");

        await File.WriteAllTextAsync(renamedPath, "dummy video content");

        _service.RecordOperation("Rename test 2", [(originalPath, renamedPath)]);

        await _service.UndoAsync();
        Assert.True(File.Exists(originalPath));

        var redoResult = await _service.RedoAsync();

        Assert.True(redoResult.Success);
        Assert.Equal(1, redoResult.RestoredCount);
        Assert.True(File.Exists(renamedPath));
        Assert.False(File.Exists(originalPath));

        Assert.True(_service.CanUndo);
        Assert.False(_service.CanRedo);
    }
}

