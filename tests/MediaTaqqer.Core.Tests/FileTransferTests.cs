using MediaTaqqer.Core.FileSystem;

namespace MediaTaqqer.Core.Tests;

public sealed class FileTransferTests : IDisposable
{
    /// <summary>Tut so, als wäre der Ordner „nas“ ein eigenes Laufwerk.</summary>
    private sealed class TwoVolumes(string root) : DiskSpace
    {
        protected override IReadOnlyList<string> GetMounts() => [Path.GetPathRoot(root)!, Path.Combine(root, "nas")];
    }

    private sealed class Journal : IChangeJournal
    {
        public List<string> Entries { get; } = [];
        public long Begin(FileChange change) { Entries.Add($"{change.Kind} begonnen"); return Entries.Count; }
        public void Complete(long changeId) => Entries.Add("fertig");
        public void Discard(long changeId) => Entries.Add("verworfen");
    }

    /// <summary>Bricht ab, sobald die ersten Bytes geschrieben sind.</summary>
    private sealed class CancelOnFirstReport(CancellationTokenSource source) : IProgress<long>
    {
        public void Report(long value) => source.Cancel();
    }

    private readonly TempDirectory _temp = new();
    private readonly FileTransfer _transfer;
    private readonly Journal _journal = new();
    private readonly string _source;
    private readonly string _far;

    public FileTransferTests()
    {
        _transfer = new FileTransfer(TestAccess.Everything, TestAccess.Operations, new TwoVolumes(_temp.Path));
        _source = _temp.CreateFile("film.mkv", new string('x', 3_000_000));
        File.SetLastWriteTimeUtc(_source, new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc));
        Directory.CreateDirectory(_temp.Combine("nas"));
        _far = _temp.Combine("nas", "Film.mkv");
    }

    public void Dispose() => _temp.Dispose();

    [Fact]
    public async Task MoveAcrossVolumes_CopiesThenRemovesTheSource()
    {
        await _transfer.TransferAsync(_source, _far, TransferMode.Move, _journal);

        Assert.False(File.Exists(_source));
        Assert.Equal(3_000_000, new FileInfo(_far).Length);
        Assert.Equal(2020, File.GetLastWriteTimeUtc(_far).Year);
        Assert.Single(Directory.GetFiles(_temp.Combine("nas")));
        Assert.Equal(["MoveFile begonnen", "fertig"], _journal.Entries);
    }

    [Fact]
    public async Task Copy_KeepsTheSource()
    {
        await _transfer.TransferAsync(_source, _far, TransferMode.Copy, _journal);

        Assert.True(File.Exists(_source));
        Assert.True(File.Exists(_far));
        Assert.Equal(["CopyFile begonnen", "fertig"], _journal.Entries);
    }

    [Fact]
    public async Task Hardlink_SharesTheData()
    {
        var target = _temp.Combine("link.mkv");
        await _transfer.TransferAsync(_source, target, TransferMode.Hardlink);

        File.AppendAllText(_source, "y");
        Assert.Equal(3_000_001, new FileInfo(target).Length);
    }

    [Theory]
    [InlineData(TransferMode.Move)]
    [InlineData(TransferMode.Copy)]
    [InlineData(TransferMode.Hardlink)]
    public async Task ExistingTarget_IsNeverOverwritten(TransferMode mode)
    {
        File.WriteAllText(_far, "alt");

        await Assert.ThrowsAsync<IOException>(() => _transfer.TransferAsync(_source, _far, mode, _journal));

        Assert.Equal("alt", File.ReadAllText(_far));
        Assert.True(File.Exists(_source));
        Assert.Empty(_journal.Entries);
    }

    [Fact]
    public async Task CancellingACopy_LeavesNothingBehind()
    {
        using var cancellation = new CancellationTokenSource();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            _transfer.TransferAsync(_source, _far, TransferMode.Move, _journal, new CancelOnFirstReport(cancellation), cancellation.Token));

        Assert.True(File.Exists(_source));
        Assert.Empty(Directory.GetFiles(_temp.Combine("nas")));
        Assert.Equal(["MoveFile begonnen", "verworfen"], _journal.Entries);
    }

    [Theory]
    [InlineData(TransferMode.Move)]
    [InlineData(TransferMode.Copy)]
    public async Task Revert_RestoresTheStart(TransferMode mode)
    {
        await _transfer.TransferAsync(_source, _far, mode);
        await _transfer.RevertAsync(_source, _far, mode);

        Assert.Equal(3_000_000, new FileInfo(_source).Length);
        Assert.False(File.Exists(_far));
    }
}
