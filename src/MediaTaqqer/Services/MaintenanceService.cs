using MediaTaqqer.Core.FileSystem;
using MediaTaqqer.Library.Backup;
using MediaTaqqer.Library.Health;
using MediaTaqqer.Library.History;
using MediaTaqqer.Library.Settings;
using MediaTaqqer.Library.Updates;
using MediaTaqqer.Library.Webhooks;

namespace MediaTaqqer.Services;

/// <summary>Prüft das System, sichert die Daten, sieht nach neuen Versionen und räumt auf: beim Start und danach zweimal am Tag.</summary>
public sealed class MaintenanceService(
    SettingsService settingsService, RecycleBin recycleBin, OperationHistory history, SystemCheck systemCheck, BackupService backups, UpdateChecker updates, WebhookSender webhook,
    ILogger<MaintenanceService> logger) : BackgroundService
{
    private Version? _announced;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromHours(12));
        do
        {
            try
            {
                await CheckSystemAsync(stoppingToken);
                await CreateBackupAsync();
                await CheckForUpdatesAsync(stoppingToken);
                await RemovePartialCopiesAsync();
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

    private async Task CreateBackupAsync()
    {
        try
        {
            await Task.Run(backups.CreateDaily);
        }
        catch (BackupException ex)
        {
            logger.LogError(ex, "Die tägliche Sicherung ist gescheitert");
        }
    }

    private async Task CheckForUpdatesAsync(CancellationToken ct)
    {
        if (!(await settingsService.GetSettingsAsync()).ChecksForUpdates) return;

        await updates.CheckAsync(ct);
        if (updates.Error is { } error) logger.LogInformation("Suche nach neuen Versionen: {Message}", error);
        if (updates.Available is not { } release || release.Version == _announced) return;

        _announced = release.Version;
        logger.LogInformation("Version {Version} ist verfügbar", release.VersionText);
        webhook.Enqueue(new WebhookEvent("update_available", "success", "Neue Version", $"MediaTaqqer {release.VersionText} ist verfügbar."));
    }

    private async Task RemovePartialCopiesAsync()
    {
        var removed = await Task.Run(history.RemovePartialCopies);
        if (removed > 0) logger.LogInformation("{Count} halbe Kopien nach einem Absturz entfernt", removed);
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
