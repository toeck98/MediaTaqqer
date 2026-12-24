using MediaTaqqer.Core.FileSystem;
using Xunit;

namespace MediaTaqqer.Core.Tests;

public sealed class FileAccessPolicyTests : IDisposable
{
    private readonly TempDirectory _temp = new();
    private readonly FileAccessPolicy _policy = new();

    public FileAccessPolicyTests()
    {
        Directory.CreateDirectory(_temp.Combine("serien"));
        Directory.CreateDirectory(_temp.Combine("archiv"));
        Directory.CreateDirectory(_temp.Combine("serien-privat"));
        _policy.SetRoots(
        [
            new FileRootSettings { Name = "Serien", Path = _temp.Combine("serien") },
            new FileRootSettings { Name = "Archiv", Path = _temp.Combine("archiv"), ReadOnly = true }
        ]);
    }

    public void Dispose() => _temp.Dispose();

    private bool IsAllowed(string path, FileAccessKind kind = FileAccessKind.Read) => _policy.GetDenialReason(path, kind) == null;

    [Fact]
    public void WithoutRoots_NothingIsAllowed()
    {
        Assert.NotNull(new FileAccessPolicy().GetDenialReason(_temp.Path, FileAccessKind.Read));
    }

    [Fact]
    public void OnlyPathsInsideRootsAreAllowed()
    {
        Assert.True(IsAllowed(_temp.Combine("serien")));
        Assert.True(IsAllowed(_temp.Combine("serien", "Show", "neu.mkv"), FileAccessKind.Write));
        Assert.False(IsAllowed(_temp.Path));
        // Gleicher Namensanfang ist noch lange kein Unterordner
        Assert.False(IsAllowed(_temp.Combine("serien-privat", "a.mkv")));
        Assert.False(IsAllowed(_temp.Combine("serien", "..", "serien-privat")));
        Assert.False(IsAllowed("serien/a.mkv"));
        Assert.False(IsAllowed(""));
    }

    [Fact]
    public void ReadOnlyRoot_AllowsReadingOnly()
    {
        Assert.True(IsAllowed(_temp.Combine("archiv", "a.mkv")));
        Assert.Contains("schreibgeschützt", _policy.GetDenialReason(_temp.Combine("archiv", "a.mkv"), FileAccessKind.Write));
    }

    [Fact]
    public void RootFolderItself_CannotBeChanged()
    {
        Assert.False(IsAllowed(_temp.Combine("serien"), FileAccessKind.Write));
    }

    [Fact]
    public void Links_MustStayInsideTheRoots()
    {
        if (OperatingSystem.IsWindows()) return; // Verknüpfungen brauchen dort besondere Rechte

        Directory.CreateDirectory(_temp.Combine("serien", "echt"));
        Directory.CreateSymbolicLink(_temp.Combine("serien", "innen"), _temp.Combine("serien", "echt"));
        Directory.CreateSymbolicLink(_temp.Combine("serien", "aussen"), _temp.Combine("serien-privat"));
        Directory.CreateSymbolicLink(_temp.Combine("serien", "archiv"), _temp.Combine("archiv"));
        Directory.CreateSymbolicLink(_temp.Combine("serien", "echt", "umweg"), _temp.Combine("serien", "aussen"));
        File.CreateSymbolicLink(_temp.Combine("serien", "datei.mkv"), _temp.CreateFile("geheim.txt"));

        Assert.True(IsAllowed(_temp.Combine("serien", "innen", "a.mkv"), FileAccessKind.Write));
        Assert.False(IsAllowed(_temp.Combine("serien", "aussen")));
        Assert.False(IsAllowed(_temp.Combine("serien", "aussen", "a.mkv")));
        Assert.False(IsAllowed(_temp.Combine("serien", "echt", "umweg", "a.mkv")));
        Assert.False(IsAllowed(_temp.Combine("serien", "datei.mkv")));

        // Lesen über einen Link in die schreibgeschützte Freigabe ist erlaubt, schreiben nicht
        Assert.True(IsAllowed(_temp.Combine("serien", "archiv", "a.mkv")));
        Assert.False(IsAllowed(_temp.Combine("serien", "archiv", "a.mkv"), FileAccessKind.Write));
    }

    [Fact]
    public void DisplayPath_HidesServerPathsAndCanBeReversed()
    {
        var file = _temp.Combine("serien", "Show", "a.mkv");

        Assert.Equal("Serien:/Show/a.mkv", _policy.ToDisplayPath(file));
        Assert.Equal(file, _policy.FromDisplayPath("Serien:/Show/a.mkv"));
        Assert.Equal("Serien:/", _policy.ToDisplayPath(_temp.Combine("serien")));
        Assert.DoesNotContain(_temp.Path, _policy.ToDisplayPath(_temp.Combine("geheim", "a.mkv")));
        Assert.Null(_policy.FromDisplayPath("Unbekannt:/a.mkv"));
        Assert.Null(_policy.FromDisplayPath("ohne Freigabe"));
    }

    [Fact]
    public void FileOperations_RefuseToLeaveTheRoots()
    {
        var operations = new FileOperations(_policy);
        var inside = _temp.CreateFile(Path.Combine("serien", "a.mkv"));
        var outside = _temp.Combine("serien-privat", "a.mkv");

        Assert.Throws<FileAccessDeniedException>(() => operations.MoveFile(inside, outside));
        Assert.Throws<FileAccessDeniedException>(() => operations.CreateDirectoryTracked(_temp.Combine("serien-privat", "neu"), []));
        Assert.False(operations.DeleteDirectoryIfEmpty(_temp.Combine("serien-privat")));

        Assert.True(File.Exists(inside));
        Assert.True(Directory.Exists(_temp.Combine("serien-privat")));
        Assert.False(Directory.Exists(_temp.Combine("serien-privat", "neu")));
    }

    [Fact]
    public async Task Scan_SkipsLinksThatLeaveTheRoots()
    {
        if (OperatingSystem.IsWindows()) return;

        _temp.CreateFile(Path.Combine("serien", "a.mkv"));
        _temp.CreateFile(Path.Combine("serien-privat", "geheim.mkv"));
        Directory.CreateSymbolicLink(_temp.Combine("serien", "aussen"), _temp.Combine("serien-privat"));

        var scan = await new FileService(_policy).ScanDirectoryAsync(_temp.Combine("serien"), recursive: true);

        Assert.Equal("a.mkv", Assert.Single(scan.Files).FileName);
        Assert.Equal("Serien:/aussen", Assert.Single(scan.Problems).Path);
    }
}
