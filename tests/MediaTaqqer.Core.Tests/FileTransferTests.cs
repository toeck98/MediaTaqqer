using MediaTaqqer.Core.FileSystem;

namespace MediaTaqqer.Core.Tests;

public sealed class FileTransferTests : IDisposable
{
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

    /// <summary>Scheitert mitten in der Datei, wie eine volle Platte.</summary>
    private sealed class FailOnFirstReport : IProgress<long>
    {
        public void Report(long value) => throw new IOException("Kein Platz mehr");
    }

    private readonly TempDirectory _temp = new();
    private readonly FileTransfer _transfer;
    private readonly Journal _journal = new();
    private readonly string _source;
    private readonly string _far;

    public FileTransferTests()
    {
        _transfer = new FileTransfer(TestAccess.Everything, TestAccess.Operations, new FakeDisks().Add(_temp.Combine("nas")));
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

    [Theory]
    [InlineData(TransferMode.Move)]
    [InlineData(TransferMode.Copy)]
    public async Task CopiedFile_KeepsItsPermissions(TransferMode mode)
    {
        if (OperatingSystem.IsWindows()) return;

        const UnixFileMode permissions = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead | UnixFileMode.GroupWrite;
        File.SetUnixFileMode(_source, permissions);
        var link = _temp.Combine("verknüpft.mkv");
        File.CreateSymbolicLink(link, _source);

        await _transfer.TransferAsync(link, _temp.Combine("nas", "Link.mkv"), TransferMode.Copy);
        await _transfer.TransferAsync(_source, _far, mode);

        Assert.Equal(permissions, File.GetUnixFileMode(_far));
        Assert.Equal(permissions, File.GetUnixFileMode(_temp.Combine("nas", "Link.mkv")));
    }

    [Fact]
    public async Task FullDisk_LeavesNothingBehind()
    {
        await Assert.ThrowsAsync<IOException>(() => _transfer.TransferAsync(_source, _far, TransferMode.Move, _journal, new FailOnFirstReport()));

        Assert.Equal(3_000_000, new FileInfo(_source).Length);
        Assert.Empty(Directory.GetFiles(_temp.Combine("nas")));
        Assert.Equal(["MoveFile begonnen", "verworfen"], _journal.Entries);
    }

    /// <summary>Nach einem Absturz beim Ersetzen kann unter dem Zwischennamen die einzige Kopie einer Datei liegen.</summary>
    [Fact]
    public async Task OccupiedPartName_IsNeverOverwritten()
    {
        var parked = _temp.CreateFile($"nas/Film.mkv{FileTransfer.PartSuffix}", "einzige Kopie");

        await _transfer.TransferAsync(_source, _far, TransferMode.Move);

        Assert.Equal("einzige Kopie", File.ReadAllText(parked));
        Assert.Equal(2, Directory.GetFiles(_temp.Combine("nas")).Length);
    }

    [Fact]
    public void PartialCopy_IsOnlyRemovedWhileTheSourceExists()
    {
        var part = _temp.CreateFile($"nas/Film.mkv{FileTransfer.PartSuffix}");

        Assert.False(_transfer.RemovePartialCopy(_temp.Combine("fehlt.mkv"), _far));
        Assert.False(_transfer.RemovePartialCopy(part, _far));
        using (new FileStream(part, FileMode.Open, FileAccess.Write, FileShare.None))
        {
            Assert.Throws<IOException>(() => _transfer.RemovePartialCopy(_source, _far));
        }

        Assert.True(File.Exists(part));
        Assert.True(_transfer.RemovePartialCopy(_source, _far));
        Assert.False(File.Exists(part));
        Assert.False(_transfer.RemovePartialCopy(_source, _far));
    }

    /// <summary>Zwischen zwei echten Dateisystemen, sofern es sie gibt.</summary>
    [Fact]
    public async Task RealFileSystems_AreCrossedInBothDirections()
    {
        const string memory = "/dev/shm";
        var disks = new DiskSpace();
        if (!OperatingSystem.IsLinux() || !Directory.Exists(memory) || disks.IsSameVolume(memory, _temp.Path)) return;

        var transfer = new FileTransfer(TestAccess.Everything, TestAccess.Operations, disks);
        var folder = Directory.CreateDirectory(Path.Combine(memory, "MediaTaqqer_Test_" + Guid.NewGuid().ToString("N"))).FullName;
        try
        {
            var target = Path.Combine(folder, "Film.mkv");
            await transfer.TransferAsync(_source, target, TransferMode.Move);
            Assert.False(File.Exists(_source));
            Assert.Equal((3_000_000, 2020), (new FileInfo(target).Length, File.GetLastWriteTimeUtc(target).Year));

            await transfer.RevertAsync(_source, target, TransferMode.Move);
            Assert.Equal(3_000_000, new FileInfo(_source).Length);
            Assert.Empty(Directory.GetFiles(folder));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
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
