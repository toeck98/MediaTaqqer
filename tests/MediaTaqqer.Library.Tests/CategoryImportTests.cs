using MediaTaqqer.Core.Import;
using MediaTaqqer.Core.Naming;
using MediaTaqqer.Library.Import;
using MediaTaqqer.Library.Settings;

namespace MediaTaqqer.Library.Tests;

/// <summary>Der Eingang, wenn es neben „Serien“ und „Filme“ weitere Kategorien derselben Art gibt.</summary>
public sealed class CategoryImportTests : IDisposable
{
    private readonly ImportFixture _fixture = new();
    private InboxSession Session => _fixture.Session;

    public CategoryImportTests()
    {
        Directory.CreateDirectory(_fixture.Temp.Combine("anime"));
        ConfigureAsync().GetAwaiter().GetResult();
    }

    public void Dispose() => _fixture.Dispose();

    private LibraryCategory Category(string id, string name, MediaKind kind, bool isDefault, params string[] folders) => new()
    {
        Id = id, Name = name, Kind = kind, IsDefault = isDefault, Folders = folders.Select(f => new CategoryFolder { Path = _fixture.Temp.Combine(f.Split('/')) }).ToList()
    };

    private Task ConfigureAsync(Action<AppSettings>? change = null) => _fixture.ConfigureAsync(s =>
    {
        s.Categories =
        [
            Category("serien", "Serien", MediaKind.Show, true, "serien"),
            Category("anime", "Anime", MediaKind.Show, false, "anime"),
            Category("filme", "Filme", MediaKind.Movie, true, "filme")
        ];
        change?.Invoke(s);
    });

    /// <summary>In beiden Ordnern für Serien liegt schon etwas, sonst fragt der Eingang nach dem Laufwerk.</summary>
    private void FillFolders()
    {
        _fixture.Temp.CreateFile("serien/Haus des Geldes (2017)/Season 01/S01E01.mkv", "a");
        _fixture.Temp.CreateFile("anime/Das Büro (2005)/Season 01/S01E01.mkv", "b");
    }

    private async Task<ImportPlanItem> PlanSingleAsync(string fileName = "Dark.S01E02.mkv", int? minutes = null)
    {
        _fixture.Add(fileName, minutes);
        return Assert.Single(await _fixture.PlanAsync());
    }

    private async Task<ImportPlanItem> PlanAgainAsync(ImportSelection selection) => Assert.Single(await _fixture.PlanAsync([selection]));

    private static string Reasons(ImportPlanItem plan) => string.Join(" ", plan.Issues.Select(i => i.Message));

    private string Target(ImportPlanItem plan) => Path.GetRelativePath(_fixture.Temp.Path, plan.TargetPath!).Replace('\\', '/').Split('/')[0];

    [Fact]
    public async Task NewShow_AsksBecauseItCouldBelongToEither()
    {
        var plan = await PlanSingleAsync();

        Assert.Equal((ImportLevel.Check, "serien", "serien", false), (plan.Level, plan.CategoryId, Target(plan), plan.IsPreselected));
        Assert.Contains("Gehört der Titel zu „Serien“ oder „Anime“?", Reasons(plan));
        Assert.True(plan.CanExecute); // ein Haken genügt, wenn der Vorschlag stimmt
    }

    [Fact]
    public async Task NewMovie_IsSureWithASingleMovieCategory()
    {
        var plan = await PlanSingleAsync("Inception (2010).mkv", 148);

        Assert.True(plan is { IsPreselected: true, CategoryId: "filme" }, Reasons(plan));
    }

    [Fact]
    public async Task ExistingFolder_DecidesWithoutAsking()
    {
        _fixture.Temp.CreateFile("anime/Dark (2017)/Season 01/Dark S01E01.mkv", "alt");

        var plan = await PlanSingleAsync();

        Assert.True(plan is { IsPreselected: true, IsNewTitleFolder: false, CategoryId: "anime" }, Reasons(plan));
    }

    [Fact]
    public async Task ChosenCategory_IsSure_AndCoversTheChoiceOfAFolder()
    {
        FillFolders();
        var plan = await PlanSingleAsync();

        var chosen = await PlanAgainAsync(plan.Selection with { CategoryId = "anime" });
        Assert.True(chosen is { IsPreselected: true, IsNewTitleFolder: true, CategoryId: "anime" }, Reasons(chosen));
        Assert.Equal("anime", Target(chosen));

        chosen = await PlanAgainAsync(plan.Selection with { LibraryPath = _fixture.Temp.Combine("anime") });
        Assert.True(chosen is { IsPreselected: true, CategoryId: "anime" }, Reasons(chosen));

        // Eine gelöschte Kategorie oder eine der anderen Art gilt als nicht gewählt
        foreach (var id in new[] { "gelöscht", "filme" })
        {
            chosen = await PlanAgainAsync(plan.Selection with { CategoryId = id });
            Assert.Equal((ImportLevel.Check, "serien"), (chosen.Level, chosen.CategoryId));
        }
    }

    /// <summary>Wer sich für „Serien“ entschieden hat, soll nicht wegen einer neuen, noch leeren Kategorie weiter gefragt werden.</summary>
    [Fact]
    public async Task EmptyFolder_OnlyMattersWhereTheShowGoes()
    {
        _fixture.Temp.CreateFile("serien/Haus des Geldes (2017)/Season 01/S01E01.mkv", "a");
        var plan = await PlanSingleAsync();
        Assert.Contains("noch leer", Reasons(plan));

        Assert.True((await PlanAgainAsync(plan.Selection with { CategoryId = "serien" })).IsPreselected);

        var chosen = await PlanAgainAsync(plan.Selection with { CategoryId = "anime" });
        Assert.Equal(ImportLevel.Check, chosen.Level);
        Assert.Contains("Ist das Laufwerk eingehängt?", Assert.Single(chosen.Issues).Message);
    }

    [Fact]
    public async Task ChosenCategory_GoesBeforeAnExistingFolderElsewhere_ButSaysSo()
    {
        _fixture.Temp.CreateFile("serien/Dark (2017)/Season 01/Dark S01E02.mkv", "alt");
        var plan = await PlanSingleAsync();

        var chosen = await PlanAgainAsync(plan.Selection with { CategoryId = "anime" });

        Assert.Equal((ImportLevel.Check, "anime", true), (chosen.Level, chosen.CategoryId, chosen.IsNewTitleFolder));
        Assert.Contains("liegt schon in „Serien“. In „Anime“ entsteht ein zweiter Ordner.", Reasons(chosen));
        Assert.Contains(Path.Combine("serien", "Dark (2017)"), Assert.Single(chosen.Existing).Path); // dieselbe Folge fällt trotzdem auf
    }

    [Fact]
    public async Task SameShowInBothCategories_NamesThem()
    {
        _fixture.Temp.CreateFile("serien/Dark (2017)/Season 01/Dark S01E01.mkv", "a");
        _fixture.Temp.CreateFile("anime/Dark (2017)/Season 01/Dark S01E01.mkv", "b");

        var plan = await PlanSingleAsync();
        Assert.Equal((ImportLevel.Check, 2), (plan.Level, plan.FolderAlternatives.Count));
        Assert.Contains("gibt es in „Serien“ und „Anime“. Vorgeschlagen ist „Serien“.", Reasons(plan));

        var chosen = await PlanAgainAsync(plan.Selection with { CategoryId = "anime" });
        Assert.True(chosen is { IsPreselected: true, IsNewTitleFolder: false, CategoryId: "anime" }, Reasons(chosen));

        chosen = await PlanAgainAsync(plan.Selection with { FolderPath = _fixture.Temp.Combine("anime", "Dark (2017)") });
        Assert.True(chosen is { IsPreselected: true, CategoryId: "anime" }, Reasons(chosen));
    }

    [Fact]
    public async Task MissingCategory_IsNeverReplacedByAnother()
    {
        FillFolders();
        await _fixture.Scanner.ScanAsync();
        Directory.Move(_fixture.Temp.Combine("serien"), _fixture.Temp.Combine("weg"));

        var plan = await PlanSingleAsync();
        Assert.Equal((ImportLevel.Blocked, null), (plan.Level, plan.TargetPath));
        Assert.Contains("käme nach „Serien“", Reasons(plan));

        // „Anime“ ist da und darf gewählt werden, der fehlende Ordner bleibt ein Hinweis
        var chosen = await PlanAgainAsync(plan.Selection with { CategoryId = "anime" });
        Assert.Equal((ImportLevel.Check, "anime"), (chosen.Level, chosen.CategoryId));
        Assert.Contains("nicht erreichbar", Reasons(chosen));
    }

    [Fact]
    public async Task MovieWithoutAFolder_StaysInItsCategory()
    {
        await ConfigureAsync(s => s.Categories.Add(Category("anime-filme", "Anime Filme", MediaKind.Movie, false, "animefilme")));
        _fixture.Temp.CreateFile("animefilme/Inception (2010).mkv", "alt");
        await _fixture.Scanner.ScanAsync();

        var plan = await PlanSingleAsync("Inception.2010.mkv", 148);

        Assert.Equal((ImportLevel.Check, "anime-filme"), (plan.Level, plan.CategoryId));
        Assert.Contains("ohne eigenen Ordner", Reasons(plan));
        Assert.DoesNotContain("Gehört der Titel", Reasons(plan));
    }

    /// <summary>Die Abnahme: Anime bekommt einen Ordner, danach läuft es ohne Rückfrage, auch von allein.</summary>
    [Fact]
    public async Task Automation_LeavesNewShowsAlone_AndImportsLaterEpisodes()
    {
        FillFolders();
        var first = _fixture.Add("Dark.S01E01.mkv");
        var added = await Session.AddAsync(_fixture.Inbox, [first]);
        Assert.Empty(await Session.ExecuteSureAsync(added));

        await Session.SetFolderAsync([first], null, null, "anime");
        Assert.True(Assert.Single(Session.Rows).IsSelected);
        Assert.Empty(await Session.ExecuteSureAsync(added)); // entschieden hat ein Mensch, der auch einsortiert
        await Session.ExecuteAsync();
        Assert.Equal(2, _fixture.FilesIn("anime").Count);

        added = await Session.AddAsync(_fixture.Inbox, [_fixture.Add("Dark.S01E02.mkv")]);
        Assert.Single(await Session.ExecuteSureAsync(added));
        Assert.Equal(3, _fixture.FilesIn("anime").Count);
        Assert.Single(_fixture.FilesIn("serien"));
    }

    [Fact]
    public async Task Assigning_CanSetTheCategoryToo_AndSurvivesNewArrivals()
    {
        FillFolders();
        var office = _fixture.Add("The Office S01E01.mkv");
        await Session.ReadAsync(_fixture.Inbox);

        await Session.AssignAsync([office], new ManualChoice(MediaKind.Show, 4), "anime");
        await Session.AddAsync(_fixture.Inbox, [office, _fixture.Add("Dark.S01E01.mkv")]);

        var plan = Session.Rows.Single(r => r.Path == office).Plan;
        Assert.True(plan is { IsPreselected: true, CategoryId: "anime" }, Reasons(plan));
    }

    [Fact]
    public async Task ChangedCategories_AreAppliedBeforeImporting()
    {
        await ConfigureAsync(s => s.Categories.RemoveAt(1));
        _fixture.Add("Dark.S01E01.mkv");
        _fixture.Add("Inception (2010).mkv", 148);
        await Session.ReadAsync(_fixture.Inbox);
        Assert.All(Session.Rows, r => Assert.True(r.IsSelected));

        // In den Einstellungen kommt „Anime“ dazu und ist jetzt die Auffangkategorie
        await ConfigureAsync(s => (s.Categories[0].IsDefault, s.Categories[1].IsDefault) = (false, true));
        var results = await Session.ExecuteAsync();

        Assert.Single(_fixture.FilesIn("filme"));
        Assert.Equal(["Dark.S01E01.mkv"], _fixture.FilesIn("eingang"));
        Assert.Contains("Kategorien haben sich geändert", results.Single(r => r.Outcome == ImportOutcome.Failed).Error);
        var row = Assert.Single(Session.Rows);
        Assert.Equal((false, "anime"), (row.IsSelected, row.Plan.CategoryId));
        Assert.Contains("Kategorien haben sich geändert", row.Error);

        // Wer hingesehen und den Haken neu gesetzt hat, kann einsortieren
        Session.SetChecked([row.Path], true);
        Assert.Equal(ImportOutcome.Success, Assert.Single(await Session.ExecuteAsync()).Outcome);
        Assert.Single(_fixture.FilesIn("anime"));
    }

    [Fact]
    public async Task ChangedFolder_UnchecksWhatWouldGoElsewhere()
    {
        await ConfigureAsync(s => s.Categories.RemoveAt(1));
        _fixture.Add("Dark.S01E01.mkv");
        var movie = _fixture.Add("Inception (2010).mkv", 148);
        await Session.ReadAsync(_fixture.Inbox);

        await ConfigureAsync(s =>
        {
            s.Categories.RemoveAt(1);
            s.Categories[0].Folders[0].Path = _fixture.Temp.Combine("anime");
        });
        await Session.SetChoiceAsync([movie], ExistingFileChoice.Ask); // irgendeine Änderung plant neu

        Assert.Equal(["Inception (2010).mkv"], Session.Rows.Where(r => r.IsSelected).Select(r => Path.GetFileName(r.Path)));
        Assert.Equal("anime", Target(Session.Rows.Single(r => r.Path != movie).Plan));
    }

    private static LibraryNamingSettings ShortNames => new()
    {
        Movie = "{Titel} {Jahr}", ShowFolder = "{Serie}", SeasonFolder = "Staffel {Staffel}", Episode = "{Staffel}x{Folge:00}"
    };

    private string Relative(ImportPlanItem plan) => Path.GetRelativePath(_fixture.Temp.Path, plan.TargetPath!).Replace('\\', '/');

    [Fact]
    public async Task Templates_FollowTheCategory()
    {
        await ConfigureAsync(s => s.Categories[1].Naming = ShortNames);
        FillFolders();
        var plan = await PlanSingleAsync();
        Assert.Equal("serien/Dark (2017) [tmdbid-1]/Season 01/Dark S01E02 Titel 2.mkv", Relative(plan));

        var chosen = await PlanAgainAsync(plan.Selection with { CategoryId = "anime" });
        Assert.Equal("anime/Dark/Staffel 1/1x02.mkv", Relative(chosen));
    }

    [Fact]
    public async Task Templates_AlsoNameNewFilesInExistingFolders()
    {
        await ConfigureAsync(s => s.Categories[1].Naming = ShortNames);
        _fixture.Temp.CreateFile("anime/Dark (2017)/Season 01/S01E01.mkv", "alt");

        Assert.Equal("anime/Dark (2017)/Season 01/1x02.mkv", Relative(await PlanSingleAsync()));
    }

    [Fact]
    public async Task ChangedTemplates_UncheckWhatWouldGetAnotherName()
    {
        await ConfigureAsync(s => s.Categories.RemoveAt(1));
        _fixture.Add("Dark.S01E01.mkv");
        var movie = _fixture.Add("Inception (2010).mkv", 148);
        await Session.ReadAsync(_fixture.Inbox);

        await ConfigureAsync(s =>
        {
            s.Categories.RemoveAt(1);
            s.Categories[0].Naming = ShortNames;
        });
        await Session.SetChoiceAsync([movie], ExistingFileChoice.Ask);

        Assert.Equal([movie], Session.Rows.Where(r => r.IsSelected).Select(r => r.Path));
        Assert.EndsWith("1x01.mkv", Session.Rows.Single(r => r.Path != movie).Plan.TargetPath);
    }

    [Fact]
    public void Templates_AreCopiedWithTheSettings()
    {
        var settings = new AppSettings { Categories = [new LibraryCategory { Id = "a", Name = "A", Kind = MediaKind.Show, Naming = ShortNames }] };

        var copy = settings.Clone();
        copy.Categories[0].Naming!.Episode = "anders";

        Assert.Equal(ShortNames.Episode, settings.Categories[0].Naming!.Episode);
    }

    [Theory]
    [InlineData(MediaKind.Show, "{Serie}", "{Titel}", "„Anime“: Der Platzhalter {Staffel} fehlt.")]
    [InlineData(MediaKind.Movie, "{Titel}", "kaputt", null)] // Vorlagen der anderen Art benutzt die Kategorie nicht
    [InlineData(MediaKind.Movie, "{Serie}", "{Titel}", "„Anime“: Unbekannter Platzhalter {Serie}")]
    public void TemplateProblems_NameTheCategory(MediaKind kind, string folder, string episode, string? expected)
    {
        var naming = kind == MediaKind.Show ? new LibraryNamingSettings { ShowFolder = folder, Episode = episode } : new LibraryNamingSettings { Movie = folder, Episode = episode };
        var settings = new AppSettings { Categories = [new LibraryCategory { Id = "anime", Name = "Anime", Kind = kind, Naming = naming }] };

        var problem = ImportSettingsValidator.GetProblem(settings);

        if (expected == null) Assert.Null(problem);
        else Assert.StartsWith(expected, problem);
    }

    /// <summary>Name, Symbol und Profil ändern kein Ziel, also bleibt auch jeder Haken.</summary>
    [Fact]
    public async Task RenamedCategory_ChangesNothingInTheInbox()
    {
        _fixture.Temp.CreateFile("anime/Dark (2017)/Season 01/Dark S01E01.mkv", "alt");
        _fixture.Add("Dark.S01E02.mkv");
        await Session.ReadAsync(_fixture.Inbox);

        await ConfigureAsync(s => (s.Categories[1].Name, s.Categories[1].Icon) = ("Zeichentrick", "star"));

        Assert.Equal(ImportOutcome.Success, Assert.Single(await Session.ExecuteAsync()).Outcome);
        Assert.Equal(2, _fixture.FilesIn("anime").Count);
    }
}
