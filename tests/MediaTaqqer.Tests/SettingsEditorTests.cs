using MediaTaqqer.Core.Placement;
using Bunit;
using MediaTaqqer.Components.Settings;
using MediaTaqqer.Components.Shared;
using MediaTaqqer.Core.FileSystem;
using MediaTaqqer.Core.Import;
using MediaTaqqer.Core.Naming;
using MediaTaqqer.Library.Compliance;
using MediaTaqqer.Library.Settings;
using MediaTaqqer.Library.Tests;
using MediaTaqqer.Services.Jobs;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using MudBlazor;
using MudBlazor.Extensions;
using MudBlazor.Services;

namespace MediaTaqqer.Tests;

/// <summary>Kategorien im Einstellungsformular, mit Dialog. Gespeichert wird erst mit dem ganzen Formular.</summary>
public sealed class SettingsEditorTests : BunitContext, IAsyncLifetime
{
    private readonly ImportFixture _fixture = new();
    private readonly JobService _jobs = new(NullLogger<JobService>.Instance);
    private readonly IRenderedComponent<MudDialogProvider> _dialogs;
    private AppSettings _settings = null!;

    public SettingsEditorTests()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        Services.AddMudServices();
        Services.AddSingleton(_jobs);
        Services.AddSingleton<IFileAccessPolicy>(TestAccess.Everything);
        Services.AddSingleton(_fixture.Settings);
        Services.AddSingleton(_fixture.Compliance);
        Services.AddSingleton(_fixture.Catalog);
        Services.AddSingleton(_fixture.Scanner);
        Services.AddSingleton(_fixture.Renamer);
        Services.AddSingleton(_fixture.Tracks);
        Services.AddSingleton(_fixture.Remuxer);
        Services.AddSingleton<DiskSpace>(_fixture.Disks);
        Services.AddSingleton<LibraryJobs>();
        Render<MudPopoverProvider>();
        _dialogs = Render<MudDialogProvider>();
    }

    public Task InitializeAsync() => _jobs.StartAsync(CancellationToken.None);

    async Task IAsyncLifetime.DisposeAsync()
    {
        await _jobs.StopAsync(CancellationToken.None);
        await DisposeAsync();
        _fixture.Dispose();
    }

    private async Task<IRenderedComponent<CategoriesEditor>> OpenAsync()
    {
        _settings = await _fixture.Settings.GetSettingsAsync();
        return Render<CategoriesEditor>(p => p.Add(e => e.Settings, _settings).Add(e => e.Saved, _settings.Clone()));
    }

    /// <param name="text">Sichtbarer Text oder die Beschriftung für Vorleseprogramme.</param>
    private static Task ClickAsync<T>(IRenderedComponent<T> component, string text) where T : IComponent => component.InvokeAsync(() =>
    {
        // Ohne zu warten: Ein Klick, der einen Dialog öffnet, endet erst mit diesem
        _ = component.FindAll("button").First(b => b.TextContent.Trim() == text || b.GetAttribute("aria-label") == text).ClickAsync(new());
    });

    private async Task<IRenderedComponent<CategoryDialog>> OpenDialogAsync(IRenderedComponent<CategoriesEditor> editor, string button)
    {
        await ClickAsync(editor, button);
        _dialogs.WaitForAssertion(() => Assert.Contains("Auffangkategorie", _dialogs.Markup));
        return _dialogs.FindComponent<CategoryDialog>();
    }

    private Task SetFolderAsync(int index, string path) =>
        _dialogs.InvokeAsync(() => _dialogs.FindComponents<FolderField>()[index].Instance.ValueChanged.InvokeAsync(path));

    private void SetName(string name) => _dialogs.Find("input").Input(name);

    private Task ApplyAsync() => ClickAsync(_dialogs, "Übernehmen");

    private void WaitUntilClosed() => _dialogs.WaitForAssertion(() => Assert.Empty(_dialogs.FindComponents<CategoryDialog>()));

    private string Describe() => string.Join("; ", _settings.Categories.Select(c =>
        $"{c.Id} {c.Name}{(c.IsDefault ? "*" : "")} [{string.Join(", ", c.Folders.Select(f => Path.GetRelativePath(_fixture.Temp.Path, f.Path).Replace('\\', '/')))}]"));

    /// <summary>Die Abnahme: „Anime“ mit eigenem Ordner und Profil, ohne eine Datei von Hand zu bearbeiten.</summary>
    [Fact]
    public async Task NewCategory_WithFolderProfileAndLook()
    {
        var editor = await OpenAsync();
        await OpenDialogAsync(editor, "Kategorie hinzufügen");

        SetName("Anime");
        await SetFolderAsync(0, _fixture.Temp.Combine("anime"));
        await ClickAsync(_dialogs, "Symbol Animation");
        await ClickAsync(_dialogs, "Farbe Türkis");
        var profile = _dialogs.FindComponent<ProfileSettingsEditor>().FindComponent<MudSelect<string>>();
        await _dialogs.InvokeAsync(() => profile.Instance.ValueChanged.InvokeAsync(CompliancePreset.Anime));
        await ApplyAsync();
        WaitUntilClosed();

        Assert.Equal("serien Serien* [serien]; filme Filme* [filme]; anime Anime [anime]", Describe());
        editor.WaitForAssertion(() => Assert.Contains($"Serien · Profil „{CompliancePreset.Anime}“", editor.Markup));

        await _fixture.Settings.SaveSettingsAsync(_settings);
        var saved = (await _fixture.Settings.GetSettingsAsync()).Categories[2];
        Assert.Equal(("anime", "teal", CompliancePreset.Anime, MediaKind.Show), (saved.Icon, saved.Color, saved.Profile, saved.Kind));
    }

    [Fact]
    public async Task Problems_AreShownAndKeepTheDialogOpen()
    {
        var editor = await OpenAsync();
        await OpenDialogAsync(editor, "Kategorie hinzufügen");

        await ApplyAsync();
        _dialogs.WaitForAssertion(() => Assert.Contains("noch keinen Namen", _dialogs.Find(".mud-alert").TextContent));

        SetName("serien");
        await ApplyAsync();
        _dialogs.WaitForAssertion(() => Assert.Contains("„Serien“ gibt es schon", _dialogs.Find(".mud-alert").TextContent));

        SetName("Anime");
        await ClickAsync(_dialogs, "Ordner hinzufügen");
        await SetFolderAsync(0, _fixture.Temp.Combine("serien", "anime"));
        await ApplyAsync();
        _dialogs.WaitForAssertion(() => Assert.Contains("„anime“ liegt im Zielordner „serien“", _dialogs.Find(".mud-alert").TextContent));

        await ClickAsync(_dialogs, "Abbrechen");
        WaitUntilClosed();
        Assert.Equal("serien Serien* [serien]; filme Filme* [filme]", Describe());
    }

    [Fact]
    public async Task Editing_KeepsTheIdAndFixesTheKind()
    {
        var editor = await OpenAsync();
        await OpenDialogAsync(editor, "Serien bearbeiten");
        Assert.Empty(_dialogs.FindComponents<MudToggleGroup<MediaKind>>());
        Assert.True(Switch("Auffangkategorie").Instance.Disabled); // die einzige Auffangkategorie bleibt es

        SetName("Fernsehen");
        await ClickAsync(_dialogs, "Ordner hinzufügen");
        await SetFolderAsync(1, _fixture.Temp.Combine("platte2"));
        await ClickAsync(_dialogs, "Ordner hinzufügen"); // bleibt leer und zählt nicht
        await _dialogs.InvokeAsync(() => _dialogs.FindAll("button[aria-label='Ordner nach oben']")[1].Click());
        Assert.Equal("serien Serien* [serien]; filme Filme* [filme]", Describe()); // noch nichts übernommen
        await ApplyAsync();
        WaitUntilClosed();

        Assert.Equal("serien Fernsehen* [platte2, serien]; filme Filme* [filme]", Describe());
    }

    private IRenderedComponent<MudSwitch<bool>> Switch(string label) => _dialogs.FindComponents<MudSwitch<bool>>().Single(s => s.Instance.Label == label);

    private Task SetOwnTemplatesAsync(bool isOwn) => _dialogs.InvokeAsync(() => Switch("Eigene Vorlagen").Instance.ValueChanged.InvokeAsync(isOwn));

    private IRenderedComponent<MudTextField<string>> Template(string label) =>
        _dialogs.FindComponent<LibraryNamingEditor>().FindComponents<MudTextField<string>>().Single(f => f.Instance.Label == label);

    [Fact]
    public async Task OwnTemplates_ShowAPreviewAndAreSavedWithTheCategory()
    {
        var editor = await OpenAsync();
        await OpenDialogAsync(editor, "Serien bearbeiten");
        Assert.Empty(_dialogs.FindComponents<LibraryNamingEditor>());

        await SetOwnTemplatesAsync(true);

        // Nur die Vorlagen der eigenen Art, zu Beginn wie die globalen
        var labels = _dialogs.FindComponent<LibraryNamingEditor>().FindComponents<MudTextField<string>>().Select(f => f.Instance.Label);
        Assert.Equal(["Serienordner", "Staffelordner", "Folge"], labels);
        Template("Folge").Find("input").Input("{Staffel}x{Folge:00} {Titel}");
        _dialogs.WaitForAssertion(() => Assert.Contains("Season 01/1x05 Titel der Folge.mkv", _dialogs.Find(".naming-preview").TextContent));
        Assert.DoesNotContain("Das Boot", _dialogs.Markup);

        await ApplyAsync();
        WaitUntilClosed();

        Assert.Equal("{Staffel}x{Folge:00} {Titel}", _settings.Categories[0].Naming!.Episode);
        Assert.Null(_settings.Categories[1].Naming);
        Assert.Equal(LibraryNamingSettings.DefaultEpisode, _settings.LibraryNaming.Episode);
        editor.WaitForAssertion(() => Assert.Contains("eigene Vorlagen", editor.Markup));

        await _fixture.Settings.SaveSettingsAsync(_settings);
        Assert.Equal("{Staffel}x{Folge:00} {Titel}", (await _fixture.Settings.GetSettingsAsync()).Categories[0].Naming!.Episode);
    }

    [Fact]
    public async Task OwnTemplates_MustBeValidAndCanBeGivenUp()
    {
        await _fixture.ConfigureAsync(s => s.Categories =
        [
            new LibraryCategory { Id = "filme", Name = "Filme", Kind = MediaKind.Movie, IsDefault = true, Naming = new LibraryNamingSettings { Movie = "{Titel}" } }
        ]);
        var editor = await OpenAsync();
        await OpenDialogAsync(editor, "Filme bearbeiten");
        Assert.Equal(["Film (Ordner und Datei)"], _dialogs.FindComponent<LibraryNamingEditor>().FindComponents<MudTextField<string>>().Select(f => f.Instance.Label));

        Template("Film (Ordner und Datei)").Find("input").Input("{Jahr}");
        await ApplyAsync();
        _dialogs.WaitForAssertion(() => Assert.Contains("„Filme“: Der Platzhalter {Titel} fehlt.", _dialogs.Find(".mud-alert").TextContent));

        await SetOwnTemplatesAsync(false);
        await ApplyAsync();
        WaitUntilClosed();

        Assert.Null(_settings.Categories[0].Naming);
    }

    private IRenderedComponent<MudSelect<string>> LanguageSelect() =>
        _dialogs.FindComponents<MudSelect<string>>().Single(s => s.Instance.Label == "Titelsprache");

    private Task ChooseLanguageAsync(string language) => _dialogs.InvokeAsync(() => LanguageSelect().Instance.ValueChanged.InvokeAsync(language));

    [Fact]
    public async Task TitleLanguage_IsSavedWithTheCategoryAndCanBeGivenUp()
    {
        var editor = await OpenAsync();
        await OpenDialogAsync(editor, "Serien bearbeiten");
        _dialogs.WaitForAssertion(() => Assert.Contains("Wie global: Deutsch (de-DE)", _dialogs.Markup));

        await ChooseLanguageAsync("en-US");
        await ApplyAsync();
        WaitUntilClosed();

        Assert.Equal(("en-US", null), (_settings.Categories[0].TitleLanguage, _settings.Categories[1].TitleLanguage));
        editor.WaitForAssertion(() => Assert.Contains("Titel: Englisch (en-US)", editor.Markup));
        await _fixture.Settings.SaveSettingsAsync(_settings);
        Assert.Equal("en-US", (await _fixture.Settings.GetSettingsAsync()).Categories[0].TitleLanguage);

        // Wer etwas Abweichendes hat, sieht es gleich
        await OpenDialogAsync(editor, "Serien bearbeiten");
        Assert.Equal("en-US", LanguageSelect().Instance.GetState(x => x.Value));
        await ChooseLanguageAsync("global");
        await ApplyAsync();
        WaitUntilClosed();

        Assert.Null(_settings.Categories[0].TitleLanguage);
        editor.WaitForAssertion(() => Assert.DoesNotContain("Titel: ", editor.Markup));
    }

    private Task ChooseTemplateAsync(string key) =>
        _dialogs.InvokeAsync(() => _dialogs.FindComponent<MudToggleGroup<string>>().Instance.ValueChanged.InvokeAsync(key));

    private IRenderedComponent<MudSelect<T>> Select<T>(string label) => _dialogs.FindComponents<MudSelect<T>>().Single(s => s.Instance.Label == label);

    [Fact]
    public async Task Template_FillsKindIconRuleAndProfile()
    {
        var editor = await OpenAsync();
        await OpenDialogAsync(editor, "Kategorie hinzufügen");

        await ChooseTemplateAsync("anime-movies");
        _dialogs.WaitForAssertion(() => Assert.Equal("Anime Filme", _dialogs.Find("input").GetAttribute("value")));
        await ApplyAsync();
        WaitUntilClosed();

        var category = _settings.Categories[2];
        Assert.Equal(("anime-filme", MediaKind.Movie, "anime", CompliancePreset.Anime), (category.Id, category.Kind, category.Icon, category.Profile));
        Assert.Equal(["ja"], category.Rules.OriginalLanguages);
        Assert.Equal([TmdbGenres.Animation], category.Rules.Genres);
        editor.WaitForAssertion(() => Assert.Contains("Regel: Originalsprache Japanisch und Genre Animation", editor.Markup));
    }

    /// <summary>Die Vorlage ist nur eine Starthilfe: Wer etwas anderes wählt oder selbst benennt, behält das.</summary>
    [Fact]
    public async Task Template_CanBeChangedAndGivenUp()
    {
        var editor = await OpenAsync();
        await OpenDialogAsync(editor, "Kategorie hinzufügen");

        await ChooseTemplateAsync("anime");
        await ChooseTemplateAsync("documentaries");
        _dialogs.WaitForAssertion(() => Assert.Equal("Dokus", _dialogs.Find("input").GetAttribute("value")));
        SetName("Wissen");
        await ChooseTemplateAsync("empty");
        await ChooseTemplateAsync("documentaries");
        await ApplyAsync();
        WaitUntilClosed();

        var category = _settings.Categories[2];
        Assert.Equal(("Wissen", MediaKind.Show, "nature", CompliancePreset.German), (category.Name, category.Kind, category.Icon, category.Profile));
        Assert.Empty(category.Rules.OriginalLanguages);
        Assert.Equal([TmdbGenres.Documentary], category.Rules.Genres);

        // Beim Bearbeiten gibt es keine Vorlagen mehr
        await OpenDialogAsync(editor, "Wissen bearbeiten");
        Assert.Empty(_dialogs.FindComponents<MudToggleGroup<string>>());
    }

    [Fact]
    public async Task Rules_AreEditedAndKeptToTheGenresOfTheKind()
    {
        var editor = await OpenAsync();
        await OpenDialogAsync(editor, "Kategorie hinzufügen");
        SetName("Krimi");
        await _dialogs.InvokeAsync(() => _dialogs.Find(".mud-expand-panel-header").Click());

        await _dialogs.InvokeAsync(() => Select<string>("Originalsprache").Instance.SelectedValuesChanged.InvokeAsync(["en", "de"]));
        await _dialogs.InvokeAsync(() => Select<int>("Genre").Instance.SelectedValuesChanged.InvokeAsync([80, 10759]));

        // „Action & Adventure“ gibt es nur bei Serien
        await _dialogs.InvokeAsync(() => _dialogs.FindComponent<MudToggleGroup<MediaKind>>().Instance.ValueChanged.InvokeAsync(MediaKind.Movie));
        await ApplyAsync();
        WaitUntilClosed();

        var category = _settings.Categories[2];
        Assert.Equal(["en", "de"], category.Rules.OriginalLanguages);
        Assert.Equal([80], category.Rules.Genres);
        await _fixture.Settings.SaveSettingsAsync(_settings);
        Assert.Equal([80], (await _fixture.Settings.GetSettingsAsync()).Categories[2].Rules.Genres);
    }

    [Fact]
    public async Task Inbox_CanBeFixedToACategory()
    {
        await _fixture.ConfigureAsync(s => s.Inboxes.Add(_fixture.Inbox));
        _settings = await _fixture.Settings.GetSettingsAsync();
        var inboxes = Render<ImportSettingsEditor>(p => p.Add(e => e.Settings, _settings));
        var select = inboxes.FindComponents<MudSelect<string>>().Single(s => s.Instance.Label == "Kategorie");

        await inboxes.InvokeAsync(() => select.Instance.ValueChanged.InvokeAsync("filme"));
        Assert.Equal("filme", _settings.Inboxes[0].CategoryId);
        Assert.Null(ImportSettingsValidator.GetProblem(_settings, _settings));

        await inboxes.InvokeAsync(() => select.Instance.ValueChanged.InvokeAsync(string.Empty));
        Assert.Null(_settings.Inboxes[0].CategoryId);
    }

    [Fact]
    public async Task Deleting_SetsItsInboxesBackToAutomatic()
    {
        await _fixture.ConfigureAsync(s => s.Inboxes.Add(new InboxSettings { Path = _fixture.Inbox.Path, CategoryId = "filme" }));
        var editor = await OpenAsync();

        await ClickAsync(editor, "Filme löschen");
        _dialogs.WaitForAssertion(() => Assert.Contains("danach auf „Automatisch“", _dialogs.Markup));
        await ClickAsync(_dialogs, "Löschen");

        editor.WaitForAssertion(() => Assert.Null(_settings.Inboxes[0].CategoryId));
    }

    [Fact]
    public async Task Order_CanBeChanged()
    {
        var editor = await OpenAsync();
        Assert.True(editor.Find("button[aria-label='Serien nach oben']").HasAttribute("disabled"));

        await ClickAsync(editor, "Filme nach oben");

        Assert.Equal("filme Filme* [filme]; serien Serien* [serien]", Describe());
    }

    [Fact]
    public async Task Folder_BecomesACategoryOfItsOwn()
    {
        await _fixture.ConfigureAsync(s => s.Libraries.Add(new LibrarySettings { Kind = MediaKind.Show, Path = _fixture.Temp.Combine("anime") }));
        _fixture.Temp.CreateFile("anime/Dark (2017)/Season 01/S01E01.mkv");
        var editor = await OpenAsync();
        Assert.Equal(2, editor.FindAll("button").Count(b => b.TextContent.Contains("In eigene Kategorie")));

        await editor.InvokeAsync(() => { _ = editor.FindAll("button").Last(b => b.TextContent.Contains("In eigene Kategorie")).ClickAsync(new()); });
        _dialogs.WaitForAssertion(() => Assert.Equal("Anime", _dialogs.Find("input").GetAttribute("value")));
        await ApplyAsync();
        WaitUntilClosed();

        Assert.Equal("serien Serien* [serien]; filme Filme* [filme]; anime Anime [anime]", Describe());
        Assert.Equal(["Dark (2017)/Season 01/S01E01.mkv"], _fixture.FilesIn("anime"));
    }

    [Fact]
    public async Task SavedOverlap_IsShownUntilItIsResolved()
    {
        await _fixture.ConfigureAsync(s => s.Libraries.Add(new LibrarySettings { Kind = MediaKind.Show, Path = _fixture.Temp.Combine("serien", "anime") }));
        var editor = await OpenAsync();
        Assert.Contains("„anime“ liegt im Zielordner „serien“", editor.Find(".mud-alert").TextContent);

        await OpenDialogAsync(editor, "Serien bearbeiten");
        await ClickAsync(_dialogs, "Ordner entfernen");
        await ApplyAsync();

        editor.WaitForAssertion(() => Assert.Empty(editor.FindAll(".mud-alert")));
    }

    [Fact]
    public async Task Deleting_NamesTitlesAndFolders_AndKeepsTheFiles()
    {
        _fixture.Temp.CreateFile("serien/Dark (2017)/Season 01/S01E01.mkv");
        await _fixture.Scanner.ScanAsync();
        var editor = await OpenAsync();

        await ClickAsync(editor, "Serien löschen");
        _dialogs.WaitForAssertion(() => Assert.Contains("Es werden keine Dateien gelöscht.", _dialogs.Markup));
        Assert.Contains("1 Titel verlässt", _dialogs.Markup);
        Assert.Contains(_fixture.Temp.Combine("serien"), _dialogs.Markup);
        await ClickAsync(_dialogs, "Löschen");
        editor.WaitForAssertion(() => Assert.Equal("filme Filme* [filme]", Describe()));

        // Die letzte bleibt, sonst entstünden beim Laden wieder die alten
        await ClickAsync(editor, "Filme löschen");
        Assert.Contains("letzte Kategorie", Assert.Single(Services.GetRequiredService<ISnackbar>().ShownSnackbars).Message);

        await _fixture.Settings.SaveSettingsAsync(_settings);
        await _fixture.Scanner.ScanAsync();
        Assert.Empty(_fixture.Catalog.GetTitles());
        Assert.Equal(["Dark (2017)/Season 01/S01E01.mkv"], _fixture.FilesIn("serien"));
    }

    [Fact]
    public async Task DefaultCategory_IsNotDeletedWhileThereAreOthers()
    {
        await _fixture.ConfigureAsync(s => s.Categories =
        [
            new LibraryCategory { Id = "serien", Name = "Serien", Kind = MediaKind.Show, IsDefault = true },
            new LibraryCategory { Id = "anime", Name = "Anime", Kind = MediaKind.Show }
        ]);
        var editor = await OpenAsync();
        await ClickAsync(editor, "Serien löschen");
        Assert.Contains("Auffangkategorie", Assert.Single(Services.GetRequiredService<ISnackbar>().ShownSnackbars).Message);

        await OpenDialogAsync(editor, "Anime bearbeiten");
        await _dialogs.InvokeAsync(() => Switch("Auffangkategorie").Instance.ValueChanged.InvokeAsync(true));
        await ApplyAsync();
        WaitUntilClosed();

        Assert.Equal("serien Serien []; anime Anime* []", Describe());
    }

    [Fact]
    public async Task StrategyAndReserve_AppearWithTheSecondFolder()
    {
        var editor = await OpenAsync();
        Assert.Empty(editor.FindAll(".placement-reserve"));
        await OpenDialogAsync(editor, "Serien bearbeiten");
        Assert.Empty(_dialogs.FindComponents<MudSelect<PlacementStrategy>>());

        await ClickAsync(_dialogs, "Ordner hinzufügen");
        await SetFolderAsync(1, _fixture.Temp.Combine("serien2"));
        _dialogs.WaitForAssertion(() => Assert.Single(_dialogs.FindComponents<MudSelect<PlacementStrategy>>()));
        var strategy = _dialogs.FindComponent<MudSelect<PlacementStrategy>>();
        await _dialogs.InvokeAsync(() => strategy.Instance.ValueChanged.InvokeAsync(PlacementStrategy.ListOrder));
        await ApplyAsync();
        WaitUntilClosed();

        editor.WaitForAssertion(() => Assert.Single(editor.FindAll(".placement-reserve")));
        var fields = editor.FindComponents<MudNumericField<int>>();
        await editor.InvokeAsync(() => fields[0].Instance.ValueChanged.InvokeAsync(50));
        await editor.InvokeAsync(() => fields[1].Instance.ValueChanged.InvokeAsync(5));

        await _fixture.Settings.SaveSettingsAsync(_settings);
        var saved = await _fixture.Settings.GetSettingsAsync();
        Assert.Equal(PlacementStrategy.ListOrder, saved.Categories[0].Strategy);
        Assert.Equal((50, 5), (saved.Placement.ReserveGigabytes, saved.Placement.ReservePercent));
    }

    [Theory]
    [InlineData(LibraryJobs.JobKey)]
    [InlineData(InboxJobs.JobKey)]
    public async Task RunningJob_LocksFoldersButNotTheName(string jobKey)
    {
        var release = new TaskCompletionSource();
        var editor = await OpenAsync();
        bool IsLocked(string label) => editor.Find($"button[aria-label='{label}']").HasAttribute("disabled");
        Assert.False(IsLocked("Serien löschen"));

        var job = _jobs.Enqueue(new JobRequest(jobKey, "Test", JobLane.Background, async (_, _) =>
        {
            await release.Task;
            return new JobOutcome("fertig");
        }));
        editor.WaitForAssertion(() => Assert.True(IsLocked("Serien löschen")));
        await OpenDialogAsync(editor, "Serien bearbeiten");
        Assert.True(_dialogs.FindComponent<FolderField>().Instance.Disabled);
        SetName("Fernsehen");
        await ApplyAsync();
        WaitUntilClosed();
        Assert.Equal("serien Fernsehen* [serien]; filme Filme* [filme]", Describe());

        release.SetResult();
        await job.Completion;
        editor.WaitForAssertion(() => Assert.False(IsLocked("Fernsehen löschen")));
    }
}
