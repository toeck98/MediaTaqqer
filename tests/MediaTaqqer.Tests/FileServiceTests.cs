using MediaTaqqer.Services;
using Xunit;

namespace MediaTaqqer.Tests;

public class FileServiceTests
{
    private readonly FileService _service = new();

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

        var files = await _service.ScanDirectoryAsync(temp.Path);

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

        var files = await _service.ScanDirectoryAsync(temp.Path);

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

        var files = await _service.ScanDirectoryAsync(temp.Path);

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

        var files = await _service.ScanDirectoryAsync(temp.Path, recursive: true);

        var inA = files.Single(f => f.DirectoryPath.EndsWith("A", StringComparison.Ordinal));
        var inB = files.Single(f => f.DirectoryPath.EndsWith("B", StringComparison.Ordinal));

        Assert.Equal(new[] { "Episode 1.srt" }, Names(inA.CompanionFiles));
        Assert.Equal(new[] { "Episode 1.nfo" }, Names(inB.CompanionFiles));
    }
}
