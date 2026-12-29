using System.Diagnostics;

namespace MediaTaqqer.Core.FileSystem;

/// <summary>Eine geplante Übertragung.</summary>
public readonly record struct PlannedTransfer(string Source, string Target, long Bytes);

/// <summary>
/// Weiß, welche Pfade auf demselben Laufwerk liegen, und prüft vor dem Start, ob der Platz reicht. Innerhalb eines Laufwerks
/// braucht Verschieben keinen zusätzlichen Platz, über Laufwerksgrenzen wird kopiert.
/// </summary>
public class DiskSpace
{
    /// <summary>So viel soll nach dem Vorgang mindestens frei bleiben.</summary>
    public const long Reserve = 200L * 1024 * 1024;

    private sealed record Measurement(Task<DiskSize> Task, long StartedAt);

    private readonly Dictionary<string, Measurement> _running = new(StringComparer.Ordinal);

    /// <summary>So lange darf ein Laufwerk zum Antworten brauchen, danach gilt sein Platz als unbekannt.</summary>
    public TimeSpan Timeout { get; init; } = TimeSpan.FromSeconds(15);

    /// <summary>Was fehlt, oder <c>null</c>, wenn der Platz reicht.</summary>
    /// <param name="alwaysCopies">Auch innerhalb eines Laufwerks wird kopiert statt verschoben.</param>
    public string? GetProblem(IEnumerable<PlannedTransfer> transfers, bool alwaysCopies = false)
    {
        var mounts = GetMounts();
        var needed = transfers.Where(t => alwaysCopies || !IsSameMount(mounts, t.Source, t.Target)).ToList();
        var volumes = GetVolumes(needed.Select(t => t.Target).ToList());

        foreach (var group in needed.Zip(volumes, (t, v) => (Volume: v, t.Bytes)).GroupBy(t => t.Volume.Id))
        {
            var bytes = group.Sum(t => t.Bytes);
            if (group.First().Volume.FreeBytes is { } free && free < bytes + Reserve)
            {
                return $"Zu wenig Speicherplatz am Ziel: {FileSizeText.Format(bytes)} werden gebraucht, dazu {FileSizeText.Format(Reserve)} Reserve. Frei sind {FileSizeText.Format(free)}.";
            }
        }

        return null;
    }

    /// <summary>
    /// Liegen beide Pfade unter demselben Einhängepunkt? Nur dort ist Verschieben ein Umbenennen. Zwei Einhängepunkte derselben
    /// Platte reichen nicht, auch wenn sie sich den Speicher teilen.
    /// </summary>
    public bool IsSameVolume(string first, string second) => IsSameMount(GetMounts(), first, second);

    /// <summary>Der Einhängepunkt, unter dem der Pfad liegt.</summary>
    public string GetMount(string path) => FindMount(GetMounts(), path).Path;

    /// <summary>Einhängepunkte unterhalb eines Ordners, ohne ihn selbst.</summary>
    public IReadOnlyList<string> GetMountsBelow(string folder)
    {
        var fullPath = PathText.Normalize(folder);
        return GetMounts().Select(m => m.Path).Where(m => m.Length > fullPath.Length && PathText.IsEqualOrBelow(m, fullPath)).ToList();
    }

    /// <summary>Freier Platz am angegebenen Ort, <c>null</c>, wenn er sich nicht ermitteln lässt (z. B. manche Netzlaufwerke).</summary>
    public long? GetFreeBytes(string path)
    {
        // Der Ordner selbst weiß mehr als sein Einhängepunkt: Er kann eine Verknüpfung sein oder ein eigenes Kontingent haben
        var (hasAnswered, size) = Wait(Start(PathText.Normalize(path)));
        return size.FreeBytes ?? (hasAnswered ? GetVolumes([path])[0].FreeBytes : null);
    }

    /// <summary>
    /// Der Speicher hinter jedem Pfad, in derselben Reihenfolge. Alle Laufwerke werden gleichzeitig gefragt, ein hängendes hält
    /// die übrigen nicht auf.
    /// </summary>
    public IReadOnlyList<Volume> GetVolumes(IReadOnlyList<string> paths)
    {
        var mounts = GetMounts();
        var found = paths.Select(p => FindMount(mounts, p)).ToList();
        var measurements = found.DistinctBy(m => m.Id).Select(m => (m.Id, Measurement: Start(m.Path))).ToList();

        // Freigaben eines NAS und Datasets eines Pools haben eigene Nummern, melden aber exakt denselben freien Platz.
        // Trifft das zufällig auf zwei Platten zu, wird nur zu vorsichtig geplant.
        var idsByFreeBytes = new Dictionary<long, string>();
        var volumes = new Dictionary<string, (string Id, DiskSize Size)>(StringComparer.Ordinal);
        foreach (var (id, measurement) in measurements)
        {
            var size = Wait(measurement).Size;
            var sharedId = size.FreeBytes is not { } free || idsByFreeBytes.TryAdd(free, id) ? id : idsByFreeBytes[free];
            volumes[id] = (sharedId, size);
        }

        return found.Select(m => new Volume(m.Path, volumes[m.Id].Id, volumes[m.Id].Size.FreeBytes, volumes[m.Id].Size.TotalBytes)).ToList();
    }

    /// <summary>Beginnt eine Messung. Hängt eine frühere noch, wird auf diese gewartet, statt einen weiteren Thread zu verlieren.</summary>
    private Measurement Start(string path)
    {
        lock (_running)
        {
            if (_running.TryGetValue(path, out var running) && !running.Task.IsCompleted) return running;

            foreach (var finished in _running.Where(m => m.Value.Task.IsCompleted).Select(m => m.Key).ToList()) _running.Remove(finished);
            return _running[path] = new Measurement(
                Task.Factory.StartNew(() => Measure(path), CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default),
                Stopwatch.GetTimestamp());
        }
    }

    private (bool HasAnswered, DiskSize Size) Wait(Measurement measurement)
    {
        var remaining = Timeout - Stopwatch.GetElapsedTime(measurement.StartedAt);
        return measurement.Task.Wait(remaining > TimeSpan.Zero ? remaining : TimeSpan.Zero) ? (true, measurement.Task.Result) : (false, default);
    }

    /// <summary>Fragt das Betriebssystem. Darf hängen, aber nicht scheitern.</summary>
    protected virtual DiskSize Measure(string path)
    {
        if (OperatingSystem.IsWindows()) return WindowsVolumes.GetSize(path);

        try
        {
            var drive = new DriveInfo(path);
            return new DiskSize(drive.AvailableFreeSpace, drive.TotalSize);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return default;
        }
    }

    /// <summary>Alle Einhängepunkte bzw. Laufwerke.</summary>
    protected virtual IReadOnlyList<MountPoint> GetMounts()
    {
        try
        {
            if (OperatingSystem.IsLinux()) return LinuxMounts.Read();

            var drives = DriveInfo.GetDrives().Select(d => PathText.Normalize(d.Name)).Select(p => new MountPoint(p, p));
            if (!OperatingSystem.IsWindows()) return drives.ToList();

            // Verbundene Netzlaufwerke kennt nur die zweite Liste
            return WindowsVolumes.Read().Concat(drives).DistinctBy(m => m.Path, StringComparer.OrdinalIgnoreCase).ToList();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    private static bool IsSameMount(IReadOnlyList<MountPoint> mounts, string first, string second) =>
        string.Equals(FindMount(mounts, first).Path, FindMount(mounts, second).Path, PathText.Comparison);

    /// <summary>Der tiefste Einhängepunkt über dem Pfad. Windows-Netzfreigaben stehen in keiner Liste und zählen als eigener.</summary>
    private static MountPoint FindMount(IReadOnlyList<MountPoint> mounts, string path)
    {
        var fullPath = PathText.Normalize(path);
        var deepest = mounts.Where(m => PathText.IsEqualOrBelow(fullPath, m.Path)).OrderByDescending(m => m.Path.Length).Select(m => (MountPoint?)m).FirstOrDefault();
        var root = Path.GetPathRoot(fullPath)!;
        return deepest ?? new MountPoint(root, root);
    }
}
