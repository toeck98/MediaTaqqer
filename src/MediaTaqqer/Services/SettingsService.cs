using System.Text.Json;
using MediaTaqqer.Models;

namespace MediaTaqqer.Services;

public class SettingsService
{
    private readonly string _settingsFilePath;
    private AppSettings? _cachedSettings;
    private readonly SemaphoreSlim _lock = new(1, 1);

    public event Action? OnSettingsChanged;

    public SettingsService()
    {
        var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        var dir = Path.Combine(appData, "MediaTaqqer");
        if (!Directory.Exists(dir))
        {
            Directory.CreateDirectory(dir);
        }
        _settingsFilePath = Path.Combine(dir, "settings.json");
    }

    public async Task<AppSettings> GetSettingsAsync()
    {
        if (_cachedSettings != null)
            return _cachedSettings;

        await _lock.WaitAsync();
        try
        {
            if (_cachedSettings != null)
                return _cachedSettings;

            if (File.Exists(_settingsFilePath))
            {
                var json = await File.ReadAllTextAsync(_settingsFilePath);
                _cachedSettings = JsonSerializer.Deserialize<AppSettings>(json) ?? new AppSettings();
            }
            else
            {
                _cachedSettings = new AppSettings();
                await SaveInternalAsync(_cachedSettings);
            }

            return _cachedSettings;
        }
        catch
        {
            _cachedSettings = new AppSettings();
            return _cachedSettings;
        }
        finally
        {
            _lock.Release();
        }
    }

    public async Task SaveSettingsAsync(AppSettings settings)
    {
        await _lock.WaitAsync();
        try
        {
            _cachedSettings = settings;
            await SaveInternalAsync(settings);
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

    public bool IsMkvToolNixInstalled(string? customPath = null)
    {
        var path = customPath ?? _cachedSettings?.MkvToolNixPath ?? @"C:\Program Files\MKVToolNix";
        if (string.IsNullOrWhiteSpace(path)) return false;

        var mkvmerge = Path.Combine(path, "mkvmerge.exe");
        var mkvpropedit = Path.Combine(path, "mkvpropedit.exe");

        return File.Exists(mkvmerge) || File.Exists(mkvpropedit);
    }

    public bool IsExifToolInstalled(string? customPath = null)
    {
        var path = customPath ?? _cachedSettings?.ExifToolPath ?? @"tools\exiftool.exe";
        if (string.IsNullOrWhiteSpace(path)) return false;

        if (File.Exists(path)) return true;

        var localToolsPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, path);
        return File.Exists(localToolsPath);
    }

    private async Task SaveInternalAsync(AppSettings settings)
    {
        var json = JsonSerializer.Serialize(settings, new JsonSerializerOptions { WriteIndented = true });
        await File.WriteAllTextAsync(_settingsFilePath, json);
    }
}

