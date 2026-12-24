using MediaTaqqer.Library.Jellyfin;
using MediaTaqqer.Library.Webhooks;
using MediaTaqqer.Services.Jobs;

namespace MediaTaqqer.Services;

/// <summary>Meldet nach außen, was geschehen ist: geänderte Dateien an Jellyfin, beendete Aufträge an den Webhook.</summary>
public sealed class NotificationService(JellyfinUpdater jellyfin, WebhookSender webhook, JobService jobs) : BackgroundService
{
    private const int MaxErrors = 20;

    public override Task StartAsync(CancellationToken cancellationToken)
    {
        jobs.OnFinished += Report;
        return base.StartAsync(cancellationToken);
    }

    public override Task StopAsync(CancellationToken cancellationToken)
    {
        jobs.OnFinished -= Report;
        return base.StopAsync(cancellationToken);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await Task.WhenAll(jellyfin.RunAsync(stoppingToken), webhook.RunAsync(stoppingToken));
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // App wird beendet
        }
    }

    private void Report(Job job) => webhook.Enqueue(CreateEvent(job));

    internal static WebhookEvent CreateEvent(Job job) => new(
        "job_finished",
        job.State switch
        {
            JobState.Succeeded => "success",
            JobState.CompletedWithErrors => "warning",
            JobState.Cancelled => "cancelled",
            _ => "error"
        },
        job.Title,
        job.Outcome?.Message ?? string.Empty,
        job.Outcome?.Errors?.Take(MaxErrors).Select(e => $"{e.File}: {e.Error}").ToList());
}
