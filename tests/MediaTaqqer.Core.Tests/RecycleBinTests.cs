using MediaTaqqer.Core.FileSystem;

namespace MediaTaqqer.Core.Tests;

public sealed class RecycleBinTests : IDisposable
{
    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = now;
        public override DateTimeOffset GetUtcNow() => Now;
        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
    }

    private readonly TempDirectory _temp = new();
    private readonly FixedTime _time = new(new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero));
    private readonly RecycleBin _bin;

    public RecycleBinTests() => _bin = TestAccess.RecycleBinIn(_temp.Path, _time);

    public void Dispose() => _temp.Dispose();

    [Fact]
    public void Discard_KeepsThePathAndNumbersDuplicates()
    {
        var file = _temp.CreateFile("Serien/Dark/bild.jpg", "eins");
        var first = _bin.Discard(file);
        _temp.CreateFile("Serien/Dark/bild.jpg", "zwei");
        var second = _bin.Discard(file);

        Assert.Equal(_temp.Combine(RecycleBin.FolderName, "2026-12-01", "Serien", "Dark", "bild.jpg"), first);
        Assert.Equal(_temp.Combine(RecycleBin.FolderName, "2026-12-01", "Serien", "Dark", "bild (2).jpg"), second);
        Assert.Equal(("eins", "zwei"), (File.ReadAllText(first), File.ReadAllText(second)));
        Assert.False(File.Exists(file));
        Assert.True(File.Exists(_temp.Combine(RecycleBin.FolderName, ".ignore")));
        Assert.Equal((2, 8L), (Assert.Single(_bin.GetContents()).FileCount, _bin.GetContents()[0].Bytes));
    }

    [Fact]
    public void Purge_CountsFromTheDayOfDeletionNotTheFileDate()
    {
        var old = _temp.CreateFile("uralt.mkv");
        File.SetLastWriteTimeUtc(old, new DateTime(2001, 1, 1, 0, 0, 0, DateTimeKind.Utc));
        var discarded = _bin.Discard(old);

        _time.Now = _time.Now.AddDays(30);
        Assert.Equal(0, _bin.Purge(30));
        Assert.True(File.Exists(discarded));

        _time.Now = _time.Now.AddDays(1);
        Assert.Equal(1, _bin.Purge(30));
        Assert.False(File.Exists(discarded));
    }

    [Fact]
    public void Empty_TouchesOnlyItsOwnDayFolders()
    {
        _bin.Discard(_temp.CreateFile("a.txt"));
        var foreign = _temp.CreateFile($"{RecycleBin.FolderName}/eigenes/b.txt");
        var media = _temp.CreateFile("film.mkv");

        Assert.Equal(1, _bin.Empty());

        Assert.True(File.Exists(foreign));
        Assert.True(File.Exists(media));
        Assert.Empty(_bin.GetContents());
    }

    [Fact]
    public void Discard_OutsideTheRootsOrReadOnly_IsRefused()
    {
        var policy = new FileAccessPolicy();
        policy.SetRoots([new FileRootSettings { Name = "Nur lesen", Path = _temp.Combine("ro"), ReadOnly = true }]);
        var bin = new RecycleBin(policy, new FileOperations(policy));
        var readOnly = _temp.CreateFile("ro/a.txt");
        var outside = _temp.CreateFile("b.txt");

        Assert.Throws<FileAccessDeniedException>(() => bin.Discard(readOnly));
        Assert.Throws<FileAccessDeniedException>(() => bin.Discard(outside));
        Assert.True(File.Exists(readOnly) && File.Exists(outside));
    }

    [Fact]
    public async Task Scans_SkipTheRecycleBin()
    {
        _bin.Discard(_temp.CreateFile("weg.mkv"));
        _temp.CreateFile("da.mkv");
        var service = new FileService(TestAccess.Everything);

        Assert.Equal("da.mkv", Assert.Single((await service.ScanDirectoryAsync(_temp.Path, recursive: true)).Files).FileName);
        Assert.Empty(service.GetSubdirectories(_temp.Path));
    }
}

public sealed class DiskSpaceTests
{
    private sealed class FakeDisks(params (string Mount, long? Free)[] disks) : DiskSpace
    {
        protected override IReadOnlyList<string> GetMounts() => disks.Select(d => d.Mount).ToList();
        public override long? GetFreeBytes(string path) => disks.First(d => d.Mount == path).Free;
    }

    private static readonly string Root = Path.GetPathRoot(Path.GetTempPath())!;
    private static readonly string Nas = Path.Combine(Root, "media", "nas");
    private const long GB = 1024L * 1024 * 1024;

    private static string Local(string name) => Path.Combine(Root, "media", name);
    private static string OnNas(string name) => Path.Combine(Nas, name);

    [Fact]
    public void MovingWithinOneDrive_NeedsNoSpace()
    {
        var disks = new FakeDisks((Root.TrimEnd('\\'), 0), (Nas, 0));

        Assert.Null(disks.GetProblem([new PlannedTransfer(OnNas("a"), OnNas("b"), 50 * GB)]));
        Assert.NotNull(disks.GetProblem([new PlannedTransfer(OnNas("a"), OnNas("b"), 50 * GB)], alwaysCopies: true));
    }

    [Fact]
    public void AcrossDrives_AddsUpAllFilesAndKeepsAReserve()
    {
        var disks = new FakeDisks((Root.TrimEnd('\\'), 100 * GB), (Nas, 10 * GB));

        Assert.Null(disks.GetProblem([new PlannedTransfer(Local("a"), OnNas("a"), 9 * GB)]));
        var problem = disks.GetProblem([new PlannedTransfer(Local("a"), OnNas("a"), 6 * GB), new PlannedTransfer(Local("b"), OnNas("b"), 4 * GB)]);
        Assert.Contains("10 GB werden gebraucht", problem);
    }

    [Fact]
    public void UnknownFreeSpace_DoesNotBlock()
    {
        var disks = new FakeDisks((Root.TrimEnd('\\'), 100 * GB), (Nas, null));

        Assert.Null(disks.GetProblem([new PlannedTransfer(Local("a"), OnNas("a"), 6 * GB)]));
    }

    [Fact]
    public void RealDrive_ReportsFreeSpace() => Assert.True(new DiskSpace().GetFreeBytes(Path.GetTempPath()) > 0);

    [Theory]
    [InlineData(500, "500 B")]
    [InlineData(1536, "2 KB")]
    [InlineData(1024L * 1024 * 1500, "1,5 GB")]
    public void FileSizeText_UsesAFittingUnit(long bytes, string expected) => Assert.Equal(expected, FileSizeText.Format(bytes));
}
