using MediaTaqqer.Core.FileSystem;
using MediaTaqqer.Core.Import;
using MediaTaqqer.Library.Health;
using MediaTaqqer.Library.Jellyfin;
using MediaTaqqer.Library.MediaTools;
using MediaTaqqer.Library.Online;
using MediaTaqqer.Library.Settings;

namespace MediaTaqqer.Library.Tests;

public sealed class SystemCheckTests : IDisposable
{
    private readonly TempDirectory _temp = new();
    private readonly FileAccessPolicy _policy = new();
    private readonly FakeProcessRunner _runner = new();

    public SystemCheckTests()
    {
        _runner.Handler = (tool, _) => new ProcessResult(0, tool.Contains("exiftool") ? "13.25\n" : $"{tool} v92.0 ('Everglow') 64-bit\n", "");
    }

    public void Dispose() => _temp.Dispose();

    private SystemCheck Create(FakeDisks? disks = null, TimeSpan? folderTimeout = null)
    {
        var settings = new SettingsService(_temp.Combine("settings.json"));
        var mkvTools = new MkvToolService(settings, _runner, _policy);
        return new SystemCheck(
            _policy, disks ?? new FakeDisks(), _runner, mkvTools,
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

    /// <param name="folders">Ab dem Testordner, z. B. „Medien/anime“.</param>
    private async Task SaveCategoryAsync(string name, params string[] folders)
    {
        var settings = new SettingsService(_temp.Combine("settings.json"));
        var current = await settings.GetSettingsAsync();
        current.Categories.Add(new LibraryCategory
        {
            Id = name.ToLowerInvariant(), Name = name, Kind = MediaKind.Show, Folders = folders.Select(f => new CategoryFolder { Path = _temp.Combine(f.Split('/')) }).ToList()
        });
        await settings.SaveSettingsAsync(current);
    }

    [Fact]
    public async Task Categories_ReportMissingAndReadOnlyFolders()
    {
        AddRoot("Medien");
        AddRoot("Archiv", readOnly: true);
        foreach (var folder in new[] { "Medien/anime", "Archiv/dokus", "privat" }) Directory.CreateDirectory(_temp.Combine(folder.Split('/')));
        await SaveCategoryAsync("Anime", "Medien/anime");
        await SaveCategoryAsync("Krimis", "Medien/anime2", "Medien/weg");
        await SaveCategoryAsync("Dokus", "Archiv/dokus");
        await SaveCategoryAsync("Fremd", "privat");
        await SaveCategoryAsync("Leer");
        Directory.CreateDirectory(_temp.Combine("Medien", "anime2"));

        var items = await Create().RunAsync();

        Assert.Equal((CheckState.Ok, "Der Zielordner ist bereit"), (Find(items, "„Anime“").State, Find(items, "„Anime“").Message));
        Assert.Equal(CheckState.Error, Find(items, "„Krimis“").State);
        Assert.Contains("Medien:/weg: Der Ordner fehlt. Ist das Laufwerk verbunden?", Find(items, "„Krimis“").Message);
        Assert.Equal(CheckState.Warning, Find(items, "„Dokus“").State);
        Assert.Contains("„Archiv“ ist schreibgeschützt", Find(items, "„Dokus“").Message);
        Assert.Equal(CheckState.Warning, Find(items, "„Fremd“").State);
        Assert.Contains("außerhalb der Freigaben", Find(items, "„Fremd“").Message);
        Assert.Equal(4, items.Count(i => i.Name.StartsWith("Kategorie", StringComparison.Ordinal))); // ohne Ordner gibt es nichts zu prüfen
        Assert.DoesNotContain(items, i => i.Message.Contains(_temp.Path));
        Assert.Empty(Directory.EnumerateFileSystemEntries(_temp.Combine("Medien", "anime")));
    }

    /// <summary>Üblich ist auch, den Ordner einer Freigabe selbst als Zielordner zu nehmen.</summary>
    [Fact]
    public async Task CategoryInTheRootOfAShare_IsFine()
    {
        AddRoot("Serien");
        AddRoot("Serien2");
        await SaveCategoryAsync("Anime", "Serien", "Serien2");

        var anime = Find(await Create().RunAsync(), "„Anime“");
        Assert.True(anime.State <= CheckState.Info, $"Erwartet Ok oder Info, erhalten {anime.State}: {anime.Message}");
    }

    [Fact]
    public async Task UnwritableCategoryFolder_IsAWarning()
    {
        if (OperatingSystem.IsWindows() || Environment.UserName == "root") return;

        AddRoot("Medien");
        var folder = Directory.CreateDirectory(_temp.Combine("Medien", "anime")).FullName;
        await SaveCategoryAsync("Anime", "Medien/anime");
        File.SetUnixFileMode(folder, UnixFileMode.UserRead | UnixFileMode.UserExecute);
        try
        {
            var item = Find(await Create().RunAsync(), "„Anime“");
            Assert.Equal((CheckState.Warning, "Medien:/anime: Keine Schreibrechte, Neues lässt sich dort nicht einsortieren: Zugriff verweigert."), (item.State, item.Message));
        }
        finally
        {
            File.SetUnixFileMode(folder, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
    }

    [Fact]
    public async Task LowSpace_IsAWarning()
    {
        AddRoot("Serien");

        var item = Find(await Create(new FakeDisks(SystemCheck.LowSpace - 1)).RunAsync(), "Serien");

        Assert.Equal(CheckState.Warning, item.State);
        Assert.Contains("frei", item.Message);
    }

    [Fact]
    public async Task HangingFolder_DoesNotBlockTheCheck()
    {
        using var release = new ManualResetEventSlim();
        AddRoot("Serien");
        var check = Create(new FakeDisks { OnMeasure = _ => release.Wait() }, TimeSpan.FromMilliseconds(200));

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
