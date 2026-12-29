using MediaTaqqer.Core.Import;
using MediaTaqqer.Library.Catalog;
using MediaTaqqer.Library.Data;
using MediaTaqqer.Library.Settings;

namespace MediaTaqqer.Library.Tests;

/// <summary>Zielordner, die sich überschneiden oder ihre Art wechseln, und was das Verzeichnis daraus macht.</summary>
public sealed class LibraryFoldersTests : IDisposable
{
    private readonly ImportFixture _fixture = new();

    public void Dispose() => _fixture.Dispose();

    private string Add(string path) => _fixture.Temp.CreateFile(path, path);

    private Task<ScanSummary> ScanAsync() => _fixture.Scanner.ScanAsync();

    private Task SetLibrariesAsync(params (MediaKind Kind, string Folder)[] libraries) => _fixture.ConfigureAsync(s => s.Libraries = Libraries(libraries));

    private List<LibrarySettings> Libraries(params (MediaKind Kind, string Folder)[] libraries) =>
        libraries.Select(l => new LibrarySettings { Kind = l.Kind, Path = _fixture.Temp.Combine(l.Folder.Split('/')) }).ToList();

    private List<string> Titles => _fixture.Catalog.GetTitles()
        .Select(t => $"{t.Kind} {Path.GetRelativePath(_fixture.Temp.Path, t.Path).Replace('\\', '/')} {t.MatchState} {t.TmdbId}")
        .Order(StringComparer.Ordinal).ToList();

    // ---------- Ineinander liegende Ordner (B1) ----------

    [Theory]
    [InlineData("serien", "serien/anime")]
    [InlineData("serien/anime", "serien")]
    public async Task NestedFolders_KeepTheTitlesOfTheInnerOne(string first, string second)
    {
        await SetLibrariesAsync((MediaKind.Show, first), (MediaKind.Show, second));
        Add("serien/Dark (2017)/Season 01/S01E01.mkv");
        Add("serien/anime/Haus des Geldes (2017)/Season 01/S01E01.mkv");
        string[] expected = ["Show serien/Dark (2017) Sure 1", "Show serien/anime/Haus des Geldes (2017) Sure 2"];

        await ScanAsync();
        Assert.Equal(expected, Titles);

        // Erst der zweite Durchlauf kennt die inneren Titel und hielt sie für verschwunden
        await ScanAsync();
        Assert.Equal(expected, Titles);
    }

    [Fact]
    public async Task NestedFolders_OfDifferentKinds_KeepTheirTitlesApart()
    {
        await SetLibrariesAsync((MediaKind.Movie, "medien"), (MediaKind.Show, "medien/serien"));
        Add("medien/Inception (2010)/Inception (2010).mkv");
        Add("medien/serien/Dark (2017)/Season 01/S01E01.mkv");

        await ScanAsync();
        await ScanAsync();

        Assert.Equal(["Movie medien/Inception (2010) Sure 10", "Show medien/serien/Dark (2017) Sure 1"], Titles);
    }

    [Fact]
    public async Task OuterFolderWithNothingButTheInnerOne_IsNotAMissingDrive()
    {
        await SetLibrariesAsync((MediaKind.Show, "serien"), (MediaKind.Show, "serien/anime"));
        Add("serien/anime/Dark (2017)/Season 01/S01E01.mkv");

        await ScanAsync();

        Assert.Empty((await ScanAsync()).Problems);
        Assert.Equal(["Show serien/anime/Dark (2017) Sure 1"], Titles);
    }

    // ---------- Derselbe Ordner für beide Arten (B2) ----------

    [Fact]
    public async Task FolderOfBothKinds_IsReadOnceAndReported()
    {
        await SetLibrariesAsync((MediaKind.Show, "alles"), (MediaKind.Movie, "alles"));
        Add("alles/Dark (2017)/Season 01/S01E01.mkv");

        var summary = await ScanAsync();

        Assert.Equal((1, 1), (summary.Titles, summary.Files));
        Assert.Contains("„Serien“", Assert.Single(summary.Problems).Reason);
        Assert.Equal(["Show alles/Dark (2017) Sure 1"], Titles);
    }

    // ---------- Wechsel der Art (B4, B5) ----------

    [Fact]
    public async Task ChangedKind_IsMatchedAgainAtOnce()
    {
        Add("serien/Inception (2010)/Inception (2010).mkv");
        await ScanAsync();
        Assert.Equal(["Show serien/Inception (2010) Open "], Titles);

        await SetLibrariesAsync((MediaKind.Movie, "serien"));
        await ScanAsync();
        Assert.Equal(["Movie serien/Inception (2010) Sure 10"], Titles);

        // Auch ein sicher erkannter Titel bleibt nicht bis zum nächsten Auffrischen stehen
        await SetLibrariesAsync((MediaKind.Show, "serien"));
        Assert.Equal(0, (await ScanAsync()).ReadFiles);
        Assert.Equal(["Show serien/Inception (2010) Open "], Titles);
    }

    [Fact]
    public async Task ChangedKind_WithoutTmdb_KeepsNothingOfTheOldTitle()
    {
        Add("serien/Dark (2017)/Dark S01E01.mkv");
        await ScanAsync();
        Assert.NotEmpty(Assert.Single(_fixture.Catalog.GetEntries()).Episodes);
        await _fixture.ConfigureAsync(s =>
        {
            s.TmdbApiKey = "";
            s.Libraries = Libraries((MediaKind.Movie, "serien"));
        });

        await ScanAsync();

        Assert.Equal(["Movie serien/Dark (2017) Open "], Titles);
        Assert.Empty(Assert.Single(_fixture.Catalog.GetEntries()).Episodes);
    }

    [Fact]
    public async Task ManualMatch_IsNotUsedForTheOtherKind()
    {
        Add("serien/Inception (2010)/Inception (2010).mkv");
        await ScanAsync();
        await _fixture.Scanner.AssignAsync(Assert.Single(_fixture.Catalog.GetTitles()), 4);
        Assert.Equal(["Show serien/Inception (2010) Manual 4"], Titles);

        await SetLibrariesAsync((MediaKind.Movie, "serien"));
        await ScanAsync();
        Assert.Equal(["Movie serien/Inception (2010) Sure 10"], Titles);

        await SetLibrariesAsync((MediaKind.Show, "serien"));
        await ScanAsync();
        Assert.Equal(["Show serien/Inception (2010) Manual 4"], Titles);
    }

    [Fact]
    public void OldManualMatches_GetTheKindOfTheirTitle()
    {
        using var database = new AppDatabase(_fixture.Temp.Combine("alt.db"));
        database.EnsureSchema(LibraryCatalog.Migrations.Where(m => m.Version <= 2).ToList());
        using (var connection = database.OpenConnection())
        {
            connection.Execute("""
                INSERT INTO catalog_titles (kind, path, title, original_title, match_state) VALUES ('Show', '/serien/Dark', 'Dark', '', 'Manual');
                INSERT INTO catalog_manual_matches (path, tmdb_id) VALUES ('/serien/Dark', 1), ('/weg/Dune', 2);
                """);
        }

        var catalog = new LibraryCatalog(database);

        Assert.Equal(1, catalog.FindManualMatch("/serien/Dark", MediaKind.Show));
        Assert.Null(catalog.FindManualMatch("/serien/Dark", MediaKind.Movie));

        // Ohne Titel im Verzeichnis ist die Art unbekannt, dann gilt die Zuordnung wie bisher immer
        Assert.Equal(2, catalog.FindManualMatch("/weg/Dune", MediaKind.Show));
        Assert.Equal(2, catalog.FindManualMatch("/weg/Dune", MediaKind.Movie));

        catalog.ChangePath(Assert.Single(catalog.GetTitles()), "/serien/Dark (2017)");
        Assert.Equal(1, catalog.FindManualMatch("/serien/Dark (2017)", MediaKind.Show));
        Assert.Null(catalog.FindManualMatch("/serien/Dark (2017)", MediaKind.Movie));

        // So schreibt v2.5.0 nach einem Rückweg in dieselbe Datenbank
        using (var connection = database.OpenConnection())
        {
            connection.Execute("INSERT INTO catalog_manual_matches (path, tmdb_id) VALUES ('/serien/Neu', 3) ON CONFLICT (path) DO UPDATE SET tmdb_id = excluded.tmdb_id");
        }

        Assert.Equal(3, catalog.FindManualMatch("/serien/Neu", MediaKind.Show));
    }

    // ---------- Eine Momentaufnahme je Einlesen ----------

    [Fact]
    public async Task SettingsChangedWhileReading_CountForTheNextRun()
    {
        Add("serien/Dark (2017)/Season 01/S01E01.mkv");
        await ScanAsync();
        var isChanged = false;
        _fixture.Access.OnCheck = _ =>
        {
            if (isChanged) return;
            isChanged = true;
            SetLibrariesAsync((MediaKind.Movie, "filme")).GetAwaiter().GetResult();
        };

        await ScanAsync();
        Assert.Equal(["Show serien/Dark (2017) Sure 1"], Titles);

        await ScanAsync();
        Assert.Empty(Titles);
    }

    [Fact]
    public async Task RemovedAndReaddedFolder_KeepsManualMatchAndProfile()
    {
        Add("serien/Büroserie/Season 01/S01E01.mkv");
        await ScanAsync();
        await _fixture.Scanner.AssignAsync(Assert.Single(_fixture.Catalog.GetTitles()), 4);
        _fixture.Catalog.SetTitleProfile(MediaKind.Show, 4, "Eigenes");

        await SetLibrariesAsync((MediaKind.Movie, "filme"));
        await ScanAsync();
        Assert.Empty(Titles);

        await _fixture.ConfigureAsync(_ => { });
        await ScanAsync();
        Assert.Equal(["Show serien/Büroserie Manual 4"], Titles);
        Assert.Equal("Eigenes", (await _fixture.Tracks.GetProfilesAsync()).GetOwnName(Assert.Single(_fixture.Catalog.GetTitles())));
    }

    // ---------- Prüfung beim Speichern ----------

    [Theory]
    [InlineData(MediaKind.Show, "medien/serien", MediaKind.Show, "medien/serien/anime", "„anime“ liegt im Zielordner „serien“")]
    [InlineData(MediaKind.Show, "medien/serien/anime", MediaKind.Movie, "medien/serien", "„anime“ liegt im Zielordner „serien“")]
    [InlineData(MediaKind.Show, "medien", MediaKind.Movie, "medien", "„medien“ ist doppelt")]
    [InlineData(MediaKind.Show, "medien", MediaKind.Show, "medien/", "„medien“ ist doppelt")]
    [InlineData(MediaKind.Show, "medien/serien", MediaKind.Movie, "medien/serien2", null)]
    public void OverlappingFolders_AreRefusedWhenNew_AndOnlyWarnWhenSaved(MediaKind firstKind, string first, MediaKind secondKind, string second, string? expected)
    {
        var before = new AppSettings { Libraries = Libraries((firstKind, first)) };
        var after = new AppSettings { Libraries = Libraries((firstKind, first), (secondKind, second)) };

        if (expected == null) Assert.Null(ImportSettingsValidator.GetProblem(after, before));
        else Assert.Contains(expected, ImportSettingsValidator.GetProblem(after, before));
        Assert.Empty(ImportSettingsValidator.GetWarnings(after, before));

        // Nach dem Update ist der Altbestand noch da und darf andere Änderungen nicht aufhalten
        Assert.Null(ImportSettingsValidator.GetProblem(after, after.Clone()));
        if (expected == null) Assert.Empty(ImportSettingsValidator.GetWarnings(after, after.Clone()));
        else Assert.Contains(expected, Assert.Single(ImportSettingsValidator.GetWarnings(after, after.Clone())));
    }

    [Theory]
    [InlineData("Anime", "Serien", null)]
    [InlineData("Serien", " serien ", "„Serien“ gibt es schon")]
    [InlineData("Serien", " ", "noch keinen Namen")]
    public void CategoryNames_MustBeGivenAndUnique(string first, string second, string? expected)
    {
        var settings = new AppSettings { Categories = [new LibraryCategory { Id = "a", Name = first }, new LibraryCategory { Id = "b", Name = second, Kind = MediaKind.Movie }] };

        if (expected == null) Assert.Null(ImportSettingsValidator.GetProblem(settings));
        else Assert.Contains(expected, ImportSettingsValidator.GetProblem(settings));
    }

    [Fact]
    public void CategoryProblem_IgnoresAnInboxThatIsNotChosenYet()
    {
        var settings = new AppSettings { Inboxes = [new InboxSettings()], Libraries = Libraries((MediaKind.Show, "serien")) };

        Assert.Null(ImportSettingsValidator.GetCategoryProblem(settings));
        Assert.Contains("Eingangsordner ist noch leer", ImportSettingsValidator.GetProblem(settings));

        settings.Inboxes[0].Path = _fixture.Temp.Combine("serien", "neu");
        Assert.Contains("ineinander", ImportSettingsValidator.GetCategoryProblem(settings));
    }

    [Fact]
    public void SavedOverlap_DoesNotExcuseANewOne()
    {
        var saved = new AppSettings { Libraries = Libraries((MediaKind.Show, "serien"), (MediaKind.Show, "serien/anime")) };

        var another = new AppSettings { Libraries = [.. saved.Libraries, .. Libraries((MediaKind.Show, "serien/dokus"))] };
        Assert.Contains("„dokus“", ImportSettingsValidator.GetProblem(another, saved));

        var twice = new AppSettings { Libraries = [.. saved.Libraries, .. Libraries((MediaKind.Show, "serien/anime"))] };
        Assert.Contains("„anime“ ist doppelt", ImportSettingsValidator.GetProblem(twice, saved));

        // Andere Reihenfolge, dasselbe Paar
        Assert.Null(ImportSettingsValidator.GetProblem(new AppSettings { Libraries = [saved.Libraries[1], saved.Libraries[0]] }, saved));
    }
}
