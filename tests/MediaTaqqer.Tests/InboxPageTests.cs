using Bunit;
using MediaTaqqer.Components.Pages;
using MediaTaqqer.Components.Settings;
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
