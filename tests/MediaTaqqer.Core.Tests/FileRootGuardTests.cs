using MediaTaqqer.Core.FileSystem;
using Xunit;

namespace MediaTaqqer.Core.Tests;

public sealed class FileRootGuardTests : IDisposable
{
    private readonly TempDirectory _temp = new();
    private readonly string _data;

    public FileRootGuardTests()
    {
        _data = _temp.Combine("app", "daten");
        Directory.CreateDirectory(_data);
        Directory.CreateDirectory(_temp.Combine("serien", "neu"));
        Directory.CreateDirectory(_temp.Combine("filme"));
    }

    public void Dispose() => _temp.Dispose();

    private string? GetProblem(string path, string name = "Test", params FileRootSettings[] others) =>
        FileRootGuard.GetProblem(new FileRootSettings { Name = name, Path = path }, others, _data);

    [Fact]
    public void OrdinaryFolder_IsAccepted() => Assert.Null(GetProblem(_temp.Combine("serien")));

    [Fact]
    public void NameAndPath_MustBeUsable()
    {
        Assert.NotNull(GetProblem(_temp.Combine("serien"), name: " "));
        Assert.NotNull(GetProblem(_temp.Combine("serien"), name: "A:/B"));
        Assert.NotNull(GetProblem("serien"));
        Assert.NotNull(GetProblem(_temp.Combine("fehlt")));
        Assert.NotNull(GetProblem(_temp.Combine("serien", "..", "filme")));
    }

    [Fact]
    public void DriveRootAndSystemFolders_AreRejected()
    {
        Assert.Contains("Laufwerk", GetProblem(Path.GetPathRoot(_temp.Path)!));

        var system = OperatingSystem.IsWindows() ? Environment.GetFolderPath(Environment.SpecialFolder.Windows) : "/etc";
        Assert.Contains("Systemordner", GetProblem(system));
    }

    [Fact]
    public void IsDriveRoot_TreatsWindowsNetworkShareAsOrdinaryFolder()
    {
        Assert.True(FileRootGuard.IsDriveRoot(Path.GetPathRoot(_temp.Path)!));
        Assert.False(FileRootGuard.IsDriveRoot(_temp.Path));
        Assert.False(FileRootGuard.IsDriveRoot(@"\\nas\serien"));
    }

    [Fact]
    public void LinkToSystemFolder_IsRejected()
    {
        if (OperatingSystem.IsWindows()) return;

        Directory.CreateSymbolicLink(_temp.Combine("harmlos"), "/etc");

        Assert.Contains("Systemordner", GetProblem(_temp.Combine("harmlos")));
    }

    [Fact]
    public void DataDirectory_IsRejectedInBothDirections()
    {
        Assert.Contains("Daten von MediaTaqqer", GetProblem(_data));
        Assert.Contains("Daten von MediaTaqqer", GetProblem(_temp.Combine("app")));
    }

    [Fact]
    public void OverlappingAndDuplicateRoots_AreRejected()
    {
        var serien = new FileRootSettings { Name = "Serien", Path = _temp.Combine("serien") };

        Assert.Contains("überschneidet", GetProblem(_temp.Combine("serien", "neu"), "Neu", serien));
        Assert.Contains("mit dem Namen", GetProblem(_temp.Combine("filme"), "serien", serien));
        Assert.Null(GetProblem(_temp.Combine("filme"), "Filme", serien));
    }
}
