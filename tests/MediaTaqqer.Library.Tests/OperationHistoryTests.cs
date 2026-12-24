using MediaTaqqer.Core.FileSystem;
using MediaTaqqer.Core.Media;
using MediaTaqqer.Library.History;
using MediaTaqqer.Library.MediaTools;

namespace MediaTaqqer.Library.Tests;

public sealed class OperationHistoryTests : IDisposable
{
    private readonly HistoryFixture _fixture = new();
    private readonly TempDirectory _temp = new();

    public void Dispose()
    {
        _fixture.Dispose();
        _temp.Dispose();
    }

    private void Move(string from, string to, string description = "Umbenennen")
    {
        using var recording = _fixture.History.Begin(description);
        TestAccess.Operations.MoveFile(_temp.Combine(from), _temp.Combine(to), recording);
    }

    [Fact]
    public async Task Undo_WorksAfterRestart()
    {
        _temp.CreateFile("alt.mkv", "inhalt");
        Move("alt.mkv", "neu.mkv");

        _fixture.Restart();
        var latest = _fixture.History.LatestUndoable;
        Assert.Equal(("Umbenennen", 1, OperationStatus.Completed), (latest!.Description, latest.FileCount, latest.Status));

        var result = await _fixture.UndoLatestAsync();

        Assert.True(result.Success, result.Message);
        Assert.Equal("inhalt", File.ReadAllText(_temp.Combine("alt.mkv")));
        Assert.False(File.Exists(_temp.Combine("neu.mkv")));
        Assert.Null(_fixture.History.LatestUndoable);
        Assert.Equal(OperationStatus.Undone, Assert.Single(_fixture.History.GetOperations()).Status);
    }

    [Fact]
    public async Task CrashBetweenAnnouncementAndMove_IsInterruptedAndUndoable()
    {
        _temp.CreateFile("a.mkv");
        _temp.CreateFile("b.mkv");
        // Ohne Dispose, wie bei einem Absturz: Datei a ist verschoben, b nur angekündigt
        var recording = _fixture.History.Begin("Umbenennen");
        TestAccess.Operations.MoveFile(_temp.Combine("a.mkv"), _temp.Combine("a2.mkv"), recording);
        recording.Begin(new FileChange(ChangeKind.MoveFile, _temp.Combine("b.mkv"), _temp.Combine("b2.mkv")));

        _fixture.Restart();
        Assert.Equal(OperationStatus.Interrupted, _fixture.History.LatestUndoable!.Status);

        var result = await _fixture.UndoLatestAsync();

        Assert.True(result.Success, result.Message);
        Assert.True(File.Exists(_temp.Combine("a.mkv")));
        Assert.True(File.Exists(_temp.Combine("b.mkv")));
    }

    [Fact]
    public void OperationWithoutChanges_DoesNotAppear()
    {
        using (_fixture.History.Begin("Nichts"))
        {
        }

        Assert.Empty(_fixture.History.GetOperations());
        Assert.Null(_fixture.History.LatestUndoable);
    }

    [Fact]
    public void FailedMove_LeavesNoStep()
    {
        _temp.CreateFile("a.mkv");
        _temp.CreateFile("belegt.mkv");

        Assert.Throws<IOException>(() => Move("a.mkv", "belegt.mkv"));

        Assert.Empty(_fixture.History.GetOperations());
    }

    [Fact]
    public async Task Undo_IsRefusedWhileALaterOperationTouchesTheSameFile()
    {
        _temp.CreateFile("a.mkv");
        Move("a.mkv", "b.mkv", "Erster");
        Move("b.mkv", "c.mkv", "Zweiter");
        var first = _fixture.History.GetOperations().Single(o => o.Description == "Erster");

        var refused = await _fixture.History.UndoAsync(first.Id);

        Assert.False(refused.Success);
        Assert.Contains("Zweiter", refused.Message);
        Assert.True(File.Exists(_temp.Combine("c.mkv")));

        Assert.True((await _fixture.UndoLatestAsync()).Success);
        Assert.True((await _fixture.UndoLatestAsync()).Success);
        Assert.True(File.Exists(_temp.Combine("a.mkv")));
    }

    [Fact]
    public async Task Undo_NeverOverwrites_AndCanBeRetried()
    {
        _temp.CreateFile("a.mkv", "original");
        Move("a.mkv", "b.mkv");
        _temp.CreateFile("a.mkv", "fremd");
        var id = _fixture.History.LatestUndoable!.Id;

        var blocked = await _fixture.History.UndoAsync(id);

        Assert.False(blocked.Success);
        Assert.Contains("Am alten Ort", blocked.Message);
        Assert.Equal("fremd", File.ReadAllText(_temp.Combine("a.mkv")));
        Assert.Equal(OperationStatus.PartlyUndone, Assert.Single(_fixture.History.GetOperations()).Status);
        Assert.NotNull(Assert.Single(_fixture.History.GetSteps(id)).Error);

        File.Delete(_temp.Combine("a.mkv"));
        Assert.True((await _fixture.History.UndoAsync(id)).Success);
        Assert.Equal("original", File.ReadAllText(_temp.Combine("a.mkv")));
    }

    [Fact]
    public async Task Undo_OfAMissingFile_ReportsItAndRestoresTheRest()
    {
        _temp.CreateFile("a.mkv");
        _temp.CreateFile("b.mkv");
        using (var recording = _fixture.History.Begin("Umbenennen"))
        {
            TestAccess.Operations.MoveFile(_temp.Combine("a.mkv"), _temp.Combine("a2.mkv"), recording);
            TestAccess.Operations.MoveFile(_temp.Combine("b.mkv"), _temp.Combine("b2.mkv"), recording);
        }

        File.Delete(_temp.Combine("a2.mkv"));

        var result = await _fixture.UndoLatestAsync();

        Assert.False(result.Success);
        Assert.Equal(1, result.RestoredCount);
        Assert.True(File.Exists(_temp.Combine("b.mkv")));
    }

    [Fact]
    public void GetNetChanges_JoinsDetoursThroughTempNames()
    {
        var net = OperationHistory.GetNetChanges(
        [
            new FileChange(ChangeKind.CreateDirectory, "/d", "/d"),
            new FileChange(ChangeKind.MoveFile, "/a", "/a.tmp"),
            new FileChange(ChangeKind.MoveFile, "/b", "/b.tmp"),
            new FileChange(ChangeKind.MoveFile, "/a.tmp", "/b"),
            new FileChange(ChangeKind.MoveFile, "/b.tmp", "/a")
        ]);

        Assert.Equal([("/a", "/b"), ("/b", "/a")], net.Select(c => (c.OldPath, c.NewPath)));
    }

    [Fact]
    public async Task TrackEdits_AreUndoneWithTheOldValues()
    {
        var file = _temp.CreateFile("film.mkv");
        _fixture.Runner.Handler = (_, arguments) => arguments.Contains("-J")
            ? new ProcessResult(0, """
                {"tracks":[{"id":1,"type":"audio","properties":{"uid":42,"language":"ger","language_ietf":"de-AT","default_track":false,"forced_track":false}}]}
                """, "")
            : new ProcessResult(0, "", "");

        using (var recording = _fixture.History.Begin("Spuren"))
        {
            await _fixture.MkvTool.ApplyBatchEditsAsync(file,
            [
                new TrackEdit { TrackId = 1, TrackUid = 42, Property = "language", Value = "eng" },
                new TrackEdit { TrackId = 1, TrackUid = 42, Property = "name", Value = "Deutsch" },
                new TrackEdit { TrackId = 1, TrackUid = 42, Property = "flag-default", Value = "1" },
                new TrackEdit { TrackId = 1, TrackUid = 42, Property = "flag-forced", Value = "0" }
            ], journal: recording);
        }

        var result = await _fixture.UndoLatestAsync();

        Assert.True(result.Success, result.Message);
        Assert.Equal(1, result.RestoredCount);
        Assert.Equal(
            [file, "--edit", "track:=42", "--set", "language=de-AT", "--delete", "name", "--set", "flag-default=0"],
            _fixture.Runner.Calls[^1].Arguments);
    }

    [Fact]
    public async Task TrackEditsWithoutEffect_RunNothing()
    {
        var file = _temp.CreateFile("film.mkv");
        _fixture.Runner.Handler = (_, _) => new ProcessResult(0, """{"tracks":[{"id":0,"type":"audio","properties":{"uid":7,"language":"ger","default_track":true}}]}""", "");

        using (var recording = _fixture.History.Begin("Spuren"))
        {
            await _fixture.MkvTool.ApplyBatchEditsAsync(
                file, [new TrackEdit { TrackId = 0, TrackUid = 7, Property = "flag-default", Value = "1" }], journal: recording);
        }

        Assert.Empty(_fixture.History.GetOperations());
        Assert.Single(_fixture.Runner.Calls);
    }
}
