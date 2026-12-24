using System.Net;
using System.Text;
using Bunit;
using MediaTaqqer.Components.Pages;
using MediaTaqqer.Core.FileSystem;
using MediaTaqqer.Library.Jellyfin;
using MediaTaqqer.Library.Tests;
using MediaTaqqer.Services;
using MediaTaqqer.Services.Jobs;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using MudBlazor.Services;

namespace MediaTaqqer.Tests;

public sealed class JellyfinPageTests : BunitContext, IAsyncLifetime
{
    private readonly ImportFixture _fixture = new();
    private readonly JobService _jobs = new(NullLogger<JobService>.Instance);
    private readonly JellyfinUpdater _updater;
    private readonly List<string> _reports = [];

    public JellyfinPageTests()
    {
        var client = new JellyfinClient(new StubHttpClientFactory { Responder = Answer });
        _updater = new JellyfinUpdater(_fixture.History, _fixture.Settings, client);
        JSInterop.Mode = JSRuntimeMode.Loose;
        Services.AddMudServices();
        Services.AddSingleton(_jobs);
        Services.AddSingleton<IFileAccessPolicy>(TestAccess.Everything);
        Services.AddSingleton(_fixture.Settings);
        Services.AddSingleton(_fixture.Catalog);
        Services.AddSingleton(new JellyfinCheck(_fixture.Settings, client, _fixture.Catalog));
        Services.AddSingleton(_updater);
    }

    private HttpResponseMessage Answer(HttpRequestMessage request)
    {
        if (request.Method == HttpMethod.Post) _reports.Add(request.Content!.ReadAsStringAsync().Result);
        var body = request.RequestUri!.AbsolutePath.EndsWith("VirtualFolders") ? """[{"Name":"Serien","CollectionType":"tvshows","Locations":["/data/serien"]}]""" : """{"Items":[]}""";
        return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
    }

    public Task InitializeAsync() => _jobs.StartAsync(CancellationToken.None);

    async Task IAsyncLifetime.DisposeAsync()
    {
        await _jobs.StopAsync(CancellationToken.None);
        await DisposeAsync();
        _updater.Dispose();
        _fixture.Dispose();
    }

    [Fact]
    public void WithoutConnection_PointsToTheSettings()
    {
        var page = Render<JellyfinPage>();

        page.WaitForAssertion(() => Assert.Contains("Einstellungen", page.Markup));
        Assert.Empty(page.FindAll("button"));
    }

    [Fact]
    public async Task Compare_ShowsWhatIsMissing_AndReportsIt()
    {
        var file = _fixture.Temp.CreateFile("serien/Dark (2017) [tmdbid-1]/Season 01/Dark S01E01.mkv", "1");
        var settings = await _fixture.Settings.GetSettingsAsync();
        var library = settings.Libraries.First(l => file.StartsWith(l.Path)).Path;
        settings.Jellyfin = new JellyfinSettings { Url = "http://jellyfin:8096", ApiKey = "x", Paths = [new JellyfinPath { Local = library, Remote = "/data/serien" }] };
        await _fixture.Settings.SaveSettingsAsync(settings);
        await _fixture.Scanner.ScanAsync();

        var page = Render<JellyfinPage>();
        page.WaitForAssertion(() => Assert.NotEmpty(page.FindAll("button")));
        await page.InvokeAsync(() => page.FindAll("button").First(b => b.TextContent.Contains("Abgleichen")).Click());
        page.WaitForAssertion(() => Assert.Contains("Jellyfin kennt den Titel noch nicht", page.Markup), TimeSpan.FromSeconds(10));

        // Solange der Auftrag noch läuft, ist der Knopf gesperrt
        page.WaitForAssertion(() => Assert.False(page.FindAll("button").First(b => b.TextContent.Contains("neu einlesen lassen")).HasAttribute("disabled")));
        await page.InvokeAsync(() => page.FindAll("button").First(b => b.TextContent.Contains("neu einlesen lassen")).Click());
        page.WaitForAssertion(() => Assert.Contains("/data/serien/Dark (2017) [tmdbid-1]/Season 01/Dark S01E01.mkv", Assert.Single(_reports)));
    }

    [Fact]
    public async Task FinishedJobs_BecomeEvents()
    {
        var job = _jobs.Enqueue(new JobRequest("x", "Einsortieren", JobLane.Foreground, (_, _) => Task.FromResult(new JobOutcome("1 Datei einsortiert.", [("a.mkv", "gesperrt")]))));
        await job.Completion.WaitAsync(TimeSpan.FromSeconds(10));

        var item = NotificationService.CreateEvent(job);

        Assert.Equal(("job_finished", "warning", "Einsortieren", "1 Datei einsortiert."), (item.Event, item.State, item.Title, item.Message));
        Assert.Equal(["a.mkv: gesperrt"], item.Errors);
    }
}
