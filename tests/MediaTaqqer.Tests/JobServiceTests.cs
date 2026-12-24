using MediaTaqqer.Services.Jobs;
using Microsoft.Extensions.Logging.Abstractions;

namespace MediaTaqqer.Tests;

public sealed class JobServiceTests : IAsyncLifetime
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);
    private readonly JobService _service = new(NullLogger<JobService>.Instance);

    public Task InitializeAsync() => _service.StartAsync(CancellationToken.None);
    public Task DisposeAsync() => _service.StopAsync(CancellationToken.None);

    private Job Enqueue(Func<IProgress<int>, CancellationToken, Task<JobOutcome>> run, JobLane lane = JobLane.Foreground, string key = "test") =>
        _service.Enqueue(new JobRequest(key, "Test", lane, run));

    private static async Task<JobOutcome> WaitForCancelAsync(CancellationToken ct)
    {
        await Task.Delay(Timeout, ct);
        return new JobOutcome("nie");
    }

    [Fact]
    public async Task Outcome_DeterminesTheState()
    {
        var ok = Enqueue((_, _) => Task.FromResult(new JobOutcome("gut")));
        var errors = Enqueue((_, _) => Task.FromResult(new JobOutcome("teils", [("a.mkv", "kaputt")])));
        var failed = Enqueue((_, _) => throw new InvalidOperationException("Datenträger voll"));
        await Task.WhenAll(ok.Completion, errors.Completion, failed.Completion).WaitAsync(Timeout);

        Assert.Equal(JobState.Succeeded, ok.State);
        Assert.Equal(JobState.CompletedWithErrors, errors.State);
        Assert.Equal((JobState.Failed, "Datenträger voll"), (failed.State, failed.Outcome!.Message));
        Assert.Null(_service.FindActive("test"));
    }

    [Fact]
    public async Task SameLane_RunsInOrder_OtherLaneRunsInParallel()
    {
        var release = new TaskCompletionSource();
        var first = Enqueue(async (_, _) => { await release.Task; return new JobOutcome("1"); });
        var second = Enqueue((_, _) => Task.FromResult(new JobOutcome("2")));
        var other = Enqueue((_, _) => Task.FromResult(new JobOutcome("3")), JobLane.Background);

        await other.Completion.WaitAsync(Timeout);
        Assert.Equal(JobState.Queued, second.State);
        Assert.Same(first, _service.FindActive("test"));

        release.SetResult();
        await second.Completion.WaitAsync(Timeout);
        Assert.True(first.IsFinished);
    }

    [Fact]
    public async Task Cancel_StopsRunningAndSkipsQueuedJobs()
    {
        var started = new TaskCompletionSource();
        var hasRun = false;
        var running = Enqueue((_, ct) => { started.SetResult(); return WaitForCancelAsync(ct); });
        var queued = Enqueue((_, _) => { hasRun = true; return Task.FromResult(new JobOutcome("x")); });
        await started.Task.WaitAsync(Timeout);

        _service.Cancel(queued);
        Assert.Equal(JobState.Cancelled, queued.State);
        _service.Cancel(running);
        await running.Completion.WaitAsync(Timeout);
        await Enqueue((_, _) => Task.FromResult(new JobOutcome("danach"))).Completion.WaitAsync(Timeout);

        Assert.Equal(JobState.Cancelled, running.State);
        Assert.False(hasRun);
    }

    [Fact]
    public async Task Finished_IsReportedExactlyOncePerJob()
    {
        var finished = new List<Job>();
        _service.OnFinished += job => { lock (finished) finished.Add(job); };

        var job = Enqueue((progress, _) =>
        {
            progress.Report(50);
            progress.Report(100);
            return Task.FromResult(new JobOutcome("fertig"));
        });
        await job.Completion.WaitAsync(Timeout);
        _service.Cancel(job);

        Assert.Same(job, Assert.Single(finished));
        Assert.Equal((100, JobState.Succeeded), (job.Progress, job.State));
    }

    [Fact]
    public async Task Shutdown_CancelsTheRunningJobAndWaitsForIt()
    {
        var service = new JobService(NullLogger<JobService>.Instance);
        await service.StartAsync(CancellationToken.None);
        var started = new TaskCompletionSource();
        var job = service.Enqueue(new JobRequest("test", "Test", JobLane.Background, async (_, ct) =>
        {
            started.SetResult();
            try
            {
                await Task.Delay(Timeout, ct);
            }
            catch (OperationCanceledException)
            {
                // die laufende Datei wird noch fertig
            }

            return new JobOutcome("sauber beendet", WasCancelled: true);
        }));
        await started.Task.WaitAsync(Timeout);

        await service.StopAsync(CancellationToken.None).WaitAsync(Timeout);

        Assert.Equal((JobState.Cancelled, "sauber beendet"), (job.State, job.Outcome!.Message));
    }
}
