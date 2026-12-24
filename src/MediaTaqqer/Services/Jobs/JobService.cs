using System.Threading.Channels;

namespace MediaTaqqer.Services.Jobs;

/// <summary>
/// Führt Aufträge im Hintergrund aus, unabhängig von geöffneten Browserfenstern. Beim Beenden der App werden laufende
/// Aufträge abgebrochen und dürfen ihre aktuelle Datei noch fertigstellen. Aufbau mit zwei Spuren nach dem Vorbild von
/// ComicBäqqer (JobService).
/// </summary>
public sealed class JobService(ILogger<JobService> logger) : BackgroundService
{
    /// <summary>So viele beendete Aufträge bleiben für die Anzeige im Speicher.</summary>
    private const int MaxFinishedJobs = 50;

    private readonly Dictionary<JobLane, Channel<Job>> _lanes =
        Enum.GetValues<JobLane>().ToDictionary(lane => lane, _ => Channel.CreateUnbounded<Job>());
    private readonly Lock _lock = new();
    private readonly List<Job> _jobs = [];

    /// <summary>Zustand oder Fortschritt eines Auftrags hat sich geändert. Kommt aus einem Hintergrund-Thread.</summary>
    public event Action<Job>? OnChanged;

    /// <summary>Genau einmal je Auftrag, nach dem letzten <see cref="OnChanged"/>.</summary>
    public event Action<Job>? OnFinished;

    /// <summary>Alle bekannten Aufträge, neueste zuerst.</summary>
    public IReadOnlyList<Job> Jobs
    {
        get
        {
            lock (_lock) return [.. _jobs.AsEnumerable().Reverse()];
        }
    }

    public Job? FindActive(string key) => Jobs.LastOrDefault(j => j.Key == key && !j.IsFinished);

    public Job Enqueue(JobRequest request)
    {
        var job = new Job(request);
        lock (_lock)
        {
            _jobs.Add(job);
            foreach (var old in _jobs.Where(j => j.IsFinished).SkipLast(MaxFinishedJobs).ToList()) _jobs.Remove(old);
        }

        OnChanged?.Invoke(job);
        _lanes[request.Lane].Writer.TryWrite(job);
        return job;
    }

    public void Cancel(Job job)
    {
        bool wasQueued;
        lock (_lock)
        {
            if (job.IsFinished || job.State == JobState.Cancelling) return;
            wasQueued = job.State == JobState.Queued;
            job.State = wasQueued ? JobState.Cancelled : JobState.Cancelling;
            if (wasQueued) job.Outcome = new JobOutcome("Abgebrochen, bevor es losging.", WasCancelled: true);
        }

        job.Cancellation.Cancel();
        if (wasQueued) Finish(job);
        else OnChanged?.Invoke(job);
    }

    protected override Task ExecuteAsync(CancellationToken stoppingToken) =>
        Task.WhenAll(_lanes.Values.Select(lane => Task.Run(() => RunLaneAsync(lane.Reader, stoppingToken), CancellationToken.None)));

    private async Task RunLaneAsync(ChannelReader<Job> reader, CancellationToken stoppingToken)
    {
        try
        {
            await foreach (var job in reader.ReadAllAsync(stoppingToken))
            {
                await RunAsync(job, stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // App wird beendet
        }
    }

    private async Task RunAsync(Job job, CancellationToken stoppingToken)
    {
        lock (_lock)
        {
            if (job.State != JobState.Queued) return; // in der Warteschlange abgebrochen
            job.State = JobState.Running;
        }

        OnChanged?.Invoke(job);
        using var stopRegistration = stoppingToken.Register(() => Cancel(job));

        JobOutcome outcome;
        JobState state;
        try
        {
            outcome = await job.Request.Run(new JobProgress(this, job), job.Cancellation.Token);
            state = outcome.WasCancelled ? JobState.Cancelled
                : outcome.Errors is { Count: > 0 } ? JobState.CompletedWithErrors
                : JobState.Succeeded;
        }
        catch (OperationCanceledException) when (job.Cancellation.IsCancellationRequested)
        {
            outcome = new JobOutcome("Abgebrochen.", WasCancelled: true);
            state = JobState.Cancelled;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Auftrag {Title} ist gescheitert", job.Title);
            outcome = new JobOutcome(ex.Message);
            state = JobState.Failed;
        }

        lock (_lock)
        {
            job.Outcome = outcome;
            job.State = state;
        }

        Finish(job);
    }

    private void Finish(Job job)
    {
        OnChanged?.Invoke(job);
        OnFinished?.Invoke(job);
        job.SignalCompletion();
    }

    private sealed class JobProgress(JobService service, Job job) : IProgress<int>
    {
        public void Report(int value)
        {
            if (value == job.Progress) return;
            job.Progress = value;
            service.OnChanged?.Invoke(job);
        }
    }
}
