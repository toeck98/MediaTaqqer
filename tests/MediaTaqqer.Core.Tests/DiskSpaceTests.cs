using System.Diagnostics;
using MediaTaqqer.Core.FileSystem;

namespace MediaTaqqer.Core.Tests;

public sealed class DiskSpaceTests
{
    private const long GB = 1024L * 1024 * 1024;
    private static readonly string Root = Path.GetPathRoot(Path.GetTempPath())!;
    private static readonly string Nas = Path.Combine(Root, "media", "nas");

    private static string Local(string name) => Path.Combine(Root, "media", name);
    private static string OnNas(string name) => Path.Combine(Nas, name);

    [Fact]
    public void MovingWithinOneDrive_NeedsNoSpace()
    {
        var disks = new FakeDisks(0).Add(Nas, 0);

        Assert.Null(disks.GetProblem([new PlannedTransfer(OnNas("a"), OnNas("b"), 50 * GB)]));
        Assert.NotNull(disks.GetProblem([new PlannedTransfer(OnNas("a"), OnNas("b"), 50 * GB)], alwaysCopies: true));
    }

    [Fact]
    public void AcrossDrives_AddsUpAllFilesAndKeepsAReserve()
    {
        var disks = new FakeDisks(100 * GB).Add(Nas, 10 * GB);

        Assert.Null(disks.GetProblem([new PlannedTransfer(Local("a"), OnNas("a"), 9 * GB)]));
        var problem = disks.GetProblem([new PlannedTransfer(Local("a"), OnNas("a"), 6 * GB), new PlannedTransfer(Local("b"), OnNas("b"), 4 * GB)]);
        Assert.Contains("10 GB werden gebraucht", problem);
    }

    [Fact]
    public void UnknownFreeSpace_DoesNotBlock()
    {
        var disks = new FakeDisks(100 * GB).Add(Nas, null);

        Assert.Null(disks.GetProblem([new PlannedTransfer(Local("a"), OnNas("a"), 6 * GB)]));
    }

    [Theory]
    [InlineData("platte1", 10, 10, true)] // zwei Bind-Mounts derselben Platte
    [InlineData("platte2", 10, 10, true)] // zwei Freigaben eines NAS: verschiedene Nummern, exakt gleicher Platz
    [InlineData("platte2", 10, 11, false)]
    public void SharedStorage_IsCountedOnce(string secondId, int firstFree, int secondFree, bool isShared)
    {
        var disks = new FakeDisks(100 * GB).Add(Local("filme"), firstFree * GB, "platte1").Add(Local("serien"), secondFree * GB, secondId);
        var transfers = new[]
        {
            new PlannedTransfer(Local("a"), Path.Combine(Local("filme"), "a"), 6 * GB),
            new PlannedTransfer(Local("b"), Path.Combine(Local("serien"), "b"), 6 * GB)
        };

        Assert.Equal(isShared, disks.GetProblem(transfers) != null);
        Assert.Equal(isShared ? 1 : 2, disks.GetVolumes([Local("filme"), Local("serien")]).Select(v => v.Id).Distinct().Count());
        // Umbenennen geht zwischen zwei Einhängepunkten trotzdem nicht
        Assert.False(disks.IsSameVolume(transfers[0].Target, transfers[1].Target));
    }

    [Fact]
    public void HangingDrive_IsUnknownAndDoesNotHoldUpTheOthers()
    {
        using var release = new ManualResetEventSlim();
        var measured = 0;
        var disks = new FakeDisks
        {
            Timeout = TimeSpan.FromMilliseconds(200),
            OnMeasure = path =>
            {
                if (path != Nas) return;
                Interlocked.Increment(ref measured);
                release.Wait();
            }
        }.Add(Nas);

        var volumes = disks.GetVolumes([Nas, Local("a")]);
        Assert.Null(volumes[0].FreeBytes);
        Assert.Equal(FakeDisks.Plenty, volumes[1].FreeBytes);

        // Solange die erste Frage offen ist, wartet niemand noch einmal
        var started = Stopwatch.GetTimestamp();
        for (var i = 0; i < 100; i++) Assert.Null(disks.GetFreeBytes(Nas));
        Assert.True(Stopwatch.GetElapsedTime(started) < TimeSpan.FromSeconds(10));
        Assert.Equal(1, measured);

        release.Set();
        Assert.True(SpinWait.SpinUntil(() => disks.GetFreeBytes(Nas) > 0, TimeSpan.FromSeconds(10)));
    }

    [Fact]
    public void MountInfo_IsReadWithDeviceNumbers()
    {
        var mounts = LinuxMounts.Parse(
            """
            22 1 8:1 / / rw,relatime shared:1 - ext4 /dev/sda1 rw
            40 22 8:17 /serien /media/platte1 rw,noatime - ext4 /dev/sdb1 rw
            41 22 8:17 /filme /media/filme rw,noatime master:3 shared:7 - ext4 /dev/sdb1 rw
            42 22 0:52 / /media/nas\040am\040Schrank rw - nfs4 nas:/volume1 rw,vers=4.2
            43 42 0:53 / /media/nas\040am\040Schrank/smb rw - cifs //nas/filme rw
            44 22 0:60 / /media/auto rw - autofs systemd-1 rw
            45 44 8:33 / /media/auto rw - ext4 /dev/sdc1 rw
            46 22 8:49 / /media/a\134b rw - ext4 /dev/sdd1 rw
            """.ReplaceLineEndings("\n"));

        Assert.Equal(
        [
            ("/", "8:1"), ("/media/platte1", "8:17"), ("/media/filme", "8:17"), ("/media/nas am Schrank", "0:52"), ("/media/nas am Schrank/smb", "0:53"),
            ("/media/auto", "8:33"), (@"/media/a\b", "8:49")
        ], mounts.Select(m => (m.Path, m.Id)));
    }

    [Fact]
    public void DeepestMount_Wins()
    {
        var disks = new FakeDisks().Add(Nas).Add(OnNas("innen")).Add(Local("nas2"));

        Assert.Equal(OnNas("innen"), disks.GetMount(Path.Combine(OnNas("innen"), "x", "y.mkv")));
        Assert.Equal(Nas, disks.GetMount(OnNas("innen2")));
        Assert.Equal(Root, disks.GetMount(Local("a")));
        Assert.Equal([Nas, OnNas("innen"), Local("nas2")], disks.GetMountsBelow(Path.Combine(Root, "media")));
        Assert.Equal([OnNas("innen")], disks.GetMountsBelow(Nas));
    }

    [Fact]
    public void RealDrive_ReportsFreeSpaceAndItsMount()
    {
        var disks = new DiskSpace();
        var volume = Assert.Single(disks.GetVolumes([Path.GetTempPath()]));

        Assert.True(disks.GetFreeBytes(Path.GetTempPath()) > 0);
        Assert.True(volume is { FreeBytes: > 0, TotalBytes: > 0 });
        Assert.True(PathText.IsEqualOrBelow(PathText.Normalize(Path.GetTempPath()), volume.Mount));
        Assert.True(disks.IsSameVolume(volume.Mount, Path.GetTempPath()));
    }

    [Fact]
    public void WindowsShare_ReportsFreeSpace()
    {
        // Nur unter Windows, und nur mit Zugriff auf die Verwaltungsfreigabe
        const string share = @"\\localhost\C$";
        if (!OperatingSystem.IsWindows() || !Directory.Exists(share)) return;

        Assert.True(new DiskSpace().GetFreeBytes(share) > 0);
        Assert.Equal(share, new DiskSpace().GetMount(Path.Combine(share, "Windows")));
    }

    [Theory]
    [InlineData(500, "500 B")]
    [InlineData(1536, "2 KB")]
    [InlineData(1024L * 1024 * 1500, "1,5 GB")]
    public void FileSizeText_UsesAFittingUnit(long bytes, string expected) => Assert.Equal(expected, FileSizeText.Format(bytes));
}
