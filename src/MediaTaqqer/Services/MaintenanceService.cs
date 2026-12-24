using MediaTaqqer.Core.FileSystem;
using MediaTaqqer.Library.Health;
using MediaTaqqer.Library.Settings;

namespace MediaTaqqer.Services;

/// <summary>Prüft das System und räumt auf: beim Start und danach zweimal am Tag.</summary>
public sealed class MaintenanceService(SettingsService settingsService, RecycleBin recycleBin, SystemCheck systemCheck, ILogger<MaintenanceService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromHours(12));
        do
        {
            try
            {
                await CheckSystemAsync(stoppingToken);
                await PurgeRecycleBinAsync();
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                logger.LogWarning(ex, "Der Papierkorb konnte nicht vollständig aufgeräumt werden");
            }
        }
        while (await WaitAsync(timer, stoppingToken));
    }

    private async Task CheckSystemAsync(CancellationToken ct)
    {
        foreach (var item in (await systemCheck.RunAsync(ct)).Where(i => i.State >= CheckState.Warning))
        {
            logger.LogWarning("Systemprüfung, {Name}: {Message}", item.Name, item.Message);
        }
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
