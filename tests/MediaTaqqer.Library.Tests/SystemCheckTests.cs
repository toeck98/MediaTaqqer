using MediaTaqqer.Core.FileSystem;
using MediaTaqqer.Library.Health;
using MediaTaqqer.Library.Jellyfin;
using MediaTaqqer.Library.MediaTools;
using MediaTaqqer.Library.Online;
using MediaTaqqer.Library.Settings;

namespace MediaTaqqer.Library.Tests;

public sealed class SystemCheckTests : IDisposable
{
    private sealed class FakeDiskSpace(Func<long?> getFree) : DiskSpace
    {
        public override long? GetFreeBytes(string path) => getFree();
    }

    private const long Plenty = 1024L * 1024 * 1024 * 1024;

    private readonly TempDirectory _temp = new();
    private readonly FileAccessPolicy _policy = new();
    private readonly FakeProcessRunner _runner = new();

    public SystemCheckTests()
    {
        _runner.Handler = (tool, _) => new ProcessResult(0, tool.Contains("exiftool") ? "13.25\n" : $"{tool} v92.0 ('Everglow') 64-bit\n", "");
    }

    public void Dispose() => _temp.Dispose();

    private SystemCheck Create(Func<long?>? getFree = null, TimeSpan? folderTimeout = null)
    {
        var settings = new SettingsService(_temp.Combine("settings.json"));
        var mkvTools = new MkvToolService(settings, _runner, _policy);
        return new SystemCheck(
            _policy, new FakeDiskSpace(getFree ?? (() => Plenty)), _runner, mkvTools,
            new MetadataService(settings, mkvTools, _runner, _policy), settings, new TMDbService(settings, new StubHttpClientFactory()),
            new JellyfinClient(new StubHttpClientFactory()), _temp.Path)
        {
            FolderTimeout = folderTimeout ?? TimeSpan.FromSeconds(15)
        };
    }

    private string AddRoot(string name, bool readOnly = false, bool create = true)
    {
        var path = _temp.Combine(name);
        if (create) Directory.CreateDirectory(path);
        _policy.SetRoots([.. _policy.Roots.Select(r => new FileRootSettings { Name = r.Name, Path = r.FullPath, ReadOnly = r.ReadOnly }),
            new FileRootSettings { Name = name, Path = path, ReadOnly = readOnly }]);
        return path;
    }

    private static SystemCheckItem Find(IEnumerable<SystemCheckItem> items, string name) => items.Single(i => i.Name.Contains(name));

    [Fact]
    public async Task EverythingReady_ReportsVersionsAndLeavesNoFilesBehind()
    {
        var root = AddRoot("Serien");
        var check = Create();
        var notified = 0;
        check.OnChanged += () => notified++;

        var items = await check.RunAsync();

        Assert.DoesNotContain(items, i => i.State >= CheckState.Warning);
        Assert.Equal("Version 92.0", Find(items, "mkvmerge").Message);
        Assert.Equal("Version 13.25", Find(items, "ExifTool").Message);
        Assert.Equal(CheckState.Info, Find(items, "TMDb").State);
        Assert.Empty(Directory.EnumerateFileSystemEntries(root));
        Assert.Same(items, check.Latest);
        Assert.Equal(1, notified);
    }

    [Fact]
    public async Task MissingTools_AreReportedByImportance()
    {
        _runner.Handler = (tool, _) => throw new ExternalToolException(tool, "fehlt");

        var items = await Create().RunAsync();

        Assert.Equal(CheckState.Error, Find(items, "mkvmerge").State);
        Assert.Equal(CheckState.Error, Find(items, "mkvpropedit").State);
        Assert.Equal(CheckState.Warning, Find(items, "ExifTool").State);
    }

    [Fact]
    public async Task Roots_NoneMissingAndReadOnly()
    {
        Assert.Equal(CheckState.Warning, Find(await Create().RunAsync(), "Freigaben").State);

        AddRoot("Netzlaufwerk", create: false);
        AddRoot("Archiv", readOnly: true);
        var items = await Create().RunAsync();

        Assert.Equal(CheckState.Error, Find(items, "Netzlaufwerk").State);
        Assert.Equal(CheckState.Ok, Find(items, "Archiv").State);
    }

    [Fact]
    public async Task LowSpace_IsAWarning()
    {
        AddRoot("Serien");

        var item = Find(await Create(() => SystemCheck.LowSpace - 1).RunAsync(), "Serien");

        Assert.Equal(CheckState.Warning, item.State);
        Assert.Contains("frei", item.Message);
    }

    [Fact]
    public async Task HangingFolder_DoesNotBlockTheCheck()
    {
        using var release = new ManualResetEventSlim();
        AddRoot("Serien");
        var check = Create(() => { release.Wait(); return Plenty; }, TimeSpan.FromMilliseconds(200));

        var items = await check.RunAsync();
        release.Set();

        Assert.Contains("antwortet nicht", Find(items, "Serien").Message);
    }

    [Fact]
    public async Task UnwritableRoot_IsAWarning()
    {
        // Windows kennt keine Unix-Rechte, und root darf auch ohne Schreibrecht schreiben
        if (OperatingSystem.IsWindows() || Environment.UserName == "root") return;

        var root = AddRoot("Serien");
        File.SetUnixFileMode(root, UnixFileMode.UserRead | UnixFileMode.UserExecute);
        try
        {
            var item = Find(await Create().RunAsync(), "Serien");
            Assert.Equal(CheckState.Warning, item.State);
            Assert.DoesNotContain(_temp.Path, item.Message);
        }
        finally
        {
            File.SetUnixFileMode(root, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
    }
}
