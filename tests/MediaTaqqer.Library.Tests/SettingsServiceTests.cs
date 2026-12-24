using System.Text.Json;
using MediaTaqqer.Core.Naming;
using MediaTaqqer.Library.Settings;
using Microsoft.Extensions.Logging;
using Xunit;

namespace MediaTaqqer.Library.Tests;

/// <summary>Hermetische Tests: jede Instanz arbeitet mit einer eigenen settings.json in einem Temp-Verzeichnis.</summary>
public class SettingsServiceTests
{
    private sealed class CapturingLogger : ILogger<SettingsService>
    {
        public List<(LogLevel Level, string Message, Exception? Exception)> Entries { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            Entries.Add((logLevel, formatter(state, exception), exception));
        }
    }

    private static string SettingsPath(TempDirectory temp) => temp.Combine("settings.json");

    private static AppSettings ReadFromDisk(string path) =>
        JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(path))!;

    // ---------- Klonen ----------

    [Fact]
    public void AppSettingsClone_CreatesIndependentCopyIncludingRecentFolders()
    {
        var original = new AppSettings { TmdbApiKey = "key", RecentFolders = ["a", "b"] };

        var copy = original.Clone();
        copy.TmdbApiKey = "changed";
        copy.RecentFolders.Add("c");
        copy.RecentFolders[0] = "x";

        Assert.Equal("key", original.TmdbApiKey);
        Assert.Equal(new[] { "a", "b" }, original.RecentFolders.ToArray());
        Assert.Equal(new[] { "x", "b", "c" }, copy.RecentFolders.ToArray());
    }

    [Fact]
    public async Task GetSettingsAsync_ReturnsCopy_ChangesDoNotAffectGlobalSettingsBeforeSave()
    {
        using var temp = new TempDirectory();
        var service = new SettingsService(SettingsPath(temp));

        var editing = await service.GetSettingsAsync();
        editing.TmdbApiKey = "ungespeichert";
        editing.IsDarkMode = false;
        editing.RecentFolders.Add("/irgendwo");

        var other = await service.GetSettingsAsync();

        Assert.NotSame(editing, other);
        Assert.Equal(string.Empty, other.TmdbApiKey);
        Assert.True(other.IsDarkMode);
        Assert.Empty(other.RecentFolders);
        // Auch auf der Platte nichts Ungespeichertes
        Assert.Equal(string.Empty, ReadFromDisk(SettingsPath(temp)).TmdbApiKey);
    }

    [Fact]
    public async Task SaveSettingsAsync_AppliesChanges_AndStoresCopyOfPassedObject()
    {
        using var temp = new TempDirectory();
        var service = new SettingsService(SettingsPath(temp));

        var edited = await service.GetSettingsAsync();
        edited.TmdbApiKey = "gespeichert";
        await service.SaveSettingsAsync(edited);

        // Nachträgliche Änderung am übergebenen Objekt darf den Service-Zustand nicht mehr verändern
        edited.TmdbApiKey = "nachträglich-geändert";

        var reloaded = await service.GetSettingsAsync();
        Assert.Equal("gespeichert", reloaded.TmdbApiKey);
        Assert.Equal("gespeichert", ReadFromDisk(SettingsPath(temp)).TmdbApiKey);
    }

    [Fact]
    public async Task SaveSettingsAsync_RaisesOnSettingsChanged()
    {
        using var temp = new TempDirectory();
        var service = new SettingsService(SettingsPath(temp));
        var raised = 0;
        service.OnSettingsChanged += () => raised++;

        await service.SaveSettingsAsync(new AppSettings());

        Assert.Equal(1, raised);
    }

    [Fact]
    public async Task AddRecentFolderAsync_PutsFolderFirstAndKeepsAtMostTen()
    {
        using var temp = new TempDirectory();
        var service = new SettingsService(SettingsPath(temp));
        var folders = Enumerable.Range(1, 12).Select(i => temp.Combine($"ordner{i}")).ToList();
        folders.ForEach(f => Directory.CreateDirectory(f));

        foreach (var folder in folders)
        {
            await service.AddRecentFolderAsync(folder);
        }
        await service.AddRecentFolderAsync(folders[5]); // bereits enthalten -> nach vorne, nicht doppelt

        var settings = await service.GetSettingsAsync();
        Assert.Equal(10, settings.RecentFolders.Count);
        Assert.Equal(folders[5], settings.RecentFolders[0]);
        Assert.Single(settings.RecentFolders, f => f == folders[5]);
        Assert.Equal(settings.RecentFolders, ReadFromDisk(SettingsPath(temp)).RecentFolders);
    }

    // ---------- Laden / Defaults ----------

    [Fact]
    public async Task GetSettingsAsync_MissingFile_CreatesFileWithDefaults()
    {
        using var temp = new TempDirectory();
        var path = Path.Combine(temp.Path, "unterordner", "settings.json"); // Ordner existiert noch nicht

        var service = new SettingsService(path);
        var settings = await service.GetSettingsAsync();

        Assert.Equal("de-DE", settings.TmdbLanguage);
        Assert.True(File.Exists(path));
    }

    [Fact]
    public async Task GetSettingsAsync_ValidFile_IsLoaded()
    {
        using var temp = new TempDirectory();
        var path = temp.CreateFile("settings.json", """{ "TmdbApiKey": "abc", "IsDarkMode": false }""");

        var settings = await new SettingsService(path).GetSettingsAsync();

        Assert.Equal("abc", settings.TmdbApiKey);
        Assert.False(settings.IsDarkMode);
    }

    // ---------- Atomares Schreiben ----------

    [Fact]
    public async Task SaveSettingsAsync_WritesViaTempFileAndLeavesNoTempFileBehind()
    {
        using var temp = new TempDirectory();
        var path = SettingsPath(temp);
        var service = new SettingsService(path);

        await service.SaveSettingsAsync(new AppSettings { TmdbApiKey = "v1" });
        await service.SaveSettingsAsync(new AppSettings { TmdbApiKey = "v2" }); // ersetzt bestehende Datei

        Assert.False(File.Exists(path + ".tmp"));
        Assert.Equal("v2", ReadFromDisk(path).TmdbApiKey);
        Assert.Equal(new[] { "settings.json" }, Directory.GetFiles(temp.Path).Select(f => Path.GetFileName(f)).ToArray());
    }

    [Fact]
    public async Task SaveSettingsAsync_WhenTempFileCannotBeWritten_KeepsPreviousSettingsFileIntact()
    {
        using var temp = new TempDirectory();
        var path = SettingsPath(temp);
        var service = new SettingsService(path);
        await service.SaveSettingsAsync(new AppSettings { TmdbApiKey = "intakt" });
        var before = File.ReadAllText(path);

        // Ein Verzeichnis am Platz der Temp-Datei lässt das Schreiben scheitern (wie ein Absturz vor dem Austausch)
        Directory.CreateDirectory(path + ".tmp");

        await Assert.ThrowsAnyAsync<Exception>(
            () => service.SaveSettingsAsync(new AppSettings { TmdbApiKey = "kaputt" }));

        Assert.Equal(before, File.ReadAllText(path));
        Assert.Equal("intakt", ReadFromDisk(path).TmdbApiKey);
    }

    [Fact]
    public async Task SaveSettingsAsync_WritesUtf8WithoutBom()
    {
        using var temp = new TempDirectory();
        var path = SettingsPath(temp);

        await new SettingsService(path).SaveSettingsAsync(new AppSettings { TmdbApiKey = "ä" });

        var bytes = File.ReadAllBytes(path);
        Assert.False(bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF);
        Assert.Equal("ä", ReadFromDisk(path).TmdbApiKey);
    }

    // ---------- Korruptes JSON ----------

    [Theory]
    [InlineData("{ das ist kein json")]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("null")]
    [InlineData("[1, 2, 3]")]
    [InlineData("""{ "IsDarkMode": "ja bitte" }""")]
    public async Task GetSettingsAsync_CorruptJson_BacksUpFileAndLoadsDefaults(string corruptContent)
    {
        using var temp = new TempDirectory();
        var path = temp.CreateFile("settings.json", corruptContent);
        var logger = new CapturingLogger();
        var service = new SettingsService(path, logger);

        var settings = await service.GetSettingsAsync();

        // Sichere Defaults
        Assert.Equal("de-DE", settings.TmdbLanguage);
        Assert.True(settings.IsDarkMode);
        Assert.Empty(settings.RecentFolders);

        // Originalinhalt ist als settings.json.corrupt.<timestamp> erhalten
        var backup = Assert.Single(Directory.GetFiles(temp.Path, "settings.json.corrupt.*"));
        Assert.Equal(corruptContent, File.ReadAllText(backup));

        // Fehler wurde protokolliert
        var error = Assert.Single(logger.Entries, e => e.Level == LogLevel.Error);
        Assert.IsAssignableFrom<JsonException>(error.Exception);
        Assert.Contains("ungültiges JSON", error.Message);
    }

    [Fact]
    public async Task GetSettingsAsync_CorruptJson_IsNotSilentlyOverwrittenBySubsequentSave()
    {
        using var temp = new TempDirectory();
        var path = temp.CreateFile("settings.json", "{ kaputt");
        var service = new SettingsService(path);

        var settings = await service.GetSettingsAsync();
        settings.TmdbApiKey = "neu";
        await service.SaveSettingsAsync(settings);

        // Neue, gültige Datei ... und die defekte Originaldatei bleibt als Backup erhalten
        Assert.Equal("neu", ReadFromDisk(path).TmdbApiKey);
        var backup = Assert.Single(Directory.GetFiles(temp.Path, "settings.json.corrupt.*"));
        Assert.Equal("{ kaputt", File.ReadAllText(backup));
    }

    [Fact]
    public async Task GetSettingsAsync_CorruptJson_BackupIsCreatedOnlyOncePerLoad()
    {
        using var temp = new TempDirectory();
        var path = temp.CreateFile("settings.json", "{ kaputt");
        var service = new SettingsService(path);

        await service.GetSettingsAsync();
        await service.GetSettingsAsync(); // aus dem Cache, kein zweites Backup

        Assert.Single(Directory.GetFiles(temp.Path, "settings.json.corrupt.*"));
    }

    [Fact]
    public async Task GetSettingsAsync_CorruptJsonOnSecondStart_CreatesSeparateBackupWithoutOverwritingFirst()
    {
        using var temp = new TempDirectory();
        var path = temp.CreateFile("settings.json", "{ erste kaputte version");
        await new SettingsService(path).GetSettingsAsync();

        File.WriteAllText(path, "{ zweite kaputte version");
        await new SettingsService(path).GetSettingsAsync();

        var contents = Directory.GetFiles(temp.Path, "settings.json.corrupt.*")
            .Select(f => File.ReadAllText(f))
            .OrderBy(c => c, StringComparer.Ordinal)
            .ToArray();
        Assert.Equal(new[] { "{ erste kaputte version", "{ zweite kaputte version" }, contents);
    }

    [Fact]
    public void DefaultNamingPatternConstants_AreConsistent()
    {
        Assert.Equal(SeriesProfile.DefaultNamingPattern, NamingPatternFormatter.DefaultPattern);
        Assert.Equal(SeriesProfile.DefaultNamingPattern, new AppSettings().JellyfinNamingPattern);
        Assert.True(NamingPatternFormatter.TryValidate(SeriesProfile.DefaultNamingPattern, out _));
    }
}
