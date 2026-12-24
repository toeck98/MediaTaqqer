using System.Globalization;
using System.IO.Compression;
using System.Text.Json;
using MediaTaqqer.Library.Data;
using MediaTaqqer.Library.Settings;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace MediaTaqqer.Library.Backup;

/// <summary>
/// Sichert Einstellungen, Profile und Verlauf als ZIP-Datei im Datenordner und spielt sie wieder ein. Das Passwort und die
/// gemerkten Online-Daten gehören nicht dazu. Eine Sicherung wird immer erst beim nächsten Start eingespielt, bevor etwas
/// die Daten benutzt. Idee nach dem Vorbild von ComicBäqqer (SnapshotBackupService).
/// </summary>
public sealed class BackupService(string dataDirectory, AppInfo app, AppDatabase database, TimeProvider? clock = null, ILogger<BackupService>? logger = null)
{
    public const string FolderName = "backups";

    private const string SettingsFile = "settings.json";
    private const string PresetFolder = "presets";
    private const string ManifestFile = "backup.json";

    /// <summary>Mit welcher Version die Daten zuletzt benutzt wurden.</summary>
    private const string LastVersionFile = "last-version";
    private const string PendingFile = "restore-pending.zip";
    private const string RestoreFolder = "restore.tmp";
    private const string PartialExtension = ".partial";

    /// <summary>So viele Sicherungen bleiben je Anlass. Von Hand angelegte löscht nur der Nutzer.</summary>
    private static readonly Dictionary<BackupReason, int> Kept = new()
    {
        [BackupReason.Daily] = 7, [BackupReason.VersionChange] = 5, [BackupReason.BeforeRestore] = 3
    };

    private readonly TimeProvider _clock = clock ?? TimeProvider.System;
    private readonly ILogger _logger = logger ?? NullLogger<BackupService>.Instance;
    private readonly Lock _lock = new();

    private string Folder => Path.Combine(dataDirectory, FolderName);
    private string PendingPath => Path.Combine(dataDirectory, PendingFile);

    /// <summary>Was beim Start schiefging, für die Anzeige.</summary>
    public string? StartProblem { get; private set; }

    /// <summary>Die Sicherung, die der nächste Start einspielt.</summary>
    public BackupManifest? Pending => ReadManifest(PendingPath);

    /// <summary>Alle lesbaren Sicherungen, neueste zuerst.</summary>
    public IReadOnlyList<BackupInfo> GetBackups()
    {
        if (!Directory.Exists(Folder)) return [];
        return new DirectoryInfo(Folder).EnumerateFiles("*.zip")
            .Select(f => ReadManifest(f.FullName) is { } manifest ? new BackupInfo(f.Name, f.Length, manifest) : null)
            .OfType<BackupInfo>()
            .OrderByDescending(b => b.Manifest.CreatedAt)
            .ToList();
    }

    /// <summary>
    /// Muss beim Start laufen, bevor etwas Einstellungen oder Datenbank öffnet: spielt eine vorgemerkte Sicherung ein und
    /// sichert die Daten, bevor eine andere Version sie zum ersten Mal benutzt.
    /// </summary>
    /// <exception cref="IOException">Eine geprüfte Sicherung ließ sich nicht vollständig einspielen. Der nächste Start versucht es erneut.</exception>
    public void PrepareStart()
    {
        var lastVersionPath = Path.Combine(dataDirectory, LastVersionFile);
        var lastVersion = File.Exists(lastVersionPath) ? File.ReadAllText(lastVersionPath).Trim() : string.Empty;
        if (File.Exists(PendingPath)) RestorePending(lastVersion);
        else if (lastVersion != app.VersionText && File.Exists(Path.Combine(dataDirectory, SettingsFile)))
        {
            try
            {
                Create(BackupReason.VersionChange, lastVersion);
            }
            catch (BackupException ex)
            {
                // Lieber ohne Sicherung laufen als gar nicht, aber sichtbar
                StartProblem = $"Vor dem Versionswechsel gelang keine Sicherung: {ex.Message}";
                _logger.LogError(ex, "Vor dem Versionswechsel gelang keine Sicherung");
            }
        }

        if (lastVersion == app.VersionText) return;
        Directory.CreateDirectory(dataDirectory);
        File.WriteAllText(lastVersionPath, app.VersionText);
    }

    /// <summary>Legt die tägliche Sicherung an, wenn die letzte lange genug her ist.</summary>
    /// <exception cref="BackupException"/>
    public void CreateDaily()
    {
        // Der Dienst sieht zweimal am Tag nach. Etwas weniger als ein Tag, damit sich der Zeitpunkt nicht verschiebt
        var isRecent = GetBackups().Any(b => b.Manifest.Reason == BackupReason.Daily && _clock.GetUtcNow() - b.Manifest.CreatedAt < TimeSpan.FromHours(20));
        if (!isRecent) Create(BackupReason.Daily);
    }

    /// <exception cref="BackupException">Die Sicherung ist nicht vollständig und wurde verworfen.</exception>
    public BackupInfo Create(BackupReason reason) => Create(reason, app.VersionText);

    private BackupInfo Create(BackupReason reason, string version)
    {
        lock (_lock)
        {
            var now = _clock.GetUtcNow();
            var manifest = new BackupManifest(version, AppInfo.DataSchema, reason, now);
            var name = $"mediataqqer-{now.ToString("yyyyMMdd-HHmmss-fff", CultureInfo.InvariantCulture)}-{reason.ToString().ToLowerInvariant()}.zip";
            var path = Path.Combine(Folder, name);
            var copyPath = path + ".db" + PartialExtension;
            try
            {
                Directory.CreateDirectory(Folder);
                foreach (var leftover in Directory.EnumerateFiles(Folder, "*" + PartialExtension)) File.Delete(leftover);

                var hasDatabase = database.CopyTo(copyPath);
                if (hasDatabase && !AppDatabase.IsIntact(copyPath)) throw new BackupException("Die Datenbank ist beschädigt.");

                WriteArchive(path + PartialExtension, manifest, hasDatabase ? copyPath : null);
                File.Move(path + PartialExtension, path);
                _logger.LogInformation("Sicherung {Name} angelegt", name);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SqliteException)
            {
                throw new BackupException($"Die Sicherung ließ sich nicht schreiben: {ex.Message}", ex);
            }
            finally
            {
                TryDelete(copyPath);
                TryDelete(path + PartialExtension);
            }

            Purge();
            return new BackupInfo(name, new FileInfo(path).Length, manifest);
        }
    }

    private void WriteArchive(string path, BackupManifest manifest, string? databasePath)
    {
        // In den Einstellungen stehen Schlüssel, deshalb nur für den eigenen Benutzer lesbar
        var options = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write };
        if (!OperatingSystem.IsWindows()) options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;

        using var stream = new FileStream(path, options);
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            using (var entry = archive.CreateEntry(ManifestFile).Open()) JsonSerializer.Serialize(entry, manifest);

            var settingsPath = Path.Combine(dataDirectory, SettingsFile);
            if (File.Exists(settingsPath)) archive.CreateEntryFromFile(settingsPath, SettingsFile);
            if (databasePath != null) archive.CreateEntryFromFile(databasePath, AppDatabase.FileName);

            var presets = Path.Combine(dataDirectory, PresetFolder);
            if (!Directory.Exists(presets)) return;
            foreach (var preset in Directory.EnumerateFiles(presets, "*.json")) archive.CreateEntryFromFile(preset, $"{PresetFolder}/{Path.GetFileName(preset)}");
        }

        stream.Flush(flushToDisk: true);
    }

    private void Purge()
    {
        foreach (var group in GetBackups().GroupBy(b => b.Manifest.Reason))
        {
            if (!Kept.TryGetValue(group.Key, out var count)) continue;
            foreach (var old in group.Skip(count)) TryDelete(Path.Combine(Folder, old.FileName));
        }
    }

    /// <exception cref="BackupException"/>
    public void Delete(string fileName)
    {
        try
        {
            File.Delete(GetPath(fileName));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new BackupException($"Die Sicherung ließ sich nicht löschen: {ex.Message}", ex);
        }
    }

    /// <summary>Merkt eine Sicherung für den nächsten Start vor.</summary>
    /// <exception cref="BackupException">Die Sicherung fehlt, ist beschädigt oder stammt von einer neueren Version.</exception>
    public void ScheduleRestore(string fileName)
    {
        lock (_lock)
        {
            var path = GetPath(fileName);
            try
            {
                using (Unpack(path)) { }
                File.Copy(path, PendingPath + PartialExtension, overwrite: true);
                File.Move(PendingPath + PartialExtension, PendingPath, overwrite: true);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                throw new BackupException($"Die Sicherung ließ sich nicht vormerken: {ex.Message}", ex);
            }
        }
    }

    public void CancelRestore() => TryDelete(PendingPath);

    /// <summary>Nur was wirklich in der Liste steht. So führt kein Name aus dem Ordner heraus.</summary>
    private string GetPath(string fileName) => GetBackups().Any(b => b.FileName == fileName)
        ? Path.Combine(Folder, fileName)
        : throw new BackupException("Diese Sicherung gibt es nicht mehr.");

    private void RestorePending(string lastVersion)
    {
        try
        {
            using var content = Unpack(PendingPath);
            if (File.Exists(Path.Combine(dataDirectory, SettingsFile))) Create(BackupReason.BeforeRestore, lastVersion);
            Replace(content.Path);
            _logger.LogInformation("Sicherung vom {CreatedAt} eingespielt", content.Manifest.CreatedAt);
        }
        catch (BackupException ex)
        {
            // Noch ist nichts ersetzt, also mit den bisherigen Daten weiter
            StartProblem = $"Die Sicherung wurde nicht eingespielt: {ex.Message}";
            _logger.LogError(ex, "Die vorgemerkte Sicherung wurde nicht eingespielt");
        }

        File.Delete(PendingPath);
    }

    /// <summary>Unterbrochen fängt das beim nächsten Start von vorn an, denn die Vormerkung verschwindet erst danach.</summary>
    private void Replace(string source)
    {
        if (File.Exists(Path.Combine(source, SettingsFile))) File.Move(Path.Combine(source, SettingsFile), Path.Combine(dataDirectory, SettingsFile), overwrite: true);
        if (File.Exists(Path.Combine(source, AppDatabase.FileName))) database.ReplaceWith(Path.Combine(source, AppDatabase.FileName));

        var presets = Path.Combine(dataDirectory, PresetFolder);
        if (Directory.Exists(presets))
        {
            foreach (var preset in Directory.EnumerateFiles(presets, "*.json")) File.Delete(preset);
        }

        if (!Directory.Exists(Path.Combine(source, PresetFolder))) return;
        Directory.CreateDirectory(presets);
        foreach (var preset in Directory.EnumerateFiles(Path.Combine(source, PresetFolder))) File.Move(preset, Path.Combine(presets, Path.GetFileName(preset)), overwrite: true);
    }

    /// <summary>Entpackt und prüft eine Sicherung in einem Nebenordner, der beim Freigeben verschwindet.</summary>
    private UnpackedBackup Unpack(string path)
    {
        var manifest = ReadManifest(path) ?? throw new BackupException("Die Datei ist keine lesbare Sicherung.");
        if (manifest.DataSchema > AppInfo.DataSchema) throw new BackupException($"Die Sicherung stammt von der neueren Version {manifest.Version}. Bitte zuerst aktualisieren.");

        var content = new UnpackedBackup(Path.Combine(dataDirectory, RestoreFolder), manifest);
        try
        {
            content.Clear();
            ZipFile.ExtractToDirectory(path, content.Path);

            var settingsPath = Path.Combine(content.Path, SettingsFile);
            if (File.Exists(settingsPath) && JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(settingsPath)) == null) throw new BackupException("Die Einstellungen in der Sicherung sind leer.");

            var databasePath = Path.Combine(content.Path, AppDatabase.FileName);
            if (File.Exists(databasePath) && !AppDatabase.IsIntact(databasePath)) throw new BackupException("Die Datenbank in der Sicherung ist beschädigt.");
            return content;
        }
        catch (Exception ex)
        {
            content.Dispose();
            if (ex is IOException or UnauthorizedAccessException or InvalidDataException or JsonException) throw new BackupException($"Die Sicherung ist nicht lesbar: {ex.Message}", ex);
            throw;
        }
    }

    private sealed record UnpackedBackup(string Path, BackupManifest Manifest) : IDisposable
    {
        public void Clear()
        {
            if (Directory.Exists(Path)) Directory.Delete(Path, recursive: true);
        }

        public void Dispose()
        {
            try
            {
                Clear();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Der nächste Versuch räumt den Ordner auf
            }
        }
    }

    private static BackupManifest? ReadManifest(string path)
    {
        try
        {
            if (!File.Exists(path)) return null;
            using var archive = ZipFile.OpenRead(path);
            using var entry = archive.GetEntry(ManifestFile)?.Open();
            return entry == null ? null : JsonSerializer.Deserialize<BackupManifest>(entry);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or JsonException)
        {
            return null;
        }
    }

    private void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.LogWarning(ex, "{Path} ließ sich nicht löschen", path);
        }
    }
}
