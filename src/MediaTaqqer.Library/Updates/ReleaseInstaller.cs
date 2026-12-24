using System.Diagnostics;
using System.Formats.Tar;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using MediaTaqqer.Core.FileSystem;
using MediaTaqqer.Library.Backup;
using MediaTaqqer.Library.Settings;

namespace MediaTaqqer.Library.Updates;

/// <summary>Eine Version, die schon entpackt bereitliegt.</summary>
public sealed record InstalledRelease(Version Version, string Path, int DataSchema)
{
    public string VersionText => Version.ToString(3);
}

/// <summary>
/// Richtet Versionen ohne Docker ein. Das geht nur mit diesem Aufbau: <c>releases/v2.5.0</c> je Version und daneben die
/// Verknüpfung <c>current</c>, aus der MediaTaqqer gestartet wird. Aufbau nach dem Vorbild von ComicBäqqer (FileSystemReleaseStore).
/// </summary>
public sealed class ReleaseInstaller(IHttpClientFactory httpClientFactory, ReleaseFeed feed, AppInfo app, BackupService backups)
{
    public const string ManifestFile = "release-manifest.json";

    private const string ReleasesFolder = "releases";
    private const string CurrentLink = "current";
    private const string PartialExtension = ".partial";
    private const string ProgramFile = "MediaTaqqer.dll";
    private const int KeptReleases = 3;

    private static readonly TimeSpan DownloadTimeout = TimeSpan.FromMinutes(15);

    private readonly string? _root = app.IsContainer ? null : FindRoot(app.ProgramDirectory);

    /// <summary>Kann MediaTaqqer die Version selbst wechseln?</summary>
    public bool IsSupported => _root != null;

    private string ReleasesPath => Path.Combine(_root ?? throw new UpdateException("Diese Installation kann die Version nicht selbst wechseln."), ReleasesFolder);

    /// <summary>Der Ordner über <c>releases</c>, egal ob MediaTaqqer über die Verknüpfung oder direkt gestartet wurde.</summary>
    private static string? FindRoot(string programDirectory)
    {
        var directory = PathText.Normalize(programDirectory);
        var parent = Path.GetDirectoryName(directory);
        if (parent == null) return null;

        var root = Path.GetFileName(directory) == CurrentLink ? parent : Path.GetFileName(parent) == ReleasesFolder ? Path.GetDirectoryName(parent) : null;
        return root != null && Directory.Exists(Path.Combine(root, ReleasesFolder)) && new DirectoryInfo(Path.Combine(root, CurrentLink)).LinkTarget != null ? root : null;
    }

    /// <summary>Vorhandene Versionen, neueste zuerst.</summary>
    public IReadOnlyList<InstalledRelease> GetInstalled()
    {
        if (!IsSupported) return [];
        return Directory.EnumerateDirectories(ReleasesPath)
            .Select(path => (Path: path, Version: Path.GetFileName(path).StartsWith('v') ? ReleaseFeed.ParseVersion(Path.GetFileName(path)) : null))
            .Where(r => r.Version != null && File.Exists(Path.Combine(r.Path, ProgramFile)))
            .Select(r => new InstalledRelease(r.Version!, r.Path, ReadSchema(r.Path)))
            .OrderByDescending(r => r.Version)
            .ToList();
    }

    /// <summary>Lädt eine Version, prüft sie und legt sie bereit. Umgeschaltet wird erst mit <see cref="Activate"/>.</summary>
    /// <exception cref="UpdateException"/>
    public async Task InstallAsync(AppRelease release, IProgress<int>? progress = null, CancellationToken ct = default)
    {
        var target = Path.Combine(ReleasesPath, $"v{release.VersionText}");
        if (GetInstalled().Any(r => r.Path == target)) return;

        var manifest = await feed.GetManifestAsync(release, ct);
        if (manifest.MinConfigSchemaVersion > AppInfo.DataSchema)
        {
            throw new UpdateException($"Version {release.VersionText} kann die Daten dieser Version nicht direkt übernehmen. Bitte zuerst auf eine Version dazwischen aktualisieren.");
        }

        var suffix = OperatingSystem.IsWindows() ? "-win-x64.zip" : "-linux-x64.tar.gz";
        var asset = release.Assets.FirstOrDefault(a => a.Name.EndsWith(suffix, StringComparison.Ordinal))
            ?? throw new UpdateException($"Version {release.VersionText} gibt es nicht für dieses System.");
        var checksum = manifest.Assets.FirstOrDefault(a => a.FileName == asset.Name)?.Sha256
            ?? throw new UpdateException($"Für {asset.Name} fehlt die Prüfsumme.");

        var archive = target + suffix + PartialExtension;
        var unpacked = target + PartialExtension;
        try
        {
            await DownloadAsync(asset, archive, checksum, progress, ct);
            if (Directory.Exists(unpacked)) Directory.Delete(unpacked, recursive: true);
            Directory.CreateDirectory(unpacked);
            await UnpackAsync(archive, unpacked, ct);
            CheckProgram(unpacked, release);
            await File.WriteAllTextAsync(Path.Combine(unpacked, ManifestFile), JsonSerializer.Serialize(manifest, JsonSerializerOptions.Web), ct);

            if (Directory.Exists(target)) Directory.Delete(target, recursive: true); // ohne Programmdatei, also Reste
            Directory.Move(unpacked, target);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or HttpRequestException || (ex is OperationCanceledException && !ct.IsCancellationRequested))
        {
            throw new UpdateException($"Version {release.VersionText} ließ sich nicht einrichten: {ex.Message}", ex);
        }
        finally
        {
            TryDelete(archive);
            TryDelete(unpacked);
        }
    }

    private async Task DownloadAsync(ReleaseAsset asset, string path, string checksum, IProgress<int>? progress, CancellationToken ct)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(DownloadTimeout);
        using var response = await ReleaseFeed.SendAsync(httpClientFactory, asset.Url, limit.Token);
        await using var source = await response.Content.ReadAsStreamAsync(limit.Token);
        await using var target = new FileStream(path, FileMode.Create, FileAccess.ReadWrite);
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var buffer = new byte[128 * 1024];
        long done = 0;
        int read;
        while ((read = await source.ReadAsync(buffer, limit.Token)) > 0)
        {
            done += read;
            if (done > asset.SizeBytes) throw new UpdateException("Der Download ist größer als angekündigt und wurde verworfen.");
            hash.AppendData(buffer, 0, read);
            await target.WriteAsync(buffer.AsMemory(0, read), limit.Token);
            progress?.Report((int)(done * 90 / asset.SizeBytes)); // der Rest entfällt aufs Entpacken
        }

        if (!Convert.ToHexString(hash.GetHashAndReset()).Equals(checksum, StringComparison.OrdinalIgnoreCase))
        {
            throw new UpdateException("Der Download ist beschädigt, die Prüfsumme stimmt nicht. Es wurde nichts geändert.");
        }
    }

    /// <summary>.NET lehnt dabei selbst alles ab, was aus dem Zielordner herausführt.</summary>
    private static async Task UnpackAsync(string archive, string target, CancellationToken ct)
    {
        if (OperatingSystem.IsWindows())
        {
            await ZipFile.ExtractToDirectoryAsync(archive, target, ct);
            return;
        }

        await using var stream = File.OpenRead(archive);
        await using var unzipped = new GZipStream(stream, CompressionMode.Decompress);
        await TarFile.ExtractToDirectoryAsync(unzipped, target, overwriteFiles: false, ct);
    }

    private static void CheckProgram(string path, AppRelease release)
    {
        if (!File.Exists(Path.Combine(path, ProgramFile))) throw new UpdateException($"Im Archiv von Version {release.VersionText} fehlt das Programm.");

        // Ohne passendes .NET startet die neue Version nicht, und dann gibt es auch keine Oberfläche mehr zum Zurückschalten
        var configPath = Path.Combine(path, Path.ChangeExtension(ProgramFile, ".runtimeconfig.json"));
        if (!File.Exists(configPath)) return;
        using var config = JsonDocument.Parse(File.ReadAllText(configPath));
        var needed = config.RootElement.GetProperty("runtimeOptions").TryGetProperty("frameworks", out var frameworks)
            ? frameworks.EnumerateArray().Select(f => f.GetProperty("version").GetString()?.Split('.')[0]).FirstOrDefault()
            : null;
        if (int.TryParse(needed, out var major) && major > Environment.Version.Major)
        {
            throw new UpdateException($"Version {release.VersionText} braucht .NET {major}. Bitte zuerst die ASP.NET Core Runtime {major} installieren.");
        }
    }

    /// <summary>Lässt <c>current</c> auf eine vorhandene Version zeigen. Sie läuft nach dem nächsten Start.</summary>
    /// <exception cref="UpdateException"/>
    public async Task ActivateAsync(Version version, CancellationToken ct = default)
    {
        var release = GetInstalled().FirstOrDefault(r => r.Version == version) ?? throw new UpdateException($"Version {version} ist nicht mehr vorhanden.");
        var schema = backups.Pending?.DataSchema ?? AppInfo.DataSchema;
        if (release.DataSchema < schema)
        {
            throw new UpdateException($"Version {release.VersionText} versteht die heutigen Daten nicht. Merke zuerst eine Sicherung aus dieser Version zum Wiederherstellen vor.");
        }

        var link = Path.Combine(_root!, CurrentLink);
        try
        {
            if (OperatingSystem.IsWindows()) await SwitchJunctionAsync(link, release.Path, ct);
            else
            {
                var next = link + ".next";
                File.Delete(next);
                File.CreateSymbolicLink(next, Path.Combine(ReleasesFolder, Path.GetFileName(release.Path)));
                // In einem Schritt, es gibt also immer ein gültiges current. File.Move kann das bei Links auf Ordner nicht
                if (Rename(next, link) != 0) throw new IOException(Marshal.GetLastPInvokeErrorMessage());
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new UpdateException($"Die Version ließ sich nicht umschalten: {ex.Message}", ex);
        }

        RemoveOldReleases(release);
    }

    [DllImport("libc", EntryPoint = "rename", SetLastError = true)]
    private static extern int Rename([MarshalAs(UnmanagedType.LPUTF8Str)] string from, [MarshalAs(UnmanagedType.LPUTF8Str)] string to);

    /// <summary>Symbolische Links brauchen unter Windows besondere Rechte, Verzeichnisverbindungen nicht. .NET kann sie nicht anlegen.</summary>
    private static async Task SwitchJunctionAsync(string link, string target, CancellationToken ct)
    {
        var next = link + ".next";
        if (Directory.Exists(next)) Directory.Delete(next); // nur die Verbindung, nicht ihr Ziel
        using (var process = Process.Start(new ProcessStartInfo("cmd.exe", $"/d /c mklink /J \"{next}\" \"{target}\"") { CreateNoWindow = true, UseShellExecute = false })
                             ?? throw new UpdateException("Die Verknüpfung ließ sich nicht anlegen."))
        {
            await process.WaitForExitAsync(ct);
            if (process.ExitCode != 0) throw new UpdateException("Die Verknüpfung ließ sich nicht anlegen.");
        }

        var previous = link + ".previous";
        if (Directory.Exists(previous)) Directory.Delete(previous);
        Directory.Move(link, previous);
        try
        {
            Directory.Move(next, link);
        }
        catch
        {
            Directory.Move(previous, link);
            throw;
        }

        Directory.Delete(previous);
    }

    /// <summary>Die laufende und die gewählte Version bleiben immer.</summary>
    private void RemoveOldReleases(InstalledRelease active)
    {
        var running = new Version(app.Version.Major, app.Version.Minor, app.Version.Build);
        foreach (var old in GetInstalled().Where(r => r.Version != active.Version && r.Version != running).Skip(KeptReleases - 2)) TryDelete(old.Path);
    }

    private static int ReadSchema(string path)
    {
        try
        {
            return JsonSerializer.Deserialize<ReleaseManifest>(File.ReadAllText(Path.Combine(path, ManifestFile)), JsonSerializerOptions.Web)?.ConfigSchemaVersion ?? 1;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return 1; // von Hand entpackt
        }
    }

    private static void TryDelete(string path)
    {
        try
        {
            if (Directory.Exists(path)) Directory.Delete(path, recursive: true);
            else File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Reste stören nicht, der nächste Versuch räumt sie weg
        }
    }
}
