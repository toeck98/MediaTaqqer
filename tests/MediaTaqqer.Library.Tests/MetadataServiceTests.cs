using MediaTaqqer.Core.Media;
using MediaTaqqer.Library.MediaTools;
using MediaTaqqer.Library.Settings;
using Xunit;

namespace MediaTaqqer.Library.Tests;

public sealed class MetadataServiceTests : IDisposable
{
    private readonly TempDirectory _settingsDir = new();
    private readonly FakeProcessRunner _runner = new();
    private readonly MetadataService _service;

    public MetadataServiceTests()
    {
        var settings = new SettingsService(_settingsDir.Combine("settings.json"));
        _service = new MetadataService(settings, new MkvToolService(settings, _runner, TestAccess.Everything), _runner, TestAccess.Everything);
    }

    public void Dispose() => _settingsDir.Dispose();

    private static MediaFile ToMediaFile(string path) => new()
    {
        FullPath = path,
        FileName = Path.GetFileName(path),
        DirectoryPath = Path.GetDirectoryName(path)!,
        Extension = Path.GetExtension(path)
    };

    [Fact]
    public async Task ApplyDatesAsync_WritesHeaderBeforeFilesystemTimestamps()
    {
        using var temp = new TempDirectory();
        var path = temp.CreateFile("movie.mkv");
        var target = new DateTime(2020, 1, 2, 3, 4, 5, DateTimeKind.Utc);

        // mkvpropedit schreibt die Datei neu und setzt dabei LastWriteTime auf "jetzt"
        _runner.Handler = (_, args) =>
        {
            File.SetLastWriteTimeUtc(args[0], DateTime.UtcNow);
            return new ProcessResult(0, string.Empty, string.Empty);
        };

        var result = await _service.ApplyDatesAsync([ToMediaFile(path)], target);

        Assert.Equal(1, result.SuccessCount);
        Assert.Empty(result.Errors);
        // Die Dateisystem-Zeit muss NACH dem CLI-Aufruf gesetzt worden sein und daher erhalten bleiben
        Assert.Equal(target, File.GetLastWriteTimeUtc(path));
    }

    [Fact]
    public async Task ApplyDatesAsync_MkvHeader_UsesUtcIsoDateAndSeparateArguments()
    {
        using var temp = new TempDirectory();
        var path = temp.CreateFile("movie.mkv");
        var target = new DateTime(2020, 1, 2, 3, 4, 5, DateTimeKind.Utc);

        await _service.ApplyDatesAsync([ToMediaFile(path)], target, updateFilesystem: false);

        var call = Assert.Single(_runner.Calls);
        Assert.Equal(new[] { path, "--edit", "info", "--set", "date=2020-01-02T03:04:05Z" }, call.Arguments.ToArray());
    }

    [Fact]
    public async Task ApplyDatesAsync_LocalStartTime_IsConvertedToUtcForHeader()
    {
        using var temp = new TempDirectory();
        var path = temp.CreateFile("movie.mkv");
        var local = new DateTime(2021, 6, 15, 12, 0, 0, DateTimeKind.Local);

        await _service.ApplyDatesAsync([ToMediaFile(path)], local, updateFilesystem: false);

        var expected = local.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", System.Globalization.CultureInfo.InvariantCulture);
        var call = Assert.Single(_runner.Calls);
        Assert.Equal($"date={expected}", call.Arguments[^1]);
    }

    [Fact]
    public async Task ApplyDatesAsync_HeaderFailure_IsReportedAndFilesystemIsNotTouched()
    {
        using var temp = new TempDirectory();
        var path = temp.CreateFile("movie.mkv");
        var original = new DateTime(2000, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        File.SetLastWriteTimeUtc(path, original);

        _runner.Handler = (_, _) => new ProcessResult(2, "Error: Datei gesperrt", string.Empty);

        var result = await _service.ApplyDatesAsync(
            [ToMediaFile(path)], new DateTime(2020, 1, 2, 3, 4, 5, DateTimeKind.Utc));

        Assert.Equal(0, result.SuccessCount);
        var error = Assert.Single(result.Errors);
        Assert.Equal(path, error.File);
        Assert.Contains("gesperrt", error.Error);
        Assert.Equal(original, File.GetLastWriteTimeUtc(path));
    }

    [Fact]
    public async Task ApplyDatesAsync_ErrorOfOneFile_DoesNotStopOtherFilesAndKeepsSequence()
    {
        using var temp = new TempDirectory();
        var bad = temp.CreateFile("a-bad.mkv");
        var good = temp.CreateFile("b-good.mkv");
        var start = new DateTime(2020, 1, 2, 3, 0, 0, DateTimeKind.Utc);

        _runner.Handler = (_, args) => args[0].EndsWith("a-bad.mkv", StringComparison.Ordinal)
            ? new ProcessResult(2, string.Empty, "Error")
            : new ProcessResult(0, string.Empty, string.Empty);

        var result = await _service.ApplyDatesAsync([ToMediaFile(bad), ToMediaFile(good)], start, sequential: true);

        Assert.Equal(1, result.SuccessCount);
        Assert.Single(result.Errors);
        // Zweite Datei bekommt weiterhin ihren Slot (+1 Minute)
        Assert.Equal(start.AddMinutes(1), File.GetLastWriteTimeUtc(good));
    }

    [Fact]
    public async Task ApplyDatesAsync_Sequential_IncrementsByOneMinutePerFile()
    {
        using var temp = new TempDirectory();
        var first = temp.CreateFile("a.avi");
        var second = temp.CreateFile("b.avi");
        var start = new DateTime(2020, 1, 2, 3, 0, 0, DateTimeKind.Utc);

        await _service.ApplyDatesAsync([ToMediaFile(first), ToMediaFile(second)], start, sequential: true, updateHeaders: false);

        Assert.Equal(start, File.GetLastWriteTimeUtc(first));
        Assert.Equal(start.AddMinutes(1), File.GetLastWriteTimeUtc(second));
        Assert.Empty(_runner.Calls);
    }

    [Fact]
    public async Task ApplyDatesAsync_Mp4_CallsExifToolWithUtcValuesAndSeparateArguments()
    {
        using var temp = new TempDirectory();
        var path = temp.CreateFile("clip.mp4");
        var target = new DateTime(2020, 1, 2, 3, 4, 5, DateTimeKind.Utc);

        var result = await _service.ApplyDatesAsync([ToMediaFile(path)], target, updateFilesystem: false);

        Assert.Equal(1, result.SuccessCount);
        var call = Assert.Single(_runner.Calls);
        Assert.Contains("exiftool", call.FileName, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("-CreateDate=2020:01:02 03:04:05", call.Arguments);
        Assert.Contains("-MediaCreateDate=2020:01:02 03:04:05", call.Arguments);
        Assert.Equal(path, call.Arguments[^1]);
    }

    [Theory]
    [InlineData(1, "", "Error: File format error")]
    [InlineData(0, "", "Error: Not a valid MP4")]
    public async Task ApplyDatesAsync_ExifToolError_IsReported(int exitCode, string stdOut, string stdErr)
    {
        using var temp = new TempDirectory();
        var path = temp.CreateFile("clip.mp4");
        _runner.Handler = (_, _) => new ProcessResult(exitCode, stdOut, stdErr);

        var result = await _service.ApplyDatesAsync(
            [ToMediaFile(path)], new DateTime(2020, 1, 2, 3, 4, 5, DateTimeKind.Utc));

        Assert.Equal(0, result.SuccessCount);
        var error = Assert.Single(result.Errors);
        Assert.Contains("ExifTool", error.Error);
    }

    [Fact]
    public async Task ApplyDatesAsync_ToolNotStartable_IsReportedInsteadOfSilentlySkipped()
    {
        using var temp = new TempDirectory();
        var path = temp.CreateFile("clip.mp4");
        _runner.Handler = (tool, _) => throw new ExternalToolException(tool, "Das Programm konnte nicht gestartet werden.");

        var result = await _service.ApplyDatesAsync(
            [ToMediaFile(path)], new DateTime(2020, 1, 2, 3, 4, 5, DateTimeKind.Utc));

        Assert.Equal(0, result.SuccessCount);
        Assert.Contains("nicht gestartet", Assert.Single(result.Errors).Error);
    }

    [Fact]
    public async Task ApplyDatesAsync_MissingFile_IsReportedAsError()
    {
        using var temp = new TempDirectory();
        var missing = temp.Combine("gone.mkv");

        var result = await _service.ApplyDatesAsync(
            [ToMediaFile(missing)], new DateTime(2020, 1, 2, 3, 4, 5, DateTimeKind.Utc));

        Assert.Equal(0, result.SuccessCount);
        Assert.Single(result.Errors);
        Assert.Empty(_runner.Calls);
    }

    [Fact]
    public async Task ApplyDatesAsync_HeadersDisabled_DoesNotCallAnyTool()
    {
        using var temp = new TempDirectory();
        var path = temp.CreateFile("movie.mkv");

        await _service.ApplyDatesAsync(
            [ToMediaFile(path)], new DateTime(2020, 1, 2, 3, 4, 5, DateTimeKind.Utc), updateHeaders: false);

        Assert.Empty(_runner.Calls);
    }

    [Fact]
    public async Task SetTitlesFromFileNameAsync_UnreadableFile_IsReportedInResult()
    {
        using var temp = new TempDirectory();
        var path = temp.CreateFile("fake.mkv", "kein echtes Video");

        var result = await _service.SetTitlesFromFileNameAsync([ToMediaFile(path)]);

        Assert.Equal(0, result.SuccessCount);
        Assert.True(result.HasErrors);
        Assert.Equal(path, Assert.Single(result.Errors).File);
    }
}
