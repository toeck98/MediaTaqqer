using MediaTaqqer.Core.FileSystem;
using MediaTaqqer.Library.Settings;

namespace MediaTaqqer.Services;

/// <summary>Räumt regelmäßig auf: beim Start und danach zweimal am Tag.</summary>
public sealed class MaintenanceService(SettingsService settingsService, RecycleBin recycleBin, ILogger<MaintenanceService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromHours(12));
        do
        {
            try
            {
                await PurgeRecycleBinAsync();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                logger.LogWarning(ex, "Der Papierkorb konnte nicht vollständig aufgeräumt werden");
            }
        }
        while (await WaitAsync(timer, stoppingToken));
    }

    private async Task PurgeRecycleBinAsync()
    {
        var settings = await settingsService.GetSettingsAsync();
        if (settings.RecycleBinRetentionDays <= 0) return;

        var deleted = await Task.Run(() => recycleBin.Purge(settings.RecycleBinRetentionDays));
        if (deleted > 0) logger.LogInformation("{Count} abgelaufene Dateien aus dem Papierkorb gelöscht", deleted);
    }

    private static async Task<bool> WaitAsync(PeriodicTimer timer, CancellationToken ct)
    {
        try
        {
            return await timer.WaitForNextTickAsync(ct);
        }
        catch (OperationCanceledException)
        {
            return false;
        }
    }
}
