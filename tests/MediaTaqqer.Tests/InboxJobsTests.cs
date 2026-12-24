using System.Net;
using System.Text.Json;
using MediaTaqqer.Library.Import;
using MediaTaqqer.Library.Tests;
using MediaTaqqer.Library.Webhooks;
using MediaTaqqer.Services.Jobs;
using Microsoft.Extensions.Logging.Abstractions;

namespace MediaTaqqer.Tests;

public sealed class InboxJobsTests : IAsyncLifetime
{
    private readonly ImportFixture _fixture = new();
    private readonly JobService _jobs = new(NullLogger<JobService>.Instance);

    public Task InitializeAsync() => _jobs.StartAsync(CancellationToken.None);

    public async Task DisposeAsync()
    {
        await _jobs.StopAsync(CancellationToken.None);
        _fixture.Dispose();
    }

    private async Task<Job> ProcessAsync()
    {
        await _fixture.ConfigureAsync(s => s.Inboxes.Add(_fixture.Inbox));
        await _fixture.Watcher.AnnounceAsync(null);
        var jobs = new InboxJobs(_jobs, _fixture.Sessions, _fixture.Watcher, new WebhookSender(new StubHttpClientFactory(), _fixture.Settings));
        var job = jobs.Process((await _fixture.Watcher.CheckAsync()).Single());
        await job.Completion;
        return job;
    }

    [Fact]
    public async Task WithoutAutomaticImport_EverythingWaits()
    {
        _fixture.Add("Dark.S01E01.mkv");
        _fixture.Add("Dune.mkv", 155);

        var job = await ProcessAsync();

        Assert.Equal(JobState.Succeeded, job.State);
        Assert.Equal("2 Dateien im Eingang zu bestätigen.", job.Outcome!.Message);
        Assert.Equal(["Dark.S01E01.mkv", "Dune.mkv"], _fixture.FilesIn("eingang"));
        Assert.Empty(await _fixture.Watcher.CheckAsync());

        var message = InboxJobs.CreateEvent(_fixture.Session.Rows.ToList());
        Assert.Equal(("inbox_ready", "warning", "1 Datei bereit zum Einsortieren, 1 zu prüfen."), (message.Event, message.State, message.Message));
    }

    [Fact]
    public async Task AutomaticImport_TakesOnlyWhatIsBeyondDoubt()
    {
        _fixture.Inbox.ImportsAutomatically = true;
        File.SetLastWriteTimeUtc(_fixture.Add("Dark.S01E01.mkv"), DateTime.UtcNow); // angemeldet, also trotzdem fertig
        _fixture.Add("Dune.mkv", 155);

        var job = await ProcessAsync();

        Assert.Equal("1 Datei einsortiert, 1 Datei im Eingang zu bestätigen.", job.Outcome!.Message);
        Assert.Equal(["Dune.mkv"], _fixture.FilesIn("eingang"));
        Assert.Single(_fixture.FilesIn("serien"));
    }

    [Fact]
    public async Task WhenTmdbFails_TheArrivalComesBackLater()
    {
        _fixture.Add("Dark.S01E01.mkv");
        _fixture.Server.Status = HttpStatusCode.Unauthorized;

        var job = await ProcessAsync();

        Assert.Equal(JobState.Failed, job.State);
        Assert.Empty(await _fixture.Watcher.CheckAsync());
        _fixture.Clock.Now += TimeSpan.FromMinutes(15);
        Assert.Single(await _fixture.Watcher.CheckAsync());
    }
}
