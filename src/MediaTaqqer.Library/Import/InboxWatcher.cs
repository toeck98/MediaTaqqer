using System.Globalization;
using MediaTaqqer.Core.FileSystem;
using MediaTaqqer.Core.Import;
using MediaTaqqer.Library.Settings;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace MediaTaqqer.Library.Import;

/// <summary>Eine Datei oder ein Ordner direkt im Eingang.</summary>
/// <param name="Signature">Ändert sich, sobald sich darin etwas ändert.</param>
public sealed record InboxEntry(string Path, string Signature);

/// <summary>Neues in einem Eingangsordner, das vollständig angekommen ist.</summary>
public sealed record InboxArrival(InboxSettings Inbox, IReadOnlyList<InboxEntry> Entries);

/// <summary>
/// Findet Neues in den überwachten Eingangsordnern. Netzlaufwerke melden Änderungen nicht zuverlässig, deshalb sieht der
/// Dienst regelmäßig nach. Fertig ist etwas erst, wenn es sich eine Weile nicht geändert hat und keine angefangenen
/// Downloads darin liegen.
/// </summary>
public sealed class InboxWatcher(SettingsService settingsService, IFileAccessPolicy policy, TimeProvider? clock = null, ILogger<InboxWatcher>? logger = null) : IDisposable
{
    /// <summary>So lange darf sich nichts ändern.</summary>
    public static readonly TimeSpan QuietTime = TimeSpan.FromMinutes(2);

    /// <summary>Nach einem Fehler, z. B. ohne Internet, wird die Pause mit jedem Versuch länger.</summary>
    private static readonly TimeSpan RetryStep = TimeSpan.FromMinutes(15);
    private const int MaxRetrySteps = 8;

    private readonly TimeProvider _clock = clock ?? TimeProvider.System;
    private readonly ILogger _logger = logger ?? NullLogger<InboxWatcher>.Instance;
    private readonly Lock _lock = new();
    private readonly SemaphoreSlim _signal = new(0, 1);

    /// <summary>Seit wann ein Eintrag unverändert ist.</summary>
    private readonly Dictionary<string, (string Signature, DateTimeOffset Since)> _seen = [];

    /// <summary>Bereits verarbeitete Einträge mit ihrem damaligen Stand.</summary>
    private readonly Dictionary<string, string> _handled = [];
    private readonly Dictionary<string, (DateTimeOffset Until, int Attempts)> _postponed = [];

    /// <summary>Von außen angemeldete Einträge. Sie gelten sofort als vollständig.</summary>
    private readonly HashSet<string> _announced = [];

    /// <summary>Kehrt nach der Zeit zurück, oder sobald etwas angemeldet wurde.</summary>
    public Task WaitAsync(TimeSpan time, CancellationToken ct) => _signal.WaitAsync(time, ct);

    /// <summary>Sieht einmal in allen Eingangsordnern nach.</summary>
    public async Task<List<InboxArrival>> CheckAsync(CancellationToken ct = default)
    {
        var settings = await settingsService.GetSettingsAsync();
        return await Task.Run(() =>
        {
            var arrivals = new List<InboxArrival>();
            foreach (var inbox in settings.Inboxes)
            {
                ct.ThrowIfCancellationRequested();
                try
                {
                    if (Check(inbox) is { Count: > 0 } entries) arrivals.Add(new InboxArrival(inbox, entries));
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    // Die übrigen Eingangsordner sollen darunter nicht leiden
                    _logger.LogWarning(ex, "Der Eingangsordner {Path} ließ sich nicht prüfen", inbox.Path);
                }
            }

            return arrivals;
        }, ct);
    }

    private List<InboxEntry> Check(InboxSettings inbox)
    {
        lock (_lock)
        {
            if (!inbox.IsWatched && !_announced.Any(a => IsIn(inbox, a))) return [];
        }

        if (!policy.IsAccessibleFolder(inbox.Path)) return []; // z. B. ein Netzlaufwerk, das gerade fehlt

        var now = _clock.GetUtcNow();
        var current = Directory.EnumerateFileSystemEntries(inbox.Path)
            .Where(p => !MediaFolders.IsHidden(Path.GetFileName(p)))
            .Select(Observe)
            .OfType<(InboxEntry Entry, bool IsUnfinished)>()
            .ToList();
        lock (_lock)
        {
            foreach (var gone in _seen.Keys.Concat(_handled.Keys).Concat(_announced).Where(p => IsIn(inbox, p)).Except(current.Select(c => c.Entry.Path)).ToList())
            {
                _seen.Remove(gone);
                _handled.Remove(gone);
                _announced.Remove(gone);
            }

            var arrived = new List<InboxEntry>();
            foreach (var (entry, isUnfinished) in current)
            {
                if (!_seen.TryGetValue(entry.Path, out var seen) || seen.Signature != entry.Signature) _seen[entry.Path] = seen = (entry.Signature, now);
                if (_announced.Contains(entry.Path)) arrived.Add(entry);
                else if (inbox.IsWatched && !isUnfinished && now - seen.Since >= QuietTime && _handled.GetValueOrDefault(entry.Path) != entry.Signature) arrived.Add(entry);
            }

            return _postponed.TryGetValue(inbox.Path, out var postponed) && now < postponed.Until ? [] : arrived;
        }
    }

    /// <summary><c>null</c>, wenn kein Video darin liegt oder der Eintrag gerade verschwindet.</summary>
    private static (InboxEntry Entry, bool IsUnfinished)? Observe(string path)
    {
        try
        {
            var files = File.Exists(path)
                ? [new FileInfo(path)]
                : new DirectoryInfo(path).EnumerateFiles("*", new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint }).ToList();
            var isUnfinished = files.Exists(f => UnfinishedFileRule.IsUnfinished(f.Name));
            if (!isUnfinished && !files.Exists(f => FileService.IsVideo(f.Name))) return null;

            var signature = string.Create(CultureInfo.InvariantCulture, $"{files.Count}|{files.Sum(f => f.Length)}|{files.Max(f => f.LastWriteTimeUtc.Ticks)}");
            return (new InboxEntry(path, signature), isUnfinished);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>Der Fund ist verarbeitet und kommt erst wieder, wenn sich daran etwas ändert.</summary>
    public void Complete(InboxArrival arrival)
    {
        lock (_lock)
        {
            _postponed.Remove(arrival.Inbox.Path);
            foreach (var entry in arrival.Entries)
            {
                _handled[entry.Path] = entry.Signature;
                _announced.Remove(entry.Path);
            }
        }
    }

    /// <summary>Der Fund ließ sich nicht verarbeiten und kommt später noch einmal.</summary>
    public void Postpone(InboxArrival arrival)
    {
        lock (_lock)
        {
            var attempts = Math.Min(_postponed.GetValueOrDefault(arrival.Inbox.Path).Attempts + 1, MaxRetrySteps);
            _postponed[arrival.Inbox.Path] = (_clock.GetUtcNow() + RetryStep * attempts, attempts);
        }
    }

    /// <summary>
    /// Meldet eine fertige Datei oder einen fertigen Ordner an, auch in nicht überwachten Eingangsordnern.
    /// </summary>
    /// <param name="path">
    /// Vollständig oder ab dem Eingangsordner. Sieht das andere Programm den Ordner unter einem anderen Pfad, genügt der Name
    /// am Ende. Leer meldet alles an, was gerade im Eingang liegt.
    /// </param>
    /// <returns>Namen der angemeldeten Einträge, leer, wenn nichts passt.</returns>
    public async Task<IReadOnlyList<string>> AnnounceAsync(string? path)
    {
        var inboxes = (await settingsService.GetSettingsAsync()).Inboxes.Where(i => policy.IsAccessibleFolder(i.Path)).ToList();
        var entries = await Task.Run(() => string.IsNullOrWhiteSpace(path)
            ? inboxes.SelectMany(GetEntries).ToList()
            : Find(inboxes, path.Trim()));
        if (entries.Count == 0) return [];

        lock (_lock)
        {
            _announced.UnionWith(entries);
            _postponed.Clear();
            if (_signal.CurrentCount == 0) _signal.Release();
        }

        return entries.Select(e => Path.GetFileName(e)).ToList();
    }

    private static IEnumerable<string> GetEntries(InboxSettings inbox) =>
        Directory.EnumerateFileSystemEntries(inbox.Path).Where(p => !MediaFolders.IsHidden(Path.GetFileName(p)));

    /// <summary>
    /// Die Einträge direkt in einem Eingang, zu denen der Pfad gehört. Verglichen wird nur mit dem, was wirklich dort liegt.
    /// So führt kein Pfad von außen woandershin.
    /// </summary>
    private static List<string> Find(List<InboxSettings> inboxes, string path)
    {
        foreach (var inbox in inboxes)
        {
            if (FindByPath(inbox, path) is { Count: > 0 } entries) return entries;
        }

        var name = path.Split(['/', '\\'], StringSplitOptions.RemoveEmptyEntries).LastOrDefault();
        return inboxes.SelectMany(GetEntries).Where(e => Path.GetFileName(e).Equals(name, PathText.Comparison)).Take(1).ToList();
    }

    private static List<string> FindByPath(InboxSettings inbox, string path)
    {
        var inboxPath = PathText.Normalize(inbox.Path);
        string full;
        try
        {
            full = PathText.Normalize(Path.Combine(inboxPath, path));
        }
        catch (ArgumentException)
        {
            return [];
        }

        return full.Equals(inboxPath, PathText.Comparison)
            ? GetEntries(inbox).ToList()
            : GetEntries(inbox).Where(e => PathText.IsEqualOrBelow(full, PathText.Normalize(e))).ToList();
    }

    private static bool IsIn(InboxSettings inbox, string entryPath) => PathText.IsEqualOrBelow(entryPath, inbox.Path);

    public void Dispose() => _signal.Dispose();
}
