using MediaTaqqer.Core.FileSystem;
using MediaTaqqer.Library.History;
using MediaTaqqer.Library.Settings;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace MediaTaqqer.Library.Jellyfin;

/// <summary>
/// Meldet Jellyfin, welche Dateien der Bibliothek sich geändert haben. Der Verlauf kennt jede Änderung, deshalb gilt das für
/// Einsortieren, Umbenennen, Spuren und Zurücknehmen gleichermaßen.
/// </summary>
public sealed class JellyfinUpdater : IDisposable
{
    private static readonly TimeSpan[] RetryDelays = [TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(15), TimeSpan.FromHours(1)];

    private readonly OperationHistory _history;
    private readonly SettingsService _settings;
    private readonly JellyfinClient _client;
    private readonly TimeProvider _clock;
    private readonly ILogger _logger;
    private readonly Lock _lock = new();
    private readonly HashSet<string> _pending = [];
    private readonly SemaphoreSlim _signal = new(0, 1);

    public JellyfinUpdater(OperationHistory history, SettingsService settings, JellyfinClient client, TimeProvider? clock = null, ILogger<JellyfinUpdater>? logger = null)
    {
        (_history, _settings, _client) = (history, settings, client);
        _clock = clock ?? TimeProvider.System;
        _logger = logger ?? NullLogger<JellyfinUpdater>.Instance;
        _history.OnFilesChanged += Add;
    }

    /// <summary>So lange sammelt der Dienst weitere Änderungen, bevor er sie meldet.</summary>
    public TimeSpan CollectTime { get; init; } = TimeSpan.FromSeconds(5);

    /// <summary>Warum die letzte Meldung nicht ankam, sonst <c>null</c>.</summary>
    public string? LastError { get; private set; }

    private void Add(IReadOnlyList<FileChange> changes)
    {
        lock (_lock)
        {
            foreach (var change in changes)
            {
                _pending.Add(change.OldPath);
                _pending.Add(change.NewPath);
            }

            if (_pending.Count > 0 && _signal.CurrentCount == 0) _signal.Release();
        }
    }

    /// <summary>Läuft, bis die App endet. Ist Jellyfin nicht erreichbar, versucht es der Dienst später erneut.</summary>
    public async Task RunAsync(CancellationToken ct)
    {
        while (true)
        {
            await _signal.WaitAsync(ct);
            await Task.Delay(CollectTime, _clock, ct);
            for (var attempt = 0; ; attempt++)
            {
                try
                {
                    await SendAsync(ct);
                    break;
                }
                catch (JellyfinException ex)
                {
                    var delay = RetryDelays[Math.Min(attempt, RetryDelays.Length - 1)];
                    _logger.LogWarning("Änderungen ließen sich Jellyfin nicht melden, neuer Versuch in {Minutes} Minuten: {Message}", delay.TotalMinutes, ex.Message);
                    await Task.Delay(delay, _clock, ct);
                }
            }
        }
    }

    /// <summary>Meldet alles Gesammelte. Bei einem Fehler bleibt es für den nächsten Versuch stehen.</summary>
    /// <returns>Anzahl der gemeldeten Pfade.</returns>
    /// <exception cref="JellyfinException">Jellyfin ist nicht erreichbar oder lehnt ab.</exception>
    public async Task<int> SendAsync(CancellationToken ct = default)
    {
        var settings = await _settings.GetSettingsAsync();
        List<string> paths;
        lock (_lock)
        {
            paths = [.. _pending];
            _pending.Clear();
        }

        if (!settings.Jellyfin.IsConfigured || !settings.Jellyfin.ReportChanges)
        {
            LastError = null;
            return 0;
        }

        try
        {
            var count = await ReportAsync(settings, paths, ct);
            LastError = null;
            if (count > 0) _logger.LogInformation("Jellyfin {Count} geänderte Pfade gemeldet", count);
            return count;
        }
        catch (Exception ex)
        {
            lock (_lock) _pending.UnionWith(paths);
            LastError = ex.Message;
            throw;
        }
    }

    /// <summary>Lässt Jellyfin bestimmte Dateien oder Ordner neu einlesen.</summary>
    /// <param name="localPaths">Aus Sicht von MediaTaqqer. Was nicht zur Bibliothek gehört, entfällt.</param>
    public async Task<int> ReportAsync(AppSettings settings, IReadOnlyCollection<string> localPaths, CancellationToken ct = default)
    {
        var mapper = new JellyfinPathMapper(settings.Jellyfin, settings.GetCategories());
        var updates = await Task.Run(() => localPaths
            .Select(p => (Path: mapper.ToRemote(p), Exists: Path.Exists(p)))
            .Where(u => u.Path != null)
            .Select(u => (u.Path!, u.Exists))
            .Distinct()
            .ToList(), ct);
        if (updates.Count > 0) await _client.ReportChangesAsync(settings.Jellyfin, updates, ct);
        return updates.Count;
    }

    public void Dispose() => _history.OnFilesChanged -= Add;
}
