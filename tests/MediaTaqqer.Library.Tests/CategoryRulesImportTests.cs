using MediaTaqqer.Core.Import;
using MediaTaqqer.Library.Import;
using MediaTaqqer.Library.Settings;

namespace MediaTaqqer.Library.Tests;

/// <summary>Der Eingang sortiert selbst: nach Regeln für Originalsprache und Genre oder nach der festen Kategorie des Eingangs.</summary>
public sealed class CategoryRulesImportTests : IDisposable
{
    private const string Show = "Cowboy.Bebop.S01E01.mkv";
    private const string Anime = "Frieren.S01E01.mkv";
    private const string Documentary = "Planet.Erde.S01E01.mkv";
    private const string AnimeDocumentary = "Zeichner.S01E01.mkv";

    private readonly ImportFixture _fixture = new();
    private InboxSession Session => _fixture.Session;

    public CategoryRulesImportTests()
    {
        _fixture.TmdbData
            .AddShow(20, "Cowboy Bebop", 2021, new() { [1] = TmdbCatalog.Episodes(10) }, genres: [10759, TmdbGenres.Animation])
            .AddShow(21, "Frieren", 2023, new() { [1] = TmdbCatalog.Episodes(10) }, language: "ja", genres: [TmdbGenres.Animation, 18])
            .AddShow(22, "Planet Erde", 2006, new() { [1] = TmdbCatalog.Episodes(10) }, genres: [TmdbGenres.Documentary])
            .AddShow(23, "Zeichner", 2019, new() { [1] = TmdbCatalog.Episodes(10) }, language: "ja", genres: [TmdbGenres.Animation, TmdbGenres.Documentary])
            .AddMovie(30, "Akira", 1988, language: "ja", runtime: 124, genres: [TmdbGenres.Animation]);
        ConfigureAsync().GetAwaiter().GetResult();

        // In jedem Ordner liegt schon etwas, sonst fragt der Eingang nach dem Laufwerk
        foreach (var folder in new[] { "serien", "anime", "dokus" }) _fixture.Temp.CreateFile($"{folder}/Haus des Geldes (2017)/Season 01/S01E01.mkv", folder);
        _fixture.Temp.CreateFile("filme/Inception (2010)/Inception (2010).mkv", "film");
    }

    public void Dispose() => _fixture.Dispose();

    private LibraryCategory Category(string id, string name, MediaKind kind, bool isDefault, CategoryRules? rules = null) => new()
    {
        Id = id, Name = name, Kind = kind, IsDefault = isDefault, Folders = [new CategoryFolder { Path = _fixture.Temp.Combine(id) }], Rules = rules ?? new()
    };

    private Task ConfigureAsync(Action<AppSettings>? change = null, string? inboxCategory = null) => _fixture.ConfigureAsync(s =>
    {
        s.Categories =
        [
            Category("serien", "Serien", MediaKind.Show, true),
            Category("anime", "Anime", MediaKind.Show, false, new CategoryRules { OriginalLanguages = ["ja"], Genres = [TmdbGenres.Animation] }),
            Category("dokus", "Dokus", MediaKind.Show, false, new CategoryRules { Genres = [TmdbGenres.Documentary] }),
            Category("filme", "Filme", MediaKind.Movie, true)
        ];
        _fixture.Inbox.CategoryId = inboxCategory;
        s.Inboxes.Add(_fixture.Inbox);
        change?.Invoke(s);
    });

    private async Task<ImportPlanItem> PlanSingleAsync(string fileName, int? minutes = null)
    {
        _fixture.Add(fileName, minutes);
        return Assert.Single(await _fixture.PlanAsync());
    }

    private static string Reasons(ImportPlanItem plan) => string.Join(" ", plan.Issues.Select(i => i.Message));

    private string Folder(ImportPlanItem plan) => Path.GetRelativePath(_fixture.Temp.Path, plan.TargetPath!).Replace('\\', '/').Split('/')[0];

    /// <summary>Die Abnahme: Serie, Anime, Doku und Film werden ohne Tippen richtig verteilt, die Anime-Doku wartet.</summary>
    [Fact]
    public async Task MixedInbox_IsSortedByRules_AndAutomationLeavesQuestionsAlone()
    {
        var files = new[] { Show, Anime, Documentary, AnimeDocumentary }.Select(f => _fixture.Add(f)).Append(_fixture.Add("Akira (1988).mkv", 124)).ToList();

        var added = await Session.AddAsync(_fixture.Inbox, files);

        var question = Session.Rows.Single(r => r.Path == files[3]);
        Assert.Equal((ImportLevel.Check, false), (question.Plan.Level, question.IsSelected));
        Assert.Contains("passt zu „Anime“ und „Dokus“", Reasons(question.Plan));
        Assert.All(Session.Rows.Where(r => r.Path != files[3]), r => Assert.True(r.IsSelected, Reasons(r.Plan)));

        Assert.Equal(4, (await Session.ExecuteSureAsync(added)).Count);

        Assert.Equal(2, _fixture.FilesIn("serien").Count);
        Assert.Contains("Frieren (2023) [tmdbid-21]/Season 01/Frieren S01E01 Titel 1.mkv", _fixture.FilesIn("anime"));
        Assert.Contains("Planet Erde (2006) [tmdbid-22]/Season 01/Planet Erde S01E01 Titel 1.mkv", _fixture.FilesIn("dokus"));
        Assert.Contains("Akira (1988) [tmdbid-30]/Akira (1988) [tmdbid-30].mkv", _fixture.FilesIn("filme"));
        Assert.Equal([AnimeDocumentary], _fixture.FilesIn("eingang"));
    }

    [Fact]
    public async Task Plan_SaysWhyACategoryWasChosen()
    {
        var plan = await PlanSingleAsync(Anime);

        Assert.Equal(("anime", "Laut Regel: Originalsprache Japanisch und Genre Animation"), (plan.CategoryId, plan.CategoryReason));
        Assert.True(plan.IsPreselected, Reasons(plan));
    }

    [Fact]
    public async Task ExistingFolder_GoesBeforeTheRules()
    {
        _fixture.Temp.CreateFile("serien/Frieren (2023)/Season 01/Frieren S01E02.mkv", "alt");

        var plan = await PlanSingleAsync(Anime);

        Assert.True(plan is { IsPreselected: true, IsNewTitleFolder: false, CategoryId: "serien", CategoryReason: null }, Reasons(plan));
    }

    [Fact]
    public async Task MissingGenres_Ask()
    {
        _fixture.TmdbData.AddShow(24, "Unsortiert", 2024, new() { [1] = TmdbCatalog.Episodes(3) }, language: "ja");

        var plan = await PlanSingleAsync("Unsortiert.S01E01.mkv");

        Assert.Equal((ImportLevel.Check, "serien"), (plan.Level, plan.CategoryId));
        Assert.Contains("TMDb fehlen Angaben", Reasons(plan));
    }

    /// <summary>Fällt die Platte einer anderen Kategorie aus, geht der Rest weiter. Die eigene wird nie durch eine andere ersetzt.</summary>
    [Fact]
    public async Task MissingDiskOfTheMatchingCategory_Blocks()
    {
        await _fixture.Scanner.ScanAsync();
        Directory.Move(_fixture.Temp.Combine("anime"), _fixture.Temp.Combine("weg"));

        var plan = await PlanSingleAsync(Anime);
        Assert.Equal((ImportLevel.Blocked, null), (plan.Level, plan.TargetPath));
        Assert.Contains("käme nach „Anime“", Reasons(plan));
    }

    [Fact]
    public async Task FixedInbox_GoesBeforeTheRules()
    {
        await ConfigureAsync(inboxCategory: "dokus");

        var plan = await PlanSingleAsync(Anime);

        Assert.Equal(("dokus", "Feste Kategorie des Eingangs"), (plan.CategoryId, plan.CategoryReason));
        Assert.True(plan.IsPreselected, Reasons(plan));
    }

    [Fact]
    public async Task FixedInbox_ExistingFolderElsewhere_Asks()
    {
        _fixture.Temp.CreateFile("serien/Frieren (2023)/Season 01/Frieren S01E02.mkv", "alt");
        await ConfigureAsync(inboxCategory: "anime");

        var plan = await PlanSingleAsync(Anime);

        Assert.Equal((ImportLevel.Check, "serien", false), (plan.Level, plan.CategoryId, plan.IsNewTitleFolder));
        Assert.Contains("liegt schon in „Serien“, der Eingang ist aber für „Anime“", Reasons(plan));
    }

    [Fact]
    public async Task FixedInbox_PrefersTheFolderInItsCategory()
    {
        _fixture.Temp.CreateFile("serien/Frieren (2023)/Season 01/Frieren S01E02.mkv", "alt");
        _fixture.Temp.CreateFile("anime/Frieren (2023)/Season 01/Frieren S01E03.mkv", "neu");
        await ConfigureAsync(inboxCategory: "anime");

        var plan = await PlanSingleAsync(Anime);

        Assert.Equal((ImportLevel.Check, "anime", 2), (plan.Level, plan.CategoryId, plan.FolderAlternatives.Count));
        Assert.DoesNotContain("der Eingang ist aber", Reasons(plan));
    }

    [Fact]
    public async Task FixedInbox_OfTheOtherKind_Asks()
    {
        await ConfigureAsync(inboxCategory: "anime");

        var plan = await PlanSingleAsync("Akira (1988).mkv", 124);

        Assert.Equal((ImportLevel.Check, "filme"), (plan.Level, plan.CategoryId));
        Assert.Contains("„Akira (1988)“ ist aber ein Film", Reasons(plan));
    }

    [Fact]
    public async Task FixedInbox_WithADeletedCategory_Asks()
    {
        await ConfigureAsync(inboxCategory: "weg");

        var plan = await PlanSingleAsync(Anime);

        Assert.Equal((ImportLevel.Check, "anime"), (plan.Level, plan.CategoryId));
        Assert.Contains("gibt es nicht mehr", Reasons(plan));
        Assert.True((await _fixture.PlanAsync([plan.Selection with { CategoryId = "anime" }])).Single().IsPreselected);
    }

    /// <summary>Eine neue, noch leere Kategorie hält einen fest zugewiesenen Eingang nicht auf.</summary>
    [Fact]
    public async Task FixedInbox_IgnoresEmptyFoldersOfOtherCategories()
    {
        Directory.Delete(_fixture.Temp.Combine("dokus", "Haus des Geldes (2017)"), true);
        await ConfigureAsync(inboxCategory: "anime");

        var plan = await PlanSingleAsync(Anime);

        Assert.True(plan.IsPreselected, Reasons(plan));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ChangedRulesOrFixedCategory_UncheckWhatWouldGoElsewhere(bool changesRules)
    {
        var file = _fixture.Add(Anime);
        await Session.ReadAsync(_fixture.Inbox);
        Assert.True(Assert.Single(Session.Rows).IsSelected);

        await ConfigureAsync(s =>
        {
            if (changesRules) s.Categories[1].Rules = new CategoryRules { OriginalLanguages = ["ko"] };
        }, changesRules ? null : "dokus");
        var results = await Session.ExecuteAsync();

        Assert.Equal(ImportOutcome.Failed, Assert.Single(results).Outcome);
        Assert.Equal((file, false, changesRules ? "serien" : "dokus"), (Session.Rows[0].Path, Session.Rows[0].IsSelected, Session.Rows[0].Plan.CategoryId));
    }

    [Fact]
    public async Task RulesAndFixedCategory_AreSavedWithTheSettings()
    {
        await ConfigureAsync(inboxCategory: "anime");

        var saved = await new SettingsService(_fixture.Temp.Combine("daten", "settings.json")).GetSettingsAsync();

        Assert.Equal("anime", saved.Inboxes.Single().CategoryId);
        Assert.Equal(["ja"], saved.Categories[1].Rules.OriginalLanguages);
        Assert.Equal([TmdbGenres.Animation], saved.Categories[1].Rules.Genres);
        Assert.True(saved.Categories[0].Rules.IsEmpty);
    }
}
