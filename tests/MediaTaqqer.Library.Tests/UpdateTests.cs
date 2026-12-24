using System.Formats.Tar;
using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using MediaTaqqer.Library.Backup;
using MediaTaqqer.Library.Data;
using MediaTaqqer.Library.Settings;
using MediaTaqqer.Library.Updates;

namespace MediaTaqqer.Library.Tests;

/// <summary>Versionen in einem temporären Ordner, GitHub ist ein Ersatz im Speicher.</summary>
public sealed class UpdateTests : IDisposable
{
    private const string Download = "https://github.com/toeck98/MediaTaqqer/releases/download/";

    private readonly TempDirectory _temp = new();
    private readonly AppDatabase _database;
    private readonly BackupService _backups;
    private readonly Dictionary<string, byte[]> _answers = [];
    private readonly List<object> _releases = [];
    private readonly StubHttpClientFactory _http;
    private readonly AppInfo _app;
    private readonly ReleaseFeed _feed;

    public UpdateTests()
    {
        _database = new AppDatabase(_temp.Combine("daten", AppDatabase.FileName));
        _http = new StubHttpClientFactory { Responder = Answer };
        _feed = new ReleaseFeed(_http);

        AddInstalled("2.5.0");
        Link("2.5.0");
        _app = new AppInfo(new Version(2, 5, 0, 0), _temp.Combine("current") + Path.DirectorySeparatorChar, false);
        _backups = new BackupService(_temp.Combine("daten"), _app, _database);
    }

    public void Dispose()
    {
        _database.Dispose();
        // Sonst folgt das Aufräumen unter Windows der Verbindung
        if (Directory.Exists(_temp.Combine("current"))) Directory.Delete(_temp.Combine("current"));
        _temp.Dispose();
    }

    private ReleaseInstaller Installer => new(_http, _feed, _app, _backups);

    private HttpResponseMessage Answer(HttpRequestMessage request)
    {
        var address = request.RequestUri!.ToString();
        if (address.StartsWith("https://api.github.com/")) return new(HttpStatusCode.OK) { Content = new StringContent(JsonSerializer.Serialize(_releases)) };
        return _answers.TryGetValue(address, out var body) ? new(HttpStatusCode.OK) { Content = new ByteArrayContent(body) } : new(HttpStatusCode.NotFound);
    }

    private void AddInstalled(string version, int schema = 1)
    {
        _temp.CreateFile($"releases/v{version}/MediaTaqqer.dll", version);
        _temp.CreateFile($"releases/v{version}/{ReleaseInstaller.ManifestFile}", $$"""{"version":"{{version}}","configSchemaVersion":{{schema}},"minConfigSchemaVersion":1,"assets":[]}""");
    }

    private void Link(string version)
    {
        if (OperatingSystem.IsWindows())
        {
            using var process = System.Diagnostics.Process.Start("cmd.exe", $"/d /c mklink /J \"{_temp.Combine("current")}\" \"{_temp.Combine("releases", $"v{version}")}\"");
            process.WaitForExit();
        }
        else File.CreateSymbolicLink(_temp.Combine("current"), $"releases/v{version}");
    }

    private string CurrentVersion => File.ReadAllText(_temp.Combine("current", "MediaTaqqer.dll"));

    /// <summary>Veröffentlicht eine Version mit einem Archiv für dieses System.</summary>
    private void Publish(string version, string? checksum = null, int minSchema = 1, string runtime = "11.0.0", Action<string>? change = null, string? host = null)
    {
        var name = $"MediaTaqqer-v{version}{(OperatingSystem.IsWindows() ? "-win-x64.zip" : "-linux-x64.tar.gz")}";
        var folder = _temp.Combine("quelle", version);
        _temp.CreateFile($"quelle/{version}/MediaTaqqer.dll", version);
        _temp.CreateFile($"quelle/{version}/wwwroot/app.css", "css");
        _temp.CreateFile($"quelle/{version}/MediaTaqqer.runtimeconfig.json", $$$"""{"runtimeOptions":{"frameworks":[{"name":"Microsoft.NETCore.App","version":"{{{runtime}}}"}]}}""");
        change?.Invoke(folder);

        using var stream = new MemoryStream();
        if (OperatingSystem.IsWindows()) ZipFile.CreateFromDirectory(folder, stream);
        else
        {
            using var zipped = new GZipStream(stream, CompressionMode.Compress, leaveOpen: true);
            TarFile.CreateFromDirectory(folder, zipped, includeBaseDirectory: false);
        }

        var archive = stream.ToArray();
        var url = (host ?? Download) + name;
        _answers[url] = archive;
        checksum ??= Convert.ToHexStringLower(SHA256.HashData(archive));
        _answers[$"{Download}{version}/manifest"] = JsonSerializer.SerializeToUtf8Bytes(new
        {
            version, configSchemaVersion = 1, minConfigSchemaVersion = minSchema, assets = new[] { new { fileName = name, sha256 = checksum } }
        });
        _releases.Add(new
        {
            tag_name = $"v{version}", body = "### Neu", draft = false, prerelease = false, published_at = "2026-12-24T12:00:00Z",
            assets = new[]
            {
                new { name, browser_download_url = url, size = archive.Length },
                new { name = ReleaseInstaller.ManifestFile, browser_download_url = $"{Download}{version}/manifest", size = 200 }
            }
        });
    }

    private async Task<AppRelease> GetAsync(string version) => (await _feed.GetReleasesAsync()).Single(r => r.VersionText == version);

    [Fact]
    public async Task Checking_FindsOnlyFinishedNewerVersions()
    {
        Publish("2.4.0");
        Publish("2.10.0");
        Publish("2.6.0");
        _releases.Add(new { tag_name = "v3.0.0", draft = false, prerelease = true });
        _releases.Add(new { tag_name = "irgendwas", draft = false, prerelease = false });
        var checker = new UpdateChecker(_feed, _app);
        Assert.Null(checker.Available);

        await checker.CheckAsync();

        Assert.Equal("2.10.0", checker.Available!.VersionText);
        Assert.Equal(["2.10.0", "2.6.0", "2.4.0"], checker.Releases.Select(r => r.VersionText));
        Assert.Null(new UpdateChecker(_feed, _app with { Version = new Version(2, 10, 0, 0) }).Available);
    }

    [Fact]
    public async Task TheRunningVersion_IsNotAnUpdate()
    {
        Publish("2.5.0");
        var checker = new UpdateChecker(_feed, _app);

        await checker.CheckAsync();

        Assert.Null(checker.Available);
        Assert.NotNull(checker.CheckedAt);
    }

    [Fact]
    public async Task WhenGitHubFails_TheKnownVersionsStay()
    {
        Publish("2.6.0");
        var checker = new UpdateChecker(_feed, _app);
        await checker.CheckAsync();

        _http.Responder = _ => new HttpResponseMessage(HttpStatusCode.Forbidden);
        await checker.CheckAsync();
        Assert.Contains("später", checker.Error);
        Assert.Equal("2.6.0", checker.Available!.VersionText);

        _http.Responder = _ => throw new HttpRequestException("kein Netz");
        await checker.CheckAsync();
        Assert.Contains("nicht erreichbar", checker.Error);
    }

    [Fact]
    public async Task InstallAndActivate_SwitchesAndBack()
    {
        Publish("2.6.0");
        Assert.True(Installer.IsSupported);

        await Installer.InstallAsync(await GetAsync("2.6.0"));
        Assert.Equal("2.5.0", CurrentVersion);
        Assert.Equal(["2.6.0", "2.5.0"], Installer.GetInstalled().Select(r => r.VersionText));
        Assert.True(File.Exists(_temp.Combine("releases/v2.6.0/wwwroot/app.css")));

        await Installer.ActivateAsync(new Version(2, 6, 0));
        Assert.Equal("2.6.0", CurrentVersion);

        await Installer.ActivateAsync(new Version(2, 5, 0));
        Assert.Equal("2.5.0", CurrentVersion);
        Assert.Equal(["v2.5.0", "v2.6.0"], Directory.GetFileSystemEntries(_temp.Combine("releases")).Select(p => Path.GetFileName(p)).Order());
    }

    [Fact]
    public async Task Activating_KeepsThreeVersionsIncludingTheRunningOne()
    {
        foreach (var version in new[] { "2.6.0", "2.7.0", "2.8.0", "2.9.0" }) AddInstalled(version);

        await Installer.ActivateAsync(new Version(2, 9, 0));

        Assert.Equal(["2.9.0", "2.8.0", "2.5.0"], Installer.GetInstalled().Select(r => r.VersionText));
    }

    private async Task AssertRefusedAsync(string expected)
    {
        var error = await Assert.ThrowsAsync<UpdateException>(async () => await Installer.InstallAsync(await GetAsync("2.6.0")));
        Assert.Contains(expected, error.Message);
        Assert.Equal(["v2.5.0"], Directory.GetFileSystemEntries(_temp.Combine("releases")).Select(p => Path.GetFileName(p)));
        Assert.Equal("2.5.0", CurrentVersion);
    }

    [Fact]
    public Task WrongChecksum_IsRefused()
    {
        Publish("2.6.0", checksum: new string('0', 64));
        return AssertRefusedAsync("Prüfsumme stimmt nicht");
    }

    [Fact]
    public Task TooNewDataFormat_IsRefused()
    {
        Publish("2.6.0", minSchema: AppInfo.DataSchema + 1);
        return AssertRefusedAsync("dazwischen");
    }

    [Fact]
    public Task MissingRuntime_IsRefused()
    {
        Publish("2.6.0", runtime: "99.0.0");
        return AssertRefusedAsync(".NET 99");
    }

    [Fact]
    public Task MissingProgram_IsRefused()
    {
        Publish("2.6.0", change: folder => File.Delete(Path.Combine(folder, "MediaTaqqer.dll")));
        return AssertRefusedAsync("fehlt das Programm");
    }

    [Theory]
    [InlineData("http://github.com/")]
    [InlineData("https://example.org/")]
    public Task ForeignAddresses_AreRefused(string host)
    {
        Publish("2.6.0", host: host);
        return AssertRefusedAsync("nicht zu GitHub");
    }

    [Fact]
    public async Task AnArchiveLeavingItsFolder_IsRefused()
    {
        if (OperatingSystem.IsWindows()) return; // dort sind es ZIP-Dateien, die .NET genauso prüft
        Publish("2.6.0");
        using var stream = new MemoryStream();
        using (var zipped = new GZipStream(stream, CompressionMode.Compress, leaveOpen: true))
        using (var writer = new TarWriter(zipped))
        {
            writer.WriteEntry(new PaxTarEntry(TarEntryType.RegularFile, "../../ausbruch.txt") { DataStream = new MemoryStream([1]) });
        }

        _releases.Clear();
        var archive = stream.ToArray();
        var url = Download + "boese-linux-x64.tar.gz";
        _answers[url] = archive;
        _answers[Download + "manifest"] = JsonSerializer.SerializeToUtf8Bytes(new
        {
            version = "2.6.0", configSchemaVersion = 1, minConfigSchemaVersion = 1, assets = new[] { new { fileName = "boese-linux-x64.tar.gz", sha256 = Convert.ToHexString(SHA256.HashData(archive)) } }
        });
        _releases.Add(new
        {
            tag_name = "v2.6.0", draft = false, prerelease = false,
            assets = new[]
            {
                new { name = "boese-linux-x64.tar.gz", browser_download_url = url, size = archive.Length },
                new { name = ReleaseInstaller.ManifestFile, browser_download_url = Download + "manifest", size = 1 }
            }
        });

        await AssertRefusedAsync("ließ sich nicht einrichten");
        Assert.False(File.Exists(_temp.Combine("ausbruch.txt")));
    }

    [Fact]
    public async Task OlderDataFormat_NeedsAMatchingBackupFirst()
    {
        AddInstalled("2.1.0", schema: AppInfo.DataSchema - 1);

        var error = await Assert.ThrowsAsync<UpdateException>(() => Installer.ActivateAsync(new Version(2, 1, 0)));

        Assert.Contains("Sicherung", error.Message);
        Assert.Equal("2.5.0", CurrentVersion);
    }

    [Fact]
    public void OtherLayoutsAndContainers_CannotSwitch()
    {
        Assert.False(new ReleaseInstaller(_http, _feed, _app with { IsContainer = true }, _backups).IsSupported);
        Assert.False(new ReleaseInstaller(_http, _feed, _app with { ProgramDirectory = _temp.Combine("quelle") }, _backups).IsSupported);
        Assert.Empty(new ReleaseInstaller(_http, _feed, _app with { IsContainer = true }, _backups).GetInstalled());
        Assert.True(new ReleaseInstaller(_http, _feed, _app with { ProgramDirectory = _temp.Combine("releases", "v2.5.0") }, _backups).IsSupported);
    }
}
