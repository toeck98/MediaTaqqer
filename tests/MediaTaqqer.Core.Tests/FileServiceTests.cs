using MediaTaqqer.Core.FileSystem;
using Xunit;

namespace MediaTaqqer.Core.Tests;

public class FileServiceTests
{
    private readonly FileService _service = new(TestAccess.Everything);

    private static string[] Names(IEnumerable<string> paths) =>
        paths.Select(p => Path.GetFileName(p)).OrderBy(n => n, StringComparer.OrdinalIgnoreCase).ToArray();

    [Fact]
    public async Task ScanDirectoryAsync_DoesNotAssignPrefixMatchingSidecarsToOtherEpisodes()
    {
        using var temp = new TempDirectory();
        temp.CreateFile("Episode 1.mkv");
        temp.CreateFile("Episode 10.mkv");
        temp.CreateFile("Episode 1.srt");
        temp.CreateFile("Episode 1.ger.forced.srt");
        temp.CreateFile("Episode 10.srt");
        temp.CreateFile("Episode 10.nfo");

        var files = (await _service.ScanDirectoryAsync(temp.Path)).Files;

        var ep1 = files.Single(f => f.FileName == "Episode 1.mkv");
        var ep10 = files.Single(f => f.FileName == "Episode 10.mkv");

        Assert.Equal(new[] { "Episode 1.ger.forced.srt", "Episode 1.srt" }, Names(ep1.CompanionFiles));
        Assert.Equal(new[] { "Episode 10.nfo", "Episode 10.srt" }, Names(ep10.CompanionFiles));
    }

    [Fact]
    public async Task ScanDirectoryAsync_AssignsSidecarToVideoWithLongestMatchingBaseName()
    {
        using var temp = new TempDirectory();
        temp.CreateFile("Episode 1.mkv");
        temp.CreateFile("Episode 1-2.mkv");
        temp.CreateFile("Episode 1-2.srt");
        temp.CreateFile("Episode 1.srt");

        var files = (await _service.ScanDirectoryAsync(temp.Path)).Files;

        var single = files.Single(f => f.FileName == "Episode 1.mkv");
        var doubleEp = files.Single(f => f.FileName == "Episode 1-2.mkv");

        Assert.Equal(new[] { "Episode 1.srt" }, Names(single.CompanionFiles));
        Assert.Equal(new[] { "Episode 1-2.srt" }, Names(doubleEp.CompanionFiles));
    }

    [Fact]
    public async Task ScanDirectoryAsync_RecognizesAdditionalSubtitleFormatsAndIgnoresUnrelatedFiles()
    {
        using var temp = new TempDirectory();
        temp.CreateFile("Movie.mkv");
        temp.CreateFile("Movie.ass");
        temp.CreateFile("Movie.sup");
        temp.CreateFile("Movie.vtt");
        temp.CreateFile("Movie.txt");
        temp.CreateFile("Other.srt");

        var files = (await _service.ScanDirectoryAsync(temp.Path)).Files;

        var movie = Assert.Single(files);
        Assert.Equal(new[] { "Movie.ass", "Movie.sup", "Movie.vtt" }, Names(movie.CompanionFiles));
    }

    [Fact]
    public async Task ScanDirectoryAsync_Recursive_AssignsSidecarsPerDirectory()
    {
        using var temp = new TempDirectory();
        temp.CreateFile("A/Episode 1.mkv");
        temp.CreateFile("A/Episode 1.srt");
        temp.CreateFile("B/Episode 1.mkv");
        temp.CreateFile("B/Episode 1.nfo");

        var files = (await _service.ScanDirectoryAsync(temp.Path, recursive: true)).Files;

        var inA = files.Single(f => f.DirectoryPath.EndsWith("A", StringComparison.Ordinal));
        var inB = files.Single(f => f.DirectoryPath.EndsWith("B", StringComparison.Ordinal));

        Assert.Equal(new[] { "Episode 1.srt" }, Names(inA.CompanionFiles));
        Assert.Equal(new[] { "Episode 1.nfo" }, Names(inB.CompanionFiles));
    }

    [Fact]
    public async Task ScanDirectoryAsync_MissingFolder_IsReportedInsteadOfLookingEmpty()
    {
        using var temp = new TempDirectory();

        var scan = await _service.ScanDirectoryAsync(temp.Combine("fehlt"));

        Assert.Empty(scan.Files);
        var problem = Assert.Single(scan.Problems);
        Assert.Equal("Ordner nicht gefunden", problem.Reason);
    }

    [Fact]
    public async Task ScanDirectoryAsync_BrokenLink_SkipsOnlyThatFile()
    {
        if (OperatingSystem.IsWindows()) return; // Verknüpfungen brauchen dort besondere Rechte

        using var temp = new TempDirectory();
        temp.CreateFile("a.mkv");
        File.CreateSymbolicLink(temp.Combine("kaputt.mkv"), temp.Combine("gibt-es-nicht.mkv"));
        temp.CreateFile("z.mkv");

        var scan = await _service.ScanDirectoryAsync(temp.Path);

        Assert.Equal(["a.mkv", "z.mkv"], scan.Files.Select(f => f.FileName));
        Assert.EndsWith("kaputt.mkv", Assert.Single(scan.Problems).Path);
    }

    [Fact]
    public async Task ScanDirectoryAsync_LockedSubfolder_DoesNotEndTheScan()
    {
        // root darf alles lesen, dort lässt sich der Fall nicht nachstellen
        if (OperatingSystem.IsWindows() || Environment.UserName == "root") return;

        using var temp = new TempDirectory();
        temp.CreateFile(Path.Combine("A", "a.mkv"));
        temp.CreateFile(Path.Combine("B", "b.mkv"));
        temp.CreateFile(Path.Combine("C", "c.mkv"));
        File.SetUnixFileMode(temp.Combine("B"), UnixFileMode.None);

        try
        {
            var scan = await _service.ScanDirectoryAsync(temp.Path, recursive: true);

            Assert.Equal(["a.mkv", "c.mkv"], scan.Files.Select(f => f.FileName));
            var problem = Assert.Single(scan.Problems);
            Assert.Equal(temp.Combine("B"), problem.Path);
            Assert.Equal("Zugriff verweigert", problem.Reason);
        }
        finally
        {
            File.SetUnixFileMode(temp.Combine("B"), UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
    }

    [Fact]
    public async Task ScanDirectoryAsync_LinkLoop_FindsEveryFileOnce()
    {
        if (OperatingSystem.IsWindows()) return;

        using var temp = new TempDirectory();
        temp.CreateFile(Path.Combine("A", "a.mkv"));
        Directory.CreateSymbolicLink(temp.Combine("A", "zurueck"), temp.Path);

        var scan = await _service.ScanDirectoryAsync(temp.Path, recursive: true);

        Assert.Equal("a.mkv", Assert.Single(scan.Files).FileName);
        Assert.False(scan.HasProblems);
    }

    [Fact]
    public void GetSubdirectories_MissingFolder_Throws()
    {
        using var temp = new TempDirectory();

        Assert.Throws<DirectoryNotFoundException>(() => _service.GetSubdirectories(temp.Combine("fehlt")));
    }
}
