using Bunit;
using MediaTaqqer.Components.Pages;
using MediaTaqqer.Components.Shared;
using MediaTaqqer.Core.FileSystem;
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
