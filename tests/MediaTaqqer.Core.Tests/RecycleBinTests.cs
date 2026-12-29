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
        var bin = new RecycleBin(policy, new FileOperations(policy), new FakeDisks());
        var readOnly = _temp.CreateFile("ro/a.txt");
        var outside = _temp.CreateFile("b.txt");

        Assert.Throws<FileAccessDeniedException>(() => bin.Discard(readOnly));
        Assert.Throws<FileAccessDeniedException>(() => bin.Discard(outside));
        Assert.True(File.Exists(readOnly) && File.Exists(outside));
    }

    /// <summary>Eine Freigabe über allen Platten ist im Container der Normalfall.</summary>
    [Fact]
    public void EveryDrive_HasItsOwnRecycleBin()
    {
        var bin = TestAccess.RecycleBinIn(_temp.Path, _time, new FakeDisks().Add(_temp.Combine("platte1")).Add(_temp.Combine("platte2", "serien")));

        Assert.Equal(_temp.Combine("platte1", RecycleBin.FolderName, "2026-12-01", "Dark", "a.mkv"), bin.Discard(_temp.CreateFile("platte1/Dark/a.mkv")));
        Assert.Equal(_temp.Combine("platte2", "serien", RecycleBin.FolderName, "2026-12-01", "b.mkv"), bin.Discard(_temp.CreateFile("platte2/serien/b.mkv")));
        Assert.Equal(_temp.Combine(RecycleBin.FolderName, "2026-12-01", "platte2", "c.mkv"), bin.Discard(_temp.CreateFile("platte2/c.mkv")));

        Assert.Equal(3, Assert.Single(bin.GetContents()).FileCount);
        _time.Now = _time.Now.AddDays(31);
        Assert.Equal(3, bin.Purge(30));
        Assert.Empty(bin.GetContents());
    }

    [Fact]
    public void DriveInAnInnerRoot_BelongsOnlyToThatRoot()
    {
        var policy = new FileAccessPolicy();
        policy.SetRoots(
        [
            new FileRootSettings { Name = "Alles", Path = _temp.Path },
            new FileRootSettings { Name = "Archiv", Path = _temp.Combine("archiv"), ReadOnly = true },
            new FileRootSettings { Name = "Serien", Path = _temp.Combine("platte1", "serien") }
        ]);
        var bin = new RecycleBin(policy, new FileOperations(policy), new FakeDisks().Add(_temp.Combine("platte1")).Add(_temp.Combine("archiv")), _time);

        // Der Einhängepunkt liegt über der Freigabe, höher als sie darf der Papierkorb nicht liegen
        Assert.StartsWith(_temp.Combine("platte1", "serien", RecycleBin.FolderName), bin.Discard(_temp.CreateFile("platte1/serien/a.mkv")));
        var kept = _temp.CreateFile($"archiv/{RecycleBin.FolderName}/2026-01-01/alt.mkv");

        Assert.Equal([("Archiv", 1), ("Serien", 1)], bin.GetContents().Select(c => (c.Root.Name, c.FileCount)));
        Assert.Equal(1, bin.Empty());
        Assert.True(File.Exists(kept));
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
