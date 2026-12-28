using System.Globalization;
using System.Text.Json;
using System.Text;
using MediaTaqqer.Library.MediaTools;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Logging;

namespace MediaTaqqer.Library.Settings;

public class SettingsService
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };
    private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);

    private readonly string _settingsFilePath;
    private readonly ILogger<SettingsService> _logger;
    private readonly SemaphoreSlim _lock = new(1, 1);

    /// <summary>Interner Cache. Wird nie nach außen gegeben, Aufrufer erhalten immer Kopien.</summary>
    private volatile AppSettings? _cachedSettings;

    public event Action? OnSettingsChanged;

    /// <summary>Standard: settings.json in <see cref="AppDataPaths.GetBaseDirectory"/></summary>
    public SettingsService(ILogger<SettingsService>? logger = null)
        : this(GetDefaultSettingsFilePath(), logger)
    {
    }

    /// <summary>Verwendet eine explizite Settings-Datei (z. B. für Tests).</summary>
    public SettingsService(string settingsFilePath, ILogger<SettingsService>? logger = null)
    {
        _settingsFilePath = settingsFilePath;
        _logger = logger ?? NullLogger<SettingsService>.Instance;

        var directory = Path.GetDirectoryName(Path.GetFullPath(settingsFilePath));
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }
    }

    private static string GetDefaultSettingsFilePath()
    {
        return Path.Combine(AppDataPaths.GetBaseDirectory(), "settings.json");
    }

    /// <summary>
    /// Liefert eine KOPIE der aktuellen Einstellungen. Änderungen daran wirken erst nach
    /// <see cref="SaveSettingsAsync"/>, nicht schon beim Bearbeiten.
    /// </summary>
    public async Task<AppSettings> GetSettingsAsync()
    {
        var cached = _cachedSettings;
        if (cached != null)
            return cached.Clone();

        await _lock.WaitAsync();
        try
        {
            if (_cachedSettings != null)
                return _cachedSettings.Clone();

            var loaded = await LoadAsync();
            if (loaded == null)
            {
                // Datei vorübergehend nicht lesbar (gesperrt/keine Rechte): Defaults für diesen Aufruf, aber NICHT
                // cachen - sonst würde ein späteres Speichern die eigentlich vorhandenen Einstellungen überschreiben.
                return CreateDefaults();
            }

            _cachedSettings = loaded;
            return loaded.Clone();
        }
        finally
        {
            _lock.Release();
        }
    }

    /// <summary>
    /// Übernimmt eine Kopie von <paramref name="settings"/> als aktuelle Einstellungen und schreibt sie atomar.
    /// </summary>
    public async Task SaveSettingsAsync(AppSettings settings)
    {
        await _lock.WaitAsync();
        try
        {
            var copy = settings.Clone();
            CategoryMigration.Apply(copy);
            _cachedSettings = copy;
            await SaveInternalAsync(copy);
        }
        finally
        {
            _lock.Release();
        }

        OnSettingsChanged?.Invoke();
    }

    public async Task AddRecentFolderAsync(string folder)
    {
        if (string.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder))
            return;

        var settings = await GetSettingsAsync();
        settings.RecentFolders.Remove(folder);
        settings.RecentFolders.Insert(0, folder);

        if (settings.RecentFolders.Count > 10)
        {
            settings.RecentFolders = settings.RecentFolders.Take(10).ToList();
        }

        await SaveSettingsAsync(settings);
    }

    /// <summary>Sind mkvmerge und mkvpropedit auffindbar? Ohne Angabe gilt der gespeicherte Ordner.</summary>
    public bool IsMkvToolNixInstalled(string? customPath = null)
    {
        var folder = customPath ?? _cachedSettings?.MkvToolNixPath;
        return new[] { "mkvmerge", "mkvpropedit" }
            .All(tool => ToolLocator.FindInFolder(folder, tool) != null || ToolLocator.IsOnPath(tool));
    }

    /// <summary>Ist ExifTool auffindbar? Ohne Angabe gilt der gespeicherte Pfad.</summary>
    public bool IsExifToolInstalled(string? customPath = null) =>
        ToolLocator.FindFile(customPath ?? _cachedSettings?.ExifToolPath) != null || ToolLocator.IsOnPath("exiftool");

    private static AppSettings CreateDefaults()
    {
        var settings = new AppSettings();
        CategoryMigration.Apply(settings);
        return settings;
    }

    /// <summary>
    /// Lädt die Einstellungen von der Platte. Fehlt die Datei, werden Defaults angelegt.
    /// Ist der Inhalt kein gültiges JSON, wird die Datei als Backup gesichert und es werden Defaults geliefert.
    /// Liefert <c>null</c>, wenn die Datei existiert, aber nicht gelesen werden kann.
    /// </summary>
    private async Task<AppSettings?> LoadAsync()
    {
        if (!File.Exists(_settingsFilePath))
        {
            var defaults = CreateDefaults();
            try
            {
                await SaveInternalAsync(defaults);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                _logger.LogWarning(ex, "Standard-Einstellungen konnten nicht nach {Path} geschrieben werden", _settingsFilePath);
            }

            return defaults;
        }

        string json;
        try
        {
            json = await File.ReadAllTextAsync(_settingsFilePath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.LogError(ex, "Einstellungen konnten nicht aus {Path} gelesen werden", _settingsFilePath);
            return null;
        }

        try
        {
            var settings = JsonSerializer.Deserialize<AppSettings>(json);
            if (settings == null)
            {
                throw new JsonException("Die Einstellungsdatei enthält kein Einstellungsobjekt (null).");
            }

            CategoryMigration.Apply(settings);
            return settings;
        }
        catch (JsonException ex)
        {
            var backupPath = BackupCorruptFile();
            _logger.LogError(
                ex,
                "Einstellungsdatei {Path} enthält ungültiges JSON. Sicherung: {Backup}. Es werden Standardwerte geladen.",
                _settingsFilePath,
                backupPath ?? "(Sicherung fehlgeschlagen)");
            return CreateDefaults();
        }
    }

    /// <summary>
    /// Verschiebt die defekte Datei nach settings.json.corrupt.&lt;Zeitstempel&gt;, damit sie nicht
    /// unbemerkt überschrieben wird. Liefert den Backup-Pfad oder <c>null</c>, wenn das nicht möglich war.
    /// </summary>
    private string? BackupCorruptFile()
    {
        var timestamp = DateTime.UtcNow.ToString("yyyyMMddHHmmssfff", CultureInfo.InvariantCulture);
        var backupPath = $"{_settingsFilePath}.corrupt.{timestamp}";
        for (var i = 1; File.Exists(backupPath); i++)
        {
            backupPath = $"{_settingsFilePath}.corrupt.{timestamp}.{i}";
        }

        try
        {
            File.Move(_settingsFilePath, backupPath);
            return backupPath;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.LogError(ex, "Defekte Einstellungsdatei {Path} konnte nicht gesichert werden", _settingsFilePath);
            return null;
        }
    }

    /// <summary>
    /// Schreibt atomar: erst vollständig in settings.json.tmp (inkl. Flush auf den Datenträger), dann
    /// ersetzt <see cref="File.Move(string, string, bool)"/> die Zieldatei. Bei einem Absturz mitten im Schreiben
    /// bleibt die bisherige settings.json intakt.
    /// </summary>
    private async Task SaveInternalAsync(AppSettings settings)
    {
        var json = JsonSerializer.Serialize(settings, JsonOptions);
        var tempPath = _settingsFilePath + ".tmp";

        try
        {
            await using (var stream = new FileStream(
                             tempPath, FileMode.Create, FileAccess.Write, FileShare.None, 4096, useAsync: true))
            {
                await stream.WriteAsync(Utf8NoBom.GetBytes(json));
                await stream.FlushAsync();
                stream.Flush(flushToDisk: true);
            }

            File.Move(tempPath, _settingsFilePath, overwrite: true);
        }
        catch
        {
            TryDeleteTempFile(tempPath);
            throw;
        }
    }

    private void TryDeleteTempFile(string tempPath)
    {
        try
        {
            File.Delete(tempPath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.LogDebug(ex, "Temporäre Einstellungsdatei {Path} konnte nicht gelöscht werden", tempPath);
        }
    }
}
