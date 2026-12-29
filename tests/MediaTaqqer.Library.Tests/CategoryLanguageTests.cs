using MediaTaqqer.Core.Import;
using MediaTaqqer.Core.Naming;
using MediaTaqqer.Library.Catalog;
using MediaTaqqer.Library.Import;
using MediaTaqqer.Library.Settings;

namespace MediaTaqqer.Library.Tests;

/// <summary>Kategorien mit eigener Titelsprache: „Serien“ folgt der Vorgabe (Deutsch), „Anime“ bekommt eine eigene.</summary>
public sealed class CategoryLanguageTests : IDisposable
{
    private readonly ImportFixture _fixture = new();
    private InboxSession Session => _fixture.Session;

    public CategoryLanguageTests()
    {
        Directory.CreateDirectory(_fixture.Temp.Combine("anime"));
        _fixture.TmdbData
            .TranslateShow(1, "en", "Dark", new() { [1] = Titles(10), [2] = Titles(8), [3] = Titles(8) })
            .TranslateShow(2, "en", "Money Heist", new() { [1] = Titles(13) })
            .TranslateShow(2, "fr", "La Maison de Papier");
        ConfigureAsync("en-US").GetAwaiter().GetResult();
    }

    public void Dispose() => _fixture.Dispose();

    /// <summary>Die englischen Folgentitel, der Bestand selbst nennt die Folgen „Titel n“.</summary>
    private static string[] Titles(int count) => Enumerable.Range(1, count).Select(n => $"Title {n}").ToArray();

    private static LibraryNamingSettings ShortNames => new() { ShowFolder = "{Serie} [{TmdbId}]", SeasonFolder = "Staffel {Staffel}", Episode = "{Staffel}x{Folge:00} {Titel}" };

    private Task ConfigureAsync(string? animeLanguage, Action<AppSettings>? change = null) => _fixture.ConfigureAsync(s =>
    {
        s.Categories =
        [
            new LibraryCategory { Id = "serien", Name = "Serien", Kind = MediaKind.Show, IsDefault = true, Folders = [Folder("serien")] },
            new LibraryCategory { Id = "anime", Name = "Anime", Kind = MediaKind.Show, TitleLanguage = animeLanguage, Folders = [Folder("anime")] },
            new LibraryCategory { Id = "filme", Name = "Filme", Kind = MediaKind.Movie, IsDefault = true, Folders = [Folder("filme")] }
        ];
        change?.Invoke(s);
    });

    private CategoryFolder Folder(string name) => new() { Path = _fixture.Temp.Combine(name) };

    private void Add(params string[] paths)
    {
        foreach (var path in paths) _fixture.Temp.CreateFile(path, path);
    }

    private CatalogEntry Entry(string folder) =>
        Assert.Single(_fixture.Catalog.GetEntries(), e => e.Title.Path.StartsWith(_fixture.Temp.Combine(folder) + Path.DirectorySeparatorChar, StringComparison.Ordinal));

    private (string Title, string? Language, string FirstEpisode) Read(string folder)
    {
        var entry = Entry(folder);
        return (entry.Title.Title, entry.Title.Language, entry.Episodes[0].Title);
    }

    private string Relative(ImportPlanItem plan) => Path.GetRelativePath(_fixture.Temp.Path, plan.TargetPath!).Replace('\\', '/');

    private static string Reasons(ImportPlanItem plan) => string.Join(" ", plan.Issues.Select(i => i.Message));

    /// <summary>In beiden Ordnern für Serien liegt schon etwas, sonst fragt der Eingang nach dem Laufwerk.</summary>
    private void FillFolders() => Add("serien/Das Büro (2005)/Season 01/S01E01.mkv", "anime/Das Büro (2005)/Season 01/S01E01.mkv");

    private async Task<ImportPlanItem> PlanInAsync(string categoryId, string fileName)
    {
        _fixture.Add(fileName);
        var item = Assert.Single(await _fixture.AnalyzeAsync());
        return Assert.Single(await _fixture.PlanAsync([new ImportSelection(item, ExistingFileChoice.Ask, CategoryId: categoryId)]));
    }

    [Fact]
    public async Task Scan_LoadsTitlesAndEpisodesInTheCategoryLanguage()
    {
        Add("serien/Haus des Geldes (2017)/Season 01/S01E01.mkv", "anime/Haus des Geldes (2017)/Season 01/S01E01.mkv");

        Assert.Empty((await _fixture.Scanner.ScanAsync()).Problems);

        Assert.Equal(("Haus des Geldes", "de-DE", "Titel 1"), Read("serien"));
        Assert.Equal(("Money Heist", "en-US", "Title 1"), Read("anime"));
    }

    [Fact]
    public async Task ChangedLanguage_IsLoadedAtTheNextScan_WithoutSearchingOrReading()
    {
        await ConfigureAsync(null);
        Add("serien/Haus des Geldes (2017)/Season 01/S01E01.mkv", "anime/Haus des Geldes (2017)/Season 01/S01E01.mkv");
        await _fixture.Scanner.ScanAsync();
        _fixture.TakeReads();

        // Die Woche, nach der sowieso aufgefrischt wird, ist noch lange nicht um
        await ConfigureAsync("en-US");
        _fixture.Server.Requests.Clear();
        await _fixture.Scanner.ScanAsync();

        Assert.Equal(("Money Heist", "en-US", "Title 1"), Read("anime"));
        Assert.Equal(("Haus des Geldes", "de-DE", "Titel 1"), Read("serien"));
        Assert.Empty(_fixture.TakeReads());
        Assert.NotEmpty(_fixture.Server.Requests);
        // Der Titel steht schon fest: keine Suche, und für „Serien“ keine einzige Anfrage
        Assert.DoesNotContain(_fixture.Server.Requests, r => r.Contains("/search/") || r.Contains("language=de-DE"));

        _fixture.Server.Requests.Clear();
        await _fixture.Scanner.ScanAsync();
        Assert.Empty(_fixture.Server.Requests);

        // Zurück zur Vorgabe
        await ConfigureAsync(null);
        await _fixture.Scanner.ScanAsync();
        Assert.Equal(("Haus des Geldes", "de-DE", "Titel 1"), Read("anime"));
    }

    [Fact]
    public async Task ChangedGlobalLanguage_IsLoadedAtTheNextScanToo()
    {
        await ConfigureAsync(null);
        Add("serien/Haus des Geldes (2017)/Season 01/S01E01.mkv");
        await _fixture.Scanner.ScanAsync();

        await ConfigureAsync(null, s => s.TmdbLanguage = "en-US");
        await _fixture.Scanner.ScanAsync();

        Assert.Equal(("Money Heist", "en-US", "Title 1"), Read("serien"));
    }

    /// <summary>Verzeichnisse aus älteren Versionen kennen die Sprache nicht. Ohne eigene Sprachen wird deshalb nichts neu geladen.</summary>
    [Fact]
    public async Task UnknownLanguageOfOldEntries_CostsNoRequest_UnlessTheCategoryHasItsOwn()
    {
        await ConfigureAsync(null);
        Add("anime/Haus des Geldes (2017)/Season 01/S01E01.mkv");
        await _fixture.Scanner.ScanAsync();
        var entry = Entry("anime");
        _fixture.Catalog.Save(entry.Title with { Language = null }, entry.Files, entry.Episodes);
        _fixture.Server.Requests.Clear();

        await _fixture.Scanner.ScanAsync();
        Assert.Empty(_fixture.Server.Requests);

        await ConfigureAsync("en-US");
        await _fixture.Scanner.ScanAsync();
        Assert.Equal(("Money Heist", "en-US", "Title 1"), Read("anime"));
    }

    [Fact]
    public async Task ManualMatch_IsKeptInEveryLanguage()
    {
        Add("anime/Büroserie/Staffel 1/S01E01.mkv");
        await _fixture.Scanner.ScanAsync();

        await _fixture.Scanner.AssignAsync(Entry("anime").Title, 2);
        Assert.Equal(("Money Heist", "en-US", "Title 1"), Read("anime"));

        await ConfigureAsync(null);
        await _fixture.Scanner.ScanAsync();

        Assert.Equal(("Haus des Geldes", "de-DE", "Titel 1"), Read("anime"));
        Assert.Equal((2, TitleMatchState.Manual), (Entry("anime").Title.TmdbId, Entry("anime").Title.MatchState));
    }

    [Fact]
    public async Task UnreachableTmdb_KeepsTheOldTitle_AndTriesAgain()
    {
        await ConfigureAsync(null);
        Add("anime/Haus des Geldes (2017)/Season 01/S01E01.mkv");
        await _fixture.Scanner.ScanAsync();

        await ConfigureAsync("en-US");
        _fixture.Server.IsUnreachable = true;
        Assert.Single((await _fixture.Scanner.ScanAsync()).Problems);
        Assert.Equal(("Haus des Geldes", "de-DE", "Titel 1"), Read("anime"));

        _fixture.Server.IsUnreachable = false;
        await _fixture.Scanner.ScanAsync();
        Assert.Equal(("Money Heist", "en-US", "Title 1"), Read("anime"));
    }

    [Fact]
    public async Task Inbox_NamesNewFilesInTheLanguageOfTheCategory()
    {
        FillFolders();

        var plan = await PlanInAsync("anime", "Haus.des.Geldes.S01E02.mkv");

        Assert.Equal("anime/Money Heist (2017) [tmdbid-2]/Season 01/Money Heist S01E02 Title 2.mkv", Relative(plan));
        Assert.True(plan.IsPreselected, Reasons(plan));

        plan = Assert.Single(await _fixture.PlanAsync([plan.Selection with { CategoryId = "serien" }]));
        Assert.Equal("serien/Haus des Geldes (2017) [tmdbid-2]/Season 01/Haus des Geldes S01E02 Titel 2.mkv", Relative(plan));
    }

    /// <summary>Französisch gehört nicht zu den Titeln, unter denen ohnehin gesucht wird.</summary>
    [Fact]
    public async Task Inbox_FindsAFolderNamedInTheLanguageOfTheCategory()
    {
        await ConfigureAsync("fr-FR");
        Add("anime/La Maison de Papier (2017)/Season 01/S01E01.mkv");
        _fixture.Add("Haus.des.Geldes.S01E02.mkv");

        var plan = Assert.Single(await _fixture.PlanAsync());

        Assert.True(plan is { IsNewTitleFolder: false, CategoryId: "anime" }, Reasons(plan));
        Assert.StartsWith("anime/La Maison de Papier (2017)/Season 01/La Maison de Papier S01E02", Relative(plan));
    }

    [Fact]
    public async Task Inbox_WithoutOwnLanguages_AsksTmdbNothingWhilePlanning()
    {
        await ConfigureAsync(null);
        FillFolders();
        _fixture.Add("Dark.S01E01.mkv");
        var items = await _fixture.AnalyzeAsync();
        _fixture.Server.Requests.Clear();

        await _fixture.PlanAsync(items.Select(i => new ImportSelection(i, ExistingFileChoice.Ask)));

        Assert.Empty(_fixture.Server.Requests);
    }

    [Fact]
    public async Task Inbox_LoadsASeasonOnlyOnce()
    {
        FillFolders();
        foreach (var episode in new[] { 1, 2, 3 }) _fixture.Add($"Dark.S01E0{episode}.mkv");
        var items = await _fixture.AnalyzeAsync();
        _fixture.Server.Requests.Clear();

        var plan = await _fixture.PlanAsync(items.Select(i => new ImportSelection(i, ExistingFileChoice.Ask, CategoryId: "anime")));

        Assert.Equal(3, plan.Count(p => p.TargetPath!.EndsWith($"Title {p.Item.Candidate.Episodes[0].Number}.mkv", StringComparison.Ordinal)));
        Assert.Single(_fixture.Server.Requests, r => r.StartsWith("/3/tv/1/season/1"));
    }

    [Fact]
    public async Task Inbox_AsksWhenAnEpisodeIsNotTranslatedYet()
    {
        _fixture.TmdbData.TranslateShow(1, "en", "Dark", new() { [1] = Enumerable.Repeat(string.Empty, 10).ToArray() });
        FillFolders();

        var plan = await PlanInAsync("anime", "Dark.S01E01.mkv");

        Assert.Equal(ImportLevel.Check, plan.Level);
        Assert.Contains("Folge 1 hat bei TMDb in der Sprache von „Anime“ noch keinen Titel.", Reasons(plan));
    }

    [Fact]
    public async Task Inbox_DoesNotImportUnderTheWrongLanguage_WhenTmdbIsUnreachable()
    {
        FillFolders();
        _fixture.Add("Dark.S01E01.mkv");
        var items = await _fixture.AnalyzeAsync();
        _fixture.Server.IsUnreachable = true;

        var plan = Assert.Single(await _fixture.PlanAsync(items.Select(i => new ImportSelection(i, ExistingFileChoice.Ask, CategoryId: "anime"))));

        Assert.Equal((ImportLevel.Blocked, null), (plan.Level, plan.TargetPath));
        Assert.Contains("nicht in der Sprache der Kategorie laden", Reasons(plan));
    }

    /// <summary>Die eigene Sprache von „Anime“ hält keine Folge auf, deren Ordner anderswo schon feststeht.</summary>
    [Fact]
    public async Task Inbox_StillImportsIntoAKnownFolderElsewhere_WhenTmdbIsUnreachable()
    {
        Add("serien/Dark (2017)/Season 01/Dark S01E01.mkv", "anime/Das Büro (2005)/Season 01/S01E01.mkv");
        _fixture.Add("Dark.S01E02.mkv");
        var items = await _fixture.AnalyzeAsync();
        _fixture.Server.IsUnreachable = true;

        var plan = Assert.Single(await _fixture.PlanAsync(items.Select(i => new ImportSelection(i, ExistingFileChoice.Ask))));

        Assert.True(plan is { IsPreselected: true, CategoryId: "serien" }, Reasons(plan));
        Assert.StartsWith("serien/Dark (2017)/Season 01/", Relative(plan));
    }

    [Fact]
    public async Task Inbox_UnchecksWhatGetsAnotherLanguage()
    {
        await ConfigureAsync(null);
        Add("anime/Dark (2017)/Season 01/Dark S01E01.mkv");
        _fixture.Add("Dark.S01E02.mkv");
        var movie = _fixture.Add("Inception (2010).mkv", 148);
        await Session.ReadAsync(_fixture.Inbox);
        Assert.All(Session.Rows, r => Assert.True(r.IsSelected));

        await ConfigureAsync("en-US");
        await Session.SetChoiceAsync([movie], ExistingFileChoice.Ask); // irgendeine Änderung plant neu

        Assert.Equal([movie], Session.Rows.Where(r => r.IsSelected).Select(r => r.Path));
        Assert.EndsWith("Title 2.mkv", Session.Rows.Single(r => r.Path != movie).Plan.TargetPath);
    }

    /// <summary>Die Abnahme: Dieselbe Serie erhält in zwei Kategorien verschiedene Namen, je nach Vorlage und Sprache.</summary>
    [Fact]
    public async Task Rename_UsesLanguageAndTemplatesOfTheCategory()
    {
        await ConfigureAsync("en-US", s => s.Categories[1].Naming = ShortNames);
        Add("serien/haus.des.geldes/Season 01/S01E01.mkv", "anime/haus.des.geldes/Season 01/S01E01.mkv");
        await _fixture.Scanner.ScanAsync();
        var plans = new List<TitleRenamePlan>();
        foreach (var entry in _fixture.Catalog.GetEntries()) plans.Add(await _fixture.Renamer.PlanAsync(entry));

        Assert.Empty((await _fixture.Renamer.ExecuteAsync(plans)).Errors);

        Assert.Equal(["Haus des Geldes (2017) [tmdbid-2]/Season 01/Haus des Geldes S01E01 Titel 1.mkv"], _fixture.FilesIn("serien"));
        Assert.Equal(["Money Heist [2]/Staffel 1/1x01 Title 1.mkv"], _fixture.FilesIn("anime"));
    }

    [Fact]
    public async Task Rename_WaitsUntilTheNewLanguageIsLoaded()
    {
        await ConfigureAsync(null);
        Add("anime/haus.des.geldes/Season 01/S01E01.mkv");
        await _fixture.Scanner.ScanAsync();
        await ConfigureAsync("en-US");

        var plan = await _fixture.Renamer.PlanAsync(Entry("anime"));

        Assert.False(plan.HasChanges);
        Assert.Contains("Die Titelsprache hat sich geändert", Assert.Single(plan.Problems));

        await _fixture.Scanner.ScanAsync();
        plan = await _fixture.Renamer.PlanAsync(Entry("anime"));
        Assert.Empty(plan.Problems);
        Assert.EndsWith("Money Heist (2017) [tmdbid-2]", plan.TitleFolder!.To);
    }

    [Fact]
    public async Task Language_IsSavedWithTheCategory_AndFallsBackToTheGlobalOne()
    {
        var settings = await _fixture.Settings.GetSettingsAsync();
        var (serien, anime) = (settings.Categories[0], settings.Categories[1]);

        Assert.Equal(("de-DE", "en-US"), (settings.GetTitleLanguage(serien), settings.GetTitleLanguage(anime)));
        Assert.Equal((null, "en-US"), (settings.GetOwnTitleLanguage(serien), settings.GetOwnTitleLanguage(anime)));
        Assert.Equal("en-US", settings.Clone().Categories[1].TitleLanguage);

        var reloaded = await new SettingsService(_fixture.Temp.Combine("daten", "settings.json")).GetSettingsAsync();
        Assert.Equal("en-US", reloaded.Categories[1].TitleLanguage);
    }

    [Theory]
    [InlineData(null, "de-DE", "de-DE", true)]  // ausdrücklich gewählt, was ohnehin gilt
    [InlineData(null, "en-US", "de-DE", false)]
    [InlineData("en-US", "en-US", "fr-FR", true)] // die eigene Sprache bleibt, „Serien“ wechselt
    public async Task ChangedLanguages_AreNoticed(string? before, string? after, string global, bool isSameForAnime)
    {
        await ConfigureAsync(before);
        var old = await _fixture.Settings.GetSettingsAsync();
        await ConfigureAsync(after, s => s.TmdbLanguage = global);
        var changed = await _fixture.Settings.GetSettingsAsync();

        Assert.Equal(old.GetTitleLanguage(old.Categories[1]) == changed.GetTitleLanguage(changed.Categories[1]), isSameForAnime);
        Assert.Equal(isSameForAnime && global == "de-DE", old.HasSameTitleLanguages(changed));
    }
}
