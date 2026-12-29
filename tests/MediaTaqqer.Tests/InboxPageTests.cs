using MediaTaqqer.Core.Placement;
using Bunit;
using MediaTaqqer.Components.Pages;
using MediaTaqqer.Components.Settings;
using MediaTaqqer.Components.Shared;
using MediaTaqqer.Core.FileSystem;
using MediaTaqqer.Core.Import;
using MediaTaqqer.Core.Naming;
using MediaTaqqer.Library.Import;
using MediaTaqqer.Library.Tests;
using MediaTaqqer.Services.Jobs;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using MudBlazor;
using MudBlazor.Services;

namespace MediaTaqqer.Tests;

public sealed class InboxPageTests : BunitContext, IAsyncLifetime
{
    private readonly ImportFixture _fixture = new();
    private readonly JobService _jobs = new(NullLogger<JobService>.Instance);

    public InboxPageTests()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        Services.AddMudServices();
        Services.AddSingleton(_jobs);
        Services.AddSingleton<IFileAccessPolicy>(TestAccess.Everything);
        Services.AddSingleton(_fixture.Settings);
        Services.AddSingleton(_fixture.Sessions);
        Services.AddSingleton(_fixture.Tmdb);
        Services.AddSingleton(_fixture.EpisodeResolver);
        Services.AddSingleton(_fixture.Decisions);
        Services.AddSingleton(new MediaTaqqer.Library.Catalog.TitleMover(
            new FileTransfer(TestAccess.Everything, new FileOperations(TestAccess.Everything), _fixture.Disks),
            new FileOperations(TestAccess.Everything),
            _fixture.Disks,
            _fixture.History,
            _fixture.Scanner,
            TestAccess.Everything));
    }

    public Task InitializeAsync() => _jobs.StartAsync(CancellationToken.None);

    async Task IAsyncLifetime.DisposeAsync()
    {
        await _jobs.StopAsync(CancellationToken.None);
        await DisposeAsync();
        _fixture.Dispose();
    }

    /// <summary>Suchen und Klicken in einem Schritt, damit dazwischen nichts neu gezeichnet wird.</summary>
    private static Task ClickAsync(IRenderedComponent<Inbox> page, string text) =>
        page.InvokeAsync(() => page.FindAll("button").First(b => b.TextContent.Contains(text)).Click());

    private async Task<IRenderedComponent<Inbox>> OpenAsync()
    {
        await _fixture.ConfigureAsync(s => s.Inboxes.Add(_fixture.Inbox));
        Render<MudPopoverProvider>();
        return Render<Inbox>();
    }

    [Fact]
    public void WithoutSettings_ThePageSaysWhatIsMissing()
    {
        var page = Render<Inbox>();

        page.WaitForAssertion(() => Assert.Contains("fehlt noch: ein Eingangsordner", page.Markup));
        Assert.Empty(page.FindAll("button"));
    }

    [Fact]
    public async Task ReadingAndImporting_WorksWithTwoClicks()
    {
        _fixture.Add("Dark.S01E01.mkv");
        _fixture.Add("Dune.mkv", 155);
        var page = await OpenAsync();

        await ClickAsync(page, "Einlesen");
        page.WaitForAssertion(() => Assert.False(page.FindAll("button").First(b => b.TextContent.Contains("1 Datei einsortieren")).HasAttribute("disabled")), TimeSpan.FromSeconds(10));
        Assert.Contains("Dark (2017) S01E01 Titel 1", page.Markup);
        Assert.Contains("2 Titel heißen so", page.Markup);

        await ClickAsync(page, "1 Datei einsortieren");
        page.WaitForAssertion(() => Assert.DoesNotContain("Dark.S01E01.mkv", page.Markup), TimeSpan.FromSeconds(10));
        Assert.Single(_fixture.FilesIn("serien"));
        Assert.Equal(["Dune.mkv"], _fixture.FilesIn("eingang"));
    }

    [Fact]
    public async Task TheListSurvivesLeavingThePage()
    {
        _fixture.Add("Dark.S01E01.mkv");
        await _fixture.Session.ReadAsync(_fixture.Inbox);

        var page = await OpenAsync();

        page.WaitForAssertion(() => Assert.Contains("Dark.S01E01.mkv", page.Markup));
    }

    private LibraryCategory Category(string id, string name, bool isDefault, params string[] folders) => new()
    {
        Id = id, Name = name, Kind = MediaKind.Show, IsDefault = isDefault, Folders = folders.Select(f => new CategoryFolder { Path = _fixture.Temp.Combine(f) }).ToList()
    };

    /// <summary>Öffnet den Eingang mit „Serien“ und „Anime“ und wartet, bis die Dateien zu sehen sind.</summary>
    private async Task<(IRenderedComponent<Inbox> Page, IRenderedComponent<MudDialogProvider> Dialogs)> OpenWithAnimeAsync(params string[] animeFolders)
    {
        // Bei einem leeren Ordner fragte der Eingang zusätzlich nach dem Laufwerk
        foreach (var folder in animeFolders.Append("serien")) _fixture.Temp.CreateFile($"{folder}/Haus des Geldes (2017)/Season 01/S01E01.mkv", folder);
        await _fixture.ConfigureAsync(s =>
        {
            s.Inboxes.Add(_fixture.Inbox);
            s.Categories = [Category("serien", "Serien", true, "serien"), Category("anime", "Anime", false, animeFolders)];
        });
        await _fixture.Session.ReadAsync(_fixture.Inbox);
        Render<MudPopoverProvider>();
        var dialogs = Render<MudDialogProvider>();
        var page = Render<Inbox>();
        page.WaitForAssertion(() => Assert.Contains(".mkv", page.Markup));
        return (page, dialogs);
    }

    private static async Task<IRenderedComponent<AssignTitleDialog>> EditAsync(IRenderedComponent<Inbox> page, IRenderedComponent<MudDialogProvider> dialogs)
    {
        await page.InvokeAsync(() => { _ = page.Find("button[aria-label='Zuordnung ändern']").ClickAsync(new()); });
        dialogs.WaitForAssertion(() => Assert.False(IsApplyMissing(dialogs)), TimeSpan.FromSeconds(10));
        return dialogs.FindComponent<AssignTitleDialog>();
    }

    private static bool IsApplyMissing(IRenderedComponent<MudDialogProvider> dialogs) =>
        !dialogs.FindAll("button").Any(b => b.TextContent.Trim() == "Übernehmen") || dialogs.FindAll(".mud-progress-linear").Count > 0;

    private static MudSelect<string> Select(IRenderedComponent<AssignTitleDialog> dialog, string label) =>
        dialog.FindComponents<MudSelect<string>>().Single(s => s.Markup.Contains($">{label}<")).Instance;

    private static Task ApplyAsync(IRenderedComponent<MudDialogProvider> dialogs) =>
        dialogs.InvokeAsync(() => dialogs.FindAll("button").Single(b => b.TextContent.Trim() == "Übernehmen").Click());

    [Fact]
    public async Task Category_IsShownAndChangedForAllFilesOfTheTitle()
    {
        _fixture.Add("Dark.S01E01.mkv");
        _fixture.Add("Dark.S01E02.mkv");
        var (page, dialogs) = await OpenWithAnimeAsync("anime");
        Assert.Contains("Serien · ", page.Markup);
        Assert.Contains("Gehört der Titel zu „Serien“ oder „Anime“?", page.Markup);
        Assert.Contains("0 Dateien einsortieren", page.Markup);

        var dialog = await EditAsync(page, dialogs);
        await dialogs.InvokeAsync(() => Select(dialog, "Kategorie").ValueChanged.InvokeAsync("anime"));
        await ApplyAsync(dialogs);

        page.WaitForAssertion(() => Assert.Contains("2 Dateien einsortieren", page.Markup), TimeSpan.FromSeconds(10));
        Assert.Contains("Anime · ", page.Markup);
        Assert.DoesNotContain("Serien · ", page.Markup);
        Assert.All(_fixture.Session.Rows, r => Assert.Equal("anime", r.Plan.CategoryId));
    }

    /// <summary>Stimmt der Vorschlag, beantwortet „Übernehmen“ die Nachfrage für alle Folgen auf einmal.</summary>
    [Fact]
    public async Task ProposedCategory_CanBeConfirmed()
    {
        _fixture.Add("Dark.S01E01.mkv");
        _fixture.Add("Dark.S01E02.mkv");
        var (page, dialogs) = await OpenWithAnimeAsync("anime");

        await EditAsync(page, dialogs);
        await ApplyAsync(dialogs);

        page.WaitForAssertion(() => Assert.Contains("2 Dateien einsortieren", page.Markup), TimeSpan.FromSeconds(10));
        Assert.All(_fixture.Session.Rows, r => Assert.Equal("serien", r.Plan.CategoryId));
    }

    [Fact]
    public async Task CategoryWithSeveralFolders_LetsChooseOne_AndWarnsAboutASecondPlace()
    {
        _fixture.Temp.CreateFile("serien/Dark (2017)/Season 01/Dark S01E01.mkv", "alt");
        _fixture.Add("Dark.S01E02.mkv");
        var (page, dialogs) = await OpenWithAnimeAsync("anime", "anime2");

        var dialog = await EditAsync(page, dialogs);
        Assert.True(dialogs.FindAll("button").Single(b => b.TextContent.Trim() == "Übernehmen").HasAttribute("disabled")); // noch nichts geändert
        await dialogs.InvokeAsync(() => Select(dialog, "Kategorie").ValueChanged.InvokeAsync("anime"));
        Assert.Contains("liegt schon in „Serien“", dialogs.Markup);
        await dialogs.InvokeAsync(() => Select(dialog, "Zielordner für den neuen Titel").ValueChanged.InvokeAsync(_fixture.Temp.Combine("anime2")));
        await ApplyAsync(dialogs);

        page.WaitForAssertion(() => Assert.Contains("entsteht ein zweiter Ordner", page.Markup), TimeSpan.FromSeconds(10));
        Assert.StartsWith(_fixture.Temp.Combine("anime2"), Assert.Single(_fixture.Session.Rows).Plan.TargetPath);
    }

    [Fact]
    public async Task FixedCategory_IsShownWithItsReason()
    {
        _fixture.Add("Dark.S01E01.mkv");
        _fixture.Inbox.CategoryId = "anime";
        var (page, _) = await OpenWithAnimeAsync("anime");

        Assert.Equal("Feste Kategorie des Eingangs", page.Find(".category-reason").TextContent);
        Assert.Contains("1 Datei einsortieren", page.Markup);
    }

    [Fact]
    public async Task OneCategoryPerKind_NeedsNoChoice()
    {
        _fixture.Add("Dark.S01E01.mkv");
        var (page, dialogs) = await OpenWithAnimeAsync();
        Assert.Contains("1 Datei einsortieren", page.Markup);

        var dialog = await EditAsync(page, dialogs);

        Assert.Empty(page.FindAll(".placement-reason")); // ein Zielordner, nichts zu begründen
        Assert.DoesNotContain(">Kategorie<", dialog.Markup);
    }

    /// <summary>„Serien“ auf zwei Laufwerken, auf dem zweiten ist mehr frei.</summary>
    private async Task UseTwoDisksAsync(PlacementStrategy strategy)
    {
        const long gigabyte = 1024L * 1024 * 1024;
        _fixture.AddDisk("serien", 100 * gigabyte);
        _fixture.AddDisk("serien2", 900 * gigabyte);
        foreach (var folder in new[] { "serien", "serien2" }) _fixture.Temp.CreateFile($"{folder}/Haus des Geldes (2017)/Season 01/S01E01.mkv", folder);
        await _fixture.ConfigureAsync(s =>
        {
            s.Inboxes.Add(_fixture.Inbox);
            var shows = Category("serien", "Serien", true, "serien", "serien2");
            shows.Strategy = strategy;
            s.Categories = [shows];
        });
        await _fixture.Session.ReadAsync(_fixture.Inbox);
    }

    [Fact]
    public async Task NewShow_IsShownWithTheReasonForItsDisk()
    {
        _fixture.Add("Dark.S01E01.mkv");
        await UseTwoDisksAsync(PlacementStrategy.MostFreeSpace);
        Render<MudPopoverProvider>();

        var page = Render<Inbox>();

        page.WaitForAssertion(() => Assert.StartsWith($"Neu auf {_fixture.Temp.Combine("serien2")}, dort ist am meisten frei", page.Find(".placement-reason").TextContent));
        Assert.Contains("1 Datei einsortieren", page.Markup);
    }

    /// <summary>Die Rückfrage lässt sich im Dialog der Zuordnung beantworten.</summary>
    [Fact]
    public async Task AskedDisk_IsChosenInTheDialog()
    {
        _fixture.Add("Dark.S01E01.mkv");
        await UseTwoDisksAsync(PlacementStrategy.Ask);
        Render<MudPopoverProvider>();
        var dialogs = Render<MudDialogProvider>();
        var page = Render<Inbox>();
        page.WaitForAssertion(() => Assert.Contains("Wohin soll „Dark (2017)“?", page.Markup));

        await page.InvokeAsync(() => { _ = page.Find("button[aria-label='Zuordnung ändern']").ClickAsync(new()); });
        dialogs.WaitForAssertion(() => Assert.Contains("Zielordner für den neuen Titel", dialogs.Markup), TimeSpan.FromSeconds(10));
        var dialog = dialogs.FindComponent<AssignTitleDialog>();
        await dialogs.InvokeAsync(() => Select(dialog, "Zielordner für den neuen Titel").ValueChanged.InvokeAsync(_fixture.Temp.Combine("serien")));
        dialogs.WaitForAssertion(() => Assert.False(IsApplyMissing(dialogs)), TimeSpan.FromSeconds(10));
        await ApplyAsync(dialogs);

        page.WaitForAssertion(() => Assert.Equal("Von dir gewählt", page.Find(".placement-reason").TextContent), TimeSpan.FromSeconds(10));
        Assert.DoesNotContain("Wohin soll", page.Markup);
    }

    [Fact]
    public void NamingEditor_ShowsAnExampleAndProblems()
    {
        var naming = new LibraryNamingSettings();
        var editor = Render<LibraryNamingEditor>(p => p.Add(e => e.Naming, naming));
        Assert.Contains("Löwenzahn (1981) [tmdbid-12345]/Season 01/Löwenzahn S01E05 Titel der Folge.mkv", editor.Markup);

        editor.FindAll("input")[3].Input("{Serie} {Nummer}");
        Assert.Contains("Unbekannter Platzhalter {Nummer}", editor.Markup);
        Assert.DoesNotContain("Beispiel", editor.Markup);
    }
}
