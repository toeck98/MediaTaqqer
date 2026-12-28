using MediaTaqqer.Core.FileSystem;
using MediaTaqqer.Core.Media;
using MediaTaqqer.Library.History;
using MediaTaqqer.Library.MediaTools;

namespace MediaTaqqer.Library.Tests;

public sealed class OperationHistoryTests : IDisposable
{
    private readonly TempDirectory _temp = new();
    private readonly HistoryFixture _fixture;

    public OperationHistoryTests() => _fixture = new HistoryFixture(_temp.Path);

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

    /// <summary>Bricht ab, sobald die ersten Bytes unterwegs sind.</summary>
    private sealed class CancelOnFirstReport(CancellationTokenSource source) : IProgress<int>
    {
        public List<int> Values { get; } = [];

        public void Report(int value)
        {
            Values.Add(value);
            source.Cancel();
        }
    }

    private const string Content = "Inhalt der Datei";
    private string Inbox => _temp.Combine("eingang", "a.mkv");
    private string Library => _temp.Combine("platte", "A.mkv");

    /// <summary>„eingang“ und „platte“ liegen auf verschiedenen Laufwerken.</summary>
    private void UseTwoDisks(long? freeBytes = FakeDisks.Plenty)
    {
        _fixture.Disks.Add(_temp.Combine("eingang"), freeBytes).Add(_temp.Combine("platte"));
        Directory.CreateDirectory(_temp.Combine("eingang"));
        Directory.CreateDirectory(_temp.Combine("platte"));
    }

    private async Task TransferAsync()
    {
        _temp.CreateFile("eingang/a.mkv", Content);
        using var recording = _fixture.History.Begin("Einsortieren");
        await TestAccess.TransferOn(_fixture.Disks).TransferAsync(Inbox, Library, TransferMode.Move, recording);
    }

    private List<string> AllFiles() => Directory.GetFiles(_temp.Path, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal).ToList();
    private List<string> Files() => AllFiles().Where(f => !f.Contains(RecycleBin.FolderName)).ToList();
    private List<string> Discarded() => AllFiles().Where(f => f.Contains(RecycleBin.FolderName) && !f.EndsWith(".ignore")).ToList();

    [Fact]
    public async Task UndoAcrossDisks_KeepsTheFileTimeAndReportsBytes()
    {
        UseTwoDisks();
        await TransferAsync();
        File.SetLastWriteTimeUtc(Library, new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc));

        var progress = new List<int>();
        var result = await _fixture.History.UndoAsync(_fixture.History.LatestUndoable!.Id, new ListProgress(progress));

        Assert.True(result.Success, result.Message);
        Assert.Equal([Inbox], Files());
        Assert.Equal((Content, 2020), (File.ReadAllText(Inbox), File.GetLastWriteTimeUtc(Inbox).Year));
        Assert.Equal(100, progress[^1]);
        Assert.Equal(progress.Order(), progress);
    }

    private sealed class ListProgress(List<int> values) : IProgress<int>
    {
        public void Report(int value) => values.Add(value);
    }

    [Fact]
    public async Task CancellingUndoWithinAFile_KeepsItAndCanBeContinued()
    {
        UseTwoDisks();
        await TransferAsync();
        // Größer als der Puffer, damit nach der ersten Meldung noch etwas fehlt
        File.WriteAllText(Library, new string('x', 3_000_000));
        var id = _fixture.History.LatestUndoable!.Id;
        using var cancellation = new CancellationTokenSource();

        var cancelled = await _fixture.History.UndoAsync(id, new CancelOnFirstReport(cancellation), cancellation.Token);

        Assert.Equal(0, cancelled.RestoredCount);
        Assert.Contains("abgebrochen", cancelled.Message);
        Assert.Equal([Library], Files());
        Assert.Equal(OperationStepStatus.Done, Assert.Single(_fixture.History.GetSteps(id)).Status);

        Assert.True((await _fixture.History.UndoAsync(id)).Success);
        Assert.Equal([Inbox], Files());
    }

    [Fact]
    public async Task UndoWithoutSpaceOnTheOldDisk_ChangesNothing()
    {
        UseTwoDisks(freeBytes: 1000);
        await TransferAsync();

        var result = await _fixture.UndoLatestAsync();

        Assert.False(result.Success);
        Assert.Contains("Speicherplatz", result.Message);
        Assert.Equal([Library], Files());
        Assert.NotNull(_fixture.History.LatestUndoable);
    }

    [Theory]
    [InlineData("vor der Kopie", true, false, false)]
    [InlineData("während der Kopie", true, true, false)]
    [InlineData("nach der Kopie", true, false, true)]
    [InlineData("nach dem Löschen der Quelle", false, false, true)]
    public async Task CrashWhileMovingAcrossDisks_IsFullyUndone(string moment, bool hasSource, bool hasPart, bool hasTarget)
    {
        UseTwoDisks();
        var recording = _fixture.History.Begin(moment);
        recording.Begin(new FileChange(ChangeKind.MoveFile, Inbox, Library));
        if (hasSource) _temp.CreateFile("eingang/a.mkv", Content);
        if (hasPart) _temp.CreateFile($"platte/A.mkv{FileTransfer.PartSuffix}", Content[..5]);
        if (hasTarget) _temp.CreateFile("platte/A.mkv", Content);

        _fixture.Restart();
        var result = await _fixture.UndoLatestAsync();

        Assert.True(result.Success, result.Message);
        Assert.Equal([Inbox], Files());
        Assert.Equal(Content, File.ReadAllText(Inbox));
        // Die überzählige Kopie ist nicht endgültig weg
        Assert.Equal(hasSource && hasTarget ? 1 : 0, Discarded().Count);
        Assert.All(Discarded(), f => Assert.StartsWith(_temp.Combine("platte"), f));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task CrashWhileUndoing_CanBeContinued(bool isCopyComplete)
    {
        UseTwoDisks();
        _temp.CreateFile("platte/A.mkv", Content);
        // Der Vorgang selbst ist beendet, beim Zurücknehmen wurde sein Schritt wieder geöffnet
        using (var recording = _fixture.History.Begin("Einsortieren")) recording.Begin(new FileChange(ChangeKind.MoveFile, Inbox, Library));
        _temp.CreateFile(isCopyComplete ? "eingang/a.mkv" : $"eingang/a.mkv{FileTransfer.PartSuffix}", isCopyComplete ? Content : Content[..5]);

        _fixture.Restart();
        Assert.Equal(isCopyComplete ? 0 : 1, _fixture.History.RemovePartialCopies());
        var result = await _fixture.UndoLatestAsync();

        Assert.True(result.Success, result.Message);
        Assert.Equal([Inbox], Files());
        Assert.Equal(Content, File.ReadAllText(Inbox));
    }

    [Fact]
    public async Task InterruptedStep_NeverTakesAForeignFile()
    {
        // Innerhalb eines Laufwerks entsteht nie eine Kopie, die zweite Datei gehört also jemand anderem
        _temp.CreateFile("a.mkv", Content);
        _temp.CreateFile("b.mkv", Content);
        _fixture.History.Begin("Umbenennen").Begin(new FileChange(ChangeKind.MoveFile, _temp.Combine("a.mkv"), _temp.Combine("b.mkv")));
        _fixture.Restart();

        Assert.False((await _fixture.UndoLatestAsync()).Success);
        Assert.Equal(2, Files().Count);
    }

    [Fact]
    public void LeftoverOfACrash_IsRemovedWithoutUndo()
    {
        UseTwoDisks();
        _temp.CreateFile("eingang/a.mkv", Content);
        var part = _temp.CreateFile($"platte/A.mkv{FileTransfer.PartSuffix}", Content[..5]);
        var foreign = _temp.CreateFile($"platte/B.mkv{FileTransfer.PartSuffix}");
        _fixture.History.Begin("Einsortieren").Begin(new FileChange(ChangeKind.MoveFile, Inbox, Library));
        Assert.Equal(0, _fixture.History.RemovePartialCopies()); // läuft noch

        _fixture.Restart();

        Assert.Equal(1, _fixture.History.RemovePartialCopies());
        Assert.False(File.Exists(part));
        Assert.True(File.Exists(foreign));
    }

    [Fact]
    public async Task LeftoverAfterAnEarlierReplacement_IsRemovedToo()
    {
        UseTwoDisks();
        var part = Library + FileTransfer.PartSuffix;
        _temp.CreateFile("eingang/a.mkv", Content);
        using (var recording = _fixture.History.Begin("Ersetzen"))
        {
            await TestAccess.TransferOn(_fixture.Disks).TransferAsync(Inbox, part, TransferMode.Move, recording);
            TestAccess.Operations.MoveFile(part, _temp.Combine("platte", "B.mkv"), recording);
        }

        _temp.CreateFile("eingang/a.mkv", Content);
        File.WriteAllText(part, Content[..5]);
        _fixture.History.Begin("Einsortieren").Begin(new FileChange(ChangeKind.MoveFile, Inbox, Library));
        _fixture.Restart();

        Assert.Equal(1, _fixture.History.RemovePartialCopies());
        Assert.False(File.Exists(part));
    }

    /// <summary>
    /// Beim Ersetzen liegt die fertige neue Datei unter dem Zwischennamen, und ihre Quelle ist schon gelöscht. Wer hier nach
    /// der Endung aufräumt, vernichtet die einzige Kopie.
    /// </summary>
    [Fact]
    public async Task ParkedCompleteFile_IsNeverRemoved()
    {
        UseTwoDisks();
        var parked = Library + FileTransfer.PartSuffix;
        _temp.CreateFile("eingang/a.mkv", Content);
        _temp.CreateFile("platte/A.mkv", "alt");
        var recording = _fixture.History.Begin("Ersetzen");
        await TestAccess.TransferOn(_fixture.Disks).TransferAsync(Inbox, parked, TransferMode.Move, recording);
        Directory.CreateDirectory(_temp.Combine("platte", RecycleBin.FolderName));
        TestAccess.Operations.MoveFile(Library, _temp.Combine("platte", RecycleBin.FolderName, "A.mkv"), recording);
        recording.Begin(new FileChange(ChangeKind.MoveFile, parked, Library)); // Absturz genau hier

        // Ein zweiter Absturz auf dem Weg zum selben Ziel, dessen Quelle noch da ist
        var second = _temp.CreateFile("eingang/b.mkv", "andere Fassung");
        _fixture.History.Begin("Einsortieren").Begin(new FileChange(ChangeKind.MoveFile, second, Library));

        _fixture.Restart();
        Assert.Equal(0, _fixture.History.RemovePartialCopies());
        Assert.Equal(Content, File.ReadAllText(parked));

        Assert.True((await _fixture.UndoLatestAsync()).Success); // der zweite
        Assert.Equal(Content, File.ReadAllText(parked));
        var result = await _fixture.UndoLatestAsync();
        Assert.True(result.Success, result.Message);
        Assert.Equal([Inbox, second, Library], Files());
        Assert.Equal((Content, "alt"), (File.ReadAllText(Inbox), File.ReadAllText(Library)));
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
