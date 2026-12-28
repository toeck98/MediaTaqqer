using Bunit;
using MediaTaqqer.Components.Layout;
using MediaTaqqer.Components.Pages;
using MediaTaqqer.Components.Shared;
using MediaTaqqer.Core.FileSystem;
using MediaTaqqer.Core.Import;
using MediaTaqqer.Library.Compliance;
using MediaTaqqer.Library.Settings;
using MediaTaqqer.Library.Tests;
using MediaTaqqer.Library.Updates;
using MediaTaqqer.Services.Jobs;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using MudBlazor;
using MudBlazor.Services;

namespace MediaTaqqer.Tests;

public sealed class LibraryPageTests : BunitContext, IAsyncLifetime
{
    private readonly ImportFixture _fixture = new();
    private readonly JobService _jobs = new(NullLogger<JobService>.Instance);

    public LibraryPageTests()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        Services.AddMudServices();
        Services.AddSingleton(_jobs);
        Services.AddSingleton<IFileAccessPolicy>(TestAccess.Everything);
        Services.AddSingleton(_fixture.Settings);
        Services.AddSingleton(_fixture.Tmdb);
        Services.AddSingleton(_fixture.Catalog);
        Services.AddSingleton(_fixture.Scanner);
        Services.AddSingleton(_fixture.Renamer);
        Services.AddSingleton(_fixture.Tracks);
        Services.AddSingleton(_fixture.Duplicates);
        Services.AddSingleton(_fixture.Remuxer);
        Services.AddSingleton<LibraryJobs>();
        Services.AddSingleton(_fixture.Sessions);
        Services.AddSingleton(new UpdateChecker(new ReleaseFeed(new StubHttpClientFactory()), new AppInfo(new Version(2, 5, 0), string.Empty, true)));
    }

    public Task InitializeAsync() => _jobs.StartAsync(CancellationToken.None);

    async Task IAsyncLifetime.DisposeAsync()
    {
        await _jobs.StopAsync(CancellationToken.None);
        await DisposeAsync();
        _fixture.Dispose();
    }

    private static Task ClickAsync<T>(IRenderedComponent<T> page, string selector, string text) where T : IComponent =>
        page.InvokeAsync(() => page.FindAll(selector).First(b => b.TextContent.Contains(text)).Click());

    private void AddFiles()
    {
        _fixture.Temp.CreateFile("serien/dark.2017/Staffel 1/S01E01.mkv", "1");
        _fixture.Temp.CreateFile("serien/dark.2017/Staffel 1/S01E03.mkv", "3");
        _fixture.Temp.CreateFile("filme/Inception (2010) [tmdbid-10]/Inception (2010) [tmdbid-10].mkv", "i");
    }

    [Fact]
    public async Task Scan_ShowsTitlesAndFiltersMissingEpisodes()
    {
        AddFiles();
        var page = Render<LibraryPage>();
        page.WaitForAssertion(() => Assert.Contains("Beim ersten Mal", page.Markup));

        await ClickAsync(page, "button", "Einlesen");
        page.WaitForAssertion(() => Assert.Equal(2, page.FindAll(".poster").Count), TimeSpan.FromSeconds(10));
        Assert.Contains("fehlen", page.Markup);

        await ClickAsync(page, ".mud-chip", "Fehlende Folgen");
        page.WaitForAssertion(() => Assert.Contains("Dark (2017)", Assert.Single(page.FindAll(".poster")).TextContent));
    }

    [Fact]
    public async Task Overview_ShowsWhatIsOpenAndLeadsThere()
    {
        await _fixture.ConfigureAsync(s => s.Inboxes.Add(_fixture.Inbox));
        var overview = Render<OverviewPanel>();
        Assert.DoesNotContain("Zu tun", overview.Markup);

        AddFiles();
        await _fixture.Scanner.ScanAsync();
        _fixture.Add("Dark.S01E02.mkv");
        await _fixture.Session.ReadAsync(_fixture.Inbox);
        overview.WaitForAssertion(() => Assert.Contains("Im Eingang (1)", overview.Markup));
        overview.WaitForAssertion(() => Assert.Contains("Fehlende Folgen (1)", string.Join(' ', overview.FindAll("a").Select(a => a.TextContent.Trim()))));

        var link = overview.FindAll("a").Single(a => a.TextContent.Contains("Fehlende Folgen")).GetAttribute("href")!;
        Services.GetRequiredService<NavigationManager>().NavigateTo(link);
        var page = Render<LibraryPage>();
        page.WaitForAssertion(() => Assert.Contains("Dark (2017)", Assert.Single(page.FindAll(".poster")).TextContent));
    }

    [Fact]
    public async Task TitlePage_ShowsExactlyTheMissingEpisodes()
    {
        AddFiles();
        await _fixture.Scanner.ScanAsync();
        var id = _fixture.Catalog.GetTitles().Single(t => t.Title == "Dark").Id;

        var page = Render<LibraryTitle>(p => p.Add(x => x.Id, id));

        page.WaitForAssertion(() => Assert.Contains("Staffel 1", page.Markup));
        Assert.Contains("2 von 10", page.Markup);
        Assert.Contains("8 fehlen", page.Markup);
    }

    private Task AddAnimeAsync(string profile = CompliancePreset.German) => _fixture.ConfigureAsync(s => s.Categories =
    [
        new LibraryCategory { Id = "serien", Name = "Serien", Kind = MediaKind.Show, IsDefault = true, Folders = [new CategoryFolder { Path = _fixture.Temp.Combine("serien") }] },
        new LibraryCategory { Id = "anime", Name = "Anime", Kind = MediaKind.Show, Icon = "anime", Profile = profile, Folders = [new CategoryFolder { Path = _fixture.Temp.Combine("anime") }] },
        new LibraryCategory { Id = "filme", Name = "Filme", Kind = MediaKind.Movie, IsDefault = true, Folders = [new CategoryFolder { Path = _fixture.Temp.Combine("filme") }] },
        new LibraryCategory { Id = "dokus", Name = "Dokus", Kind = MediaKind.Show }
    ]);

    private NavigationManager Navigation => Services.GetRequiredService<NavigationManager>();

    private static string Chips<T>(IRenderedComponent<T> page) where T : IComponent =>
        string.Join(", ", page.FindAll("[aria-label='Kategorie'] .mud-chip").Select(c => c.TextContent.Trim() + (c.ClassList.Contains("mud-chip-filled") ? "*" : "")));

    private static string Posters<T>(IRenderedComponent<T> page) where T : IComponent =>
        string.Join(", ", page.FindAll(".poster a").Select(p => p.QuerySelector(".font-weight-bold")!.TextContent).Order(StringComparer.Ordinal));

    [Fact]
    public async Task Categories_FilterTheLibrary_AndGoWithTheOtherFilter()
    {
        await AddAnimeAsync();
        AddFiles();
        _fixture.Temp.CreateFile("anime/Haus des Geldes (2017)/Season 01/S01E01.mkv", "h");
        await _fixture.Scanner.ScanAsync();
        var page = Render<LibraryPage>();
        page.WaitForAssertion(() => Assert.Equal("Dark (2017), Haus des Geldes (2017), Inception (2010)", Posters(page)));
        Assert.Equal("Alle Kategorien*, Serien, Anime, Filme", Chips(page)); // „Dokus“ hat keinen Ordner

        await ClickAsync(page, ".mud-chip", "Anime");
        page.WaitForAssertion(() => Assert.Equal("Haus des Geldes (2017)", Posters(page)));
        Assert.EndsWith("/library?category=anime", Navigation.Uri);
        Assert.Equal("Alle Kategorien, Serien, Anime*, Filme", Chips(page));

        await ClickAsync(page, ".mud-chip", "Fehlende Folgen");
        page.WaitForAssertion(() => Assert.EndsWith("/library?category=anime&filter=Missing", Navigation.Uri));
        Assert.Contains("Fehlende Folgen (1)", page.Markup);

        // Ein Eintrag der Navigation führt auf dieselbe Seite, sie muss trotzdem folgen
        await page.InvokeAsync(() => Navigation.NavigateTo("/library?category=filme"));
        page.WaitForAssertion(() => Assert.Equal("Inception (2010)", Posters(page)));

        await ClickAsync(page, ".mud-chip", "Alle Kategorien");
        page.WaitForAssertion(() => Assert.Equal(3, page.FindAll(".poster").Count));
        Assert.EndsWith("/library", Navigation.Uri);
    }

    [Theory]
    [InlineData("?category=gibt-es-nicht", 2)]
    [InlineData("?category=dokus", 2)] // ohne Ordner
    [InlineData("?category=serien&filter=unsinn", 1)]
    [InlineData("?filter=missing&category=filme", 0)]
    public async Task Address_ChoosesTheCategory_UnknownOnesShowAll(string query, int expected)
    {
        await AddAnimeAsync();
        AddFiles();
        await _fixture.Scanner.ScanAsync();
        Navigation.NavigateTo($"/library{query}");

        var page = Render<LibraryPage>();

        page.WaitForAssertion(() => Assert.Contains("Alle Kategorien", page.Markup));
        Assert.Equal(expected, page.FindAll(".poster").Count);
    }

    /// <summary>Bis zum nächsten Einlesen stehen Titel gelöschter Kategorien noch in der Bibliothek.</summary>
    [Fact]
    public async Task TitlesWithoutCategory_CanBeFound()
    {
        AddFiles();
        await _fixture.Scanner.ScanAsync();
        var id = _fixture.Catalog.GetTitles().Single(t => t.Title == "Dark").Id;
        var page = Render<LibraryPage>();
        page.WaitForAssertion(() => Assert.Equal("Alle Kategorien*, Serien, Filme", Chips(page)));

        await _fixture.ConfigureAsync(s => s.Libraries.RemoveAt(1));
        page.WaitForAssertion(() => Assert.Contains("Ohne Kategorie", Chips(page)));
        await ClickAsync(page, ".mud-chip", "Ohne Kategorie");

        page.WaitForAssertion(() => Assert.Equal("Dark (2017)", Posters(page)));
        Assert.Contains("die Dateien bleiben", page.Markup);
        var title = Render<LibraryTitle>(p => p.Add(x => x.Id, id));
        title.WaitForAssertion(() => Assert.Contains("Ohne Kategorie", title.Markup));
    }

    [Fact]
    public async Task OneCategory_NeedsNoChoice()
    {
        await _fixture.ConfigureAsync(s => s.Libraries.RemoveAt(0));
        AddFiles();
        await _fixture.Scanner.ScanAsync();

        var page = Render<LibraryPage>();

        page.WaitForAssertion(() => Assert.Equal("Dark (2017)", Posters(page)));
        Assert.Equal(string.Empty, Chips(page));
    }

    [Fact]
    public async Task TitlePage_NamesTheCategoryItsProfileAndTheOtherPlace()
    {
        await AddAnimeAsync(CompliancePreset.Anime);
        AddFiles();
        _fixture.Temp.CreateFile("anime/Dark (2017)/Season 01/S01E01.mkv", "a");
        await _fixture.Scanner.ScanAsync();
        Render<MudPopoverProvider>();
        var id = _fixture.Catalog.GetTitles().Single(t => t.Path.StartsWith(_fixture.Temp.Combine("anime"), StringComparison.Ordinal)).Id;

        var page = Render<LibraryTitle>(p => p.Add(x => x.Id, id));

        page.WaitForAssertion(() => Assert.Contains("Staffel 1", page.Markup));
        Assert.Equal("Anime", page.Find("a[href='/library?category=anime']").TextContent);
        Assert.Contains("Liegt auch in „Serien“ als", string.Join(' ', page.FindAll(".mud-alert").Select(a => a.TextContent.Trim())));
        Assert.Contains($"Vorgabe laut „Anime“: {CompliancePreset.Anime}", page.Markup);
    }

    [Fact]
    public async Task Navigation_ListsCategoriesFromTwoOn_AndFollowsSavedChanges()
    {
        await _fixture.ConfigureAsync(s => s.Libraries.RemoveAt(0));
        var menu = Render<NavMenu>();
        List<string> Links() => menu.FindAll("a[href^='/library?']").Select(a => $"{a.TextContent.Trim()} {a.GetAttribute("href")}").ToList();
        Assert.Empty(Links());

        await AddAnimeAsync();

        menu.WaitForAssertion(() => Assert.Equal(["Serien /library?category=serien", "Anime /library?category=anime", "Filme /library?category=filme"], Links()));
    }

    [Fact]
    public async Task Rename_RunsAsAJobAfterThePreview()
    {
        AddFiles();
        await _fixture.Scanner.ScanAsync();
        Render<MudPopoverProvider>();
        var dialogs = Render<MudDialogProvider>();
        var id = _fixture.Catalog.GetTitles().Single(t => t.Title == "Dark").Id;
        var page = Render<LibraryTitle>(p => p.Add(x => x.Id, id));
        page.WaitForAssertion(() => Assert.Contains("Umbenennen", page.Markup));

        _ = ClickAsync(page, "button", "Umbenennen");
        dialogs.WaitForAssertion(() => Assert.Contains("Dark S01E01 Titel 1.mkv", dialogs.Markup), TimeSpan.FromSeconds(10));
        await ClickAsync(dialogs, "button", "1 Titel umbenennen");

        page.WaitForAssertion(() => Assert.Contains("[tmdbid-1]", page.Markup), TimeSpan.FromSeconds(10));
        Assert.Contains("serien/Dark (2017) [tmdbid-1]/Season 01/Dark S01E03 Titel 3.mkv", _fixture.FilesIn(".").Select(f => f.TrimStart('.', '/')));
    }
}
