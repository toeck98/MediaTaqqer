using MediaTaqqer.Library.Import;
using MediaTaqqer.Library.Settings;
using MediaTaqqer.Services.Jobs;

namespace MediaTaqqer.Services;

/// <summary>Sieht regelmäßig in den überwachten Eingangsordnern nach und stößt die Verarbeitung an.</summary>
public sealed class InboxWatchService(InboxWatcher watcher, InboxJobs inboxJobs, SettingsService settingsService) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(30);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            while (true)
            {
                await watcher.WaitAsync(Interval, stoppingToken);
                if (!inboxJobs.IsBusy) await CheckAsync(stoppingToken); // sonst beim nächsten Mal
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // App wird beendet
        }
    }

    private async Task CheckAsync(CancellationToken ct)
    {
        var settings = await settingsService.GetSettingsAsync();
        if (settings.GetCategories().GetFolders().Count == 0 || string.IsNullOrWhiteSpace(settings.TmdbApiKey)) return;

        foreach (var arrival in await watcher.CheckAsync(ct)) await inboxJobs.Process(arrival).Completion.WaitAsync(ct);
    }
}
