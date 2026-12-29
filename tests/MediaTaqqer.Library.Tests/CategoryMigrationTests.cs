using System.Text.Json;
using System.Text.Json.Nodes;
using MediaTaqqer.Core.Import;
using MediaTaqqer.Core.Placement;
using MediaTaqqer.Library.Backup;
using MediaTaqqer.Library.Compliance;
using MediaTaqqer.Library.Data;
using MediaTaqqer.Library.Settings;

namespace MediaTaqqer.Library.Tests;

/// <summary>Übernahme der Einstellungen aus v2.5.0 und der Weg zurück. Die Testdatei hat der Code von v2.5.0 geschrieben.</summary>
public sealed class CategoryMigrationTests : IDisposable
{
    private const string AnimeProfile = CompliancePreset.Anime;

    /// <summary>So liest v2.5.0 die Datei: Unbekanntes wie „Categories“ übergeht es.</summary>
    private sealed record OldSettings(List<OldLibrary> Libraries, string MovieProfile, string ShowProfile, string TmdbLanguage);

    private sealed record OldLibrary(MediaKind Kind, string Path);

    private static readonly string OldFile = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "TestData", "settings-v2.5.0.json"));

    private readonly TempDirectory _temp = new();

    private string SettingsPath => _temp.Combine("settings.json");

    public void Dispose() => _temp.Dispose();

    /// <summary>Liest wie nach einem Neustart.</summary>
    private Task<AppSettings> LoadAsync() => new SettingsService(SettingsPath).GetSettingsAsync();

    private Task<AppSettings> LoadAsync(string content)
    {
        File.WriteAllText(SettingsPath, content);
        return LoadAsync();
    }

    private static string With(Action<JsonObject> change)
    {
        var json = JsonNode.Parse(OldFile)!.AsObject();
        change(json);
        return json.ToJsonString();
    }

    private static string WithoutLibraries(params MediaKind[] kinds) => With(json =>
    {
        var libraries = json["Libraries"]!.AsArray();
        foreach (var library in libraries.Where(l => kinds.Contains((MediaKind)(int)l!["Kind"]!)).ToList()) libraries.Remove(library);
    });

    private OldSettings ReadLikeV250() => JsonSerializer.Deserialize<OldSettings>(File.ReadAllText(SettingsPath))!;

    private static string Describe(AppSettings settings) => string.Join("; ", settings.Categories.Select(c =>
        $"{c.Id} {c.Name} {c.Kind} {(c.IsDefault ? "Auffang " : "")}[{string.Join(", ", c.Folders.Select(f => f.Path))}] {c.Profile}"));

    [Fact]
    public async Task OldFile_BecomesOneCategoryPerKind()
    {
        var settings = await LoadAsync(OldFile);

        Assert.Equal(
            $"serien Serien Show Auffang [/media/serien, /media2/serien] {AnimeProfile}; filme Filme Movie Auffang [/media/filme] Englisch",
            Describe(settings));
    }

    [Fact]
    public async Task OldFile_KeepsEverythingElse()
    {
        var settings = await LoadAsync(OldFile);

        // Alles außer den Kategorien steht nach dem Speichern genauso da wie vorher
        await new SettingsService(SettingsPath).SaveSettingsAsync(settings);
        var saved = JsonNode.Parse(File.ReadAllText(SettingsPath))!.AsObject();
        var before = JsonNode.Parse(OldFile)!.AsObject();
        Assert.True(saved.Remove("Categories"));
        // Neu dazu kommt nur die Verteilung mit ihren Vorgaben, eine alte Datei nennt sie nicht
        Assert.True(saved.Remove("Placement"));
        Assert.Equal((PlacementSettings.DefaultReserveGigabytes, 0), (settings.Placement.ReserveGigabytes, settings.Placement.ReservePercent));
        Assert.All(settings.Categories, c => Assert.Equal(PlacementStrategy.MostFreeSpace, c.Strategy));
        Assert.True(saved.Remove("Libraries") && before.Remove("Libraries")); // andere Reihenfolge, siehe unten
        Assert.True(JsonNode.DeepEquals(before, saved), saved.ToJsonString());
    }

    [Theory]
    [InlineData(new[] { MediaKind.Movie }, "[/media/serien, /media2/serien]", "[]")]
    [InlineData(new[] { MediaKind.Show }, "[]", "[/media/filme]")]
    [InlineData(new[] { MediaKind.Show, MediaKind.Movie }, "[]", "[]")]
    public async Task MissingFolders_StillLeaveBothCategoriesWithTheirProfiles(MediaKind[] missing, string shows, string movies)
    {
        var settings = await LoadAsync(WithoutLibraries(missing));

        Assert.Equal($"serien Serien Show Auffang {shows} {AnimeProfile}; filme Filme Movie Auffang {movies} Englisch", Describe(settings));
    }

    [Fact]
    public async Task MissingFile_CorruptFile_AndOldObject_GetCategoriesToo()
    {
        const string expected = $"serien Serien Show Auffang [] {CompliancePreset.German}; filme Filme Movie Auffang [] {CompliancePreset.German}";

        Assert.Equal(expected, Describe(await LoadAsync()));
        Assert.Equal(expected, Describe(await LoadAsync("{ kaputt")));
        Assert.Equal(expected, Describe(await LoadAsync("""{ "Categories": null }""")));

        var service = new SettingsService(SettingsPath);
        await service.SaveSettingsAsync(new AppSettings { Libraries = [new LibrarySettings { Kind = MediaKind.Movie, Path = "/f" }] });
        Assert.Equal(["/f"], (await service.GetSettingsAsync()).GetCategories().GetFolders().Select(f => f.Path));
    }

    [Fact]
    public async Task LoadingAndSavingAgain_ChangesNothing()
    {
        var first = await LoadAsync(OldFile);
        Assert.Equal(Describe(first), Describe(await LoadAsync()));

        await new SettingsService(SettingsPath).SaveSettingsAsync(first);
        var saved = File.ReadAllText(SettingsPath);
        var second = await LoadAsync();
        Assert.Equal(Describe(first), Describe(second));

        await new SettingsService(SettingsPath).SaveSettingsAsync(second);
        Assert.Equal(saved, File.ReadAllText(SettingsPath));
    }

    [Fact]
    public async Task ExistingCategories_WinOverTheOldFields()
    {
        var settings = await LoadAsync(OldFile);
        settings.Categories[0].Name = "Fernsehen";
        settings.Libraries = [new LibrarySettings { Path = "/veraltet" }];
        settings.ShowProfile = "Veraltet";

        await new SettingsService(SettingsPath).SaveSettingsAsync(settings);

        var loaded = await LoadAsync();
        Assert.StartsWith($"serien Fernsehen Show Auffang [/media/serien, /media2/serien] {AnimeProfile};", Describe(loaded));
        Assert.Equal(AnimeProfile, ReadLikeV250().ShowProfile);
    }

    /// <summary>Unter Docker genügt für den Rückweg die alte Versionsnummer, v2.5.0 liest also genau diese Datei.</summary>
    [Fact]
    public async Task SavedFile_StillWorksForV250()
    {
        var settings = await LoadAsync(OldFile);
        settings.Categories[0].Folders.Add(new CategoryFolder { Path = "/media3/serien" });
        settings.Categories[1].Profile = "Neu";
        await new SettingsService(SettingsPath).SaveSettingsAsync(settings);

        var old = ReadLikeV250();

        Assert.Equal(["/media/serien", "/media2/serien", "/media3/serien"], old.Libraries.Where(l => l.Kind == MediaKind.Show).Select(l => l.Path));
        Assert.Equal(["/media/filme"], old.Libraries.Where(l => l.Kind == MediaKind.Movie).Select(l => l.Path));
        Assert.Equal((AnimeProfile, "Neu", "de-DE"), (old.ShowProfile, old.MovieProfile, old.TmdbLanguage));
    }

    /// <summary>v2.5.0 legt neue Titel in den ersten Ordner der Art und kennt nur ein Profil je Art.</summary>
    [Fact]
    public async Task OldFields_NameTheDefaultCategoryFirst()
    {
        var settings = await LoadAsync(OldFile);
        settings.Categories.Insert(0, new LibraryCategory { Id = "anime", Name = "Anime", Kind = MediaKind.Show, Folders = [new CategoryFolder { Path = "/media/anime" }], Profile = "Anime" });
        await new SettingsService(SettingsPath).SaveSettingsAsync(settings);

        var old = ReadLikeV250();

        Assert.Equal(["/media/serien", "/media2/serien", "/media/anime"], old.Libraries.Where(l => l.Kind == MediaKind.Show).Select(l => l.Path));
        Assert.Equal(AnimeProfile, old.ShowProfile);
        Assert.Equal("anime", (await LoadAsync()).Categories[0].Id); // die eingestellte Reihenfolge bleibt
    }

    [Fact]
    public async Task IconColorAndASingleDefault_SurviveSaving()
    {
        var settings = await LoadAsync(OldFile);
        settings.Categories.Add(new LibraryCategory { Id = "anime", Name = "Anime", Kind = MediaKind.Show, IsDefault = true, Icon = "anime", Color = "teal" });
        await new SettingsService(SettingsPath).SaveSettingsAsync(settings);

        var loaded = await LoadAsync();

        Assert.Equal(("anime", "teal"), (loaded.Categories[2].Icon, loaded.Categories[2].Color));
        Assert.Equal(["serien", "filme"], loaded.Categories.Where(c => c.IsDefault).Select(c => c.Id)); // die erste gewinnt
    }

    [Fact]
    public async Task AfterSavingWithV250_TheOldFieldsAreTakenOverAgain()
    {
        await new SettingsService(SettingsPath).SaveSettingsAsync(await LoadAsync(OldFile));

        // v2.5.0 schreibt „Categories“ nicht mit
        var settings = await LoadAsync(With(json => json["ShowProfile"] = "Geändert"));

        Assert.StartsWith("serien Serien Show Auffang [/media/serien, /media2/serien] Geändert;", Describe(settings));
    }

    [Fact]
    public async Task RestoredBackupOfV250_IsTakenOver()
    {
        using var database = new AppDatabase(_temp.Combine(AppDatabase.FileName));
        var clock = new MutableClock();
        BackupService Start(string version)
        {
            clock.Now += TimeSpan.FromMinutes(1);
            var service = new BackupService(_temp.Path, new AppInfo(Version.Parse(version), _temp.Path, false), database, clock);
            service.PrepareStart();
            return service;
        }

        File.WriteAllText(SettingsPath, OldFile);
        var backup = Start("2.5.0").Create(BackupReason.Manual);
        var changed = await LoadAsync();
        changed.Categories.Clear();
        changed.Libraries.Clear();
        await new SettingsService(SettingsPath).SaveSettingsAsync(changed);

        Start("2.6.0").ScheduleRestore(backup.FileName);
        Start("2.6.0");

        Assert.Contains("[/media/serien, /media2/serien]", Describe(await LoadAsync()));
    }

    [Fact]
    public async Task Clone_CopiesCategoriesDeeply()
    {
        var settings = await LoadAsync(OldFile);

        var copy = settings.Clone();
        copy.Categories[0].Folders[0].Path = "/anders";
        copy.Categories[0].Profile = "anders";
        copy.Categories.RemoveAt(1);

        Assert.Equal(("/media/serien", AnimeProfile, 2), (settings.Categories[0].Folders[0].Path, settings.Categories[0].Profile, settings.Categories.Count));
    }
}
