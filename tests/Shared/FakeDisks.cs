using MediaTaqqer.Core.FileSystem;

namespace MediaTaqqer.Tests.Shared;

/// <summary>
/// Nachgebaute Laufwerke. Jeder mit <see cref="Add"/> genannte Ordner verhält sich wie ein eigener Einhängepunkt, alles
/// Übrige liegt auf der Systemplatte.
/// </summary>
public sealed class FakeDisks(long? systemFreeBytes = FakeDisks.Plenty) : DiskSpace
{
    /// <summary>Genug für alles. Jedes weitere Laufwerk bekommt etwas mehr, damit keine zwei als dasselbe gelten.</summary>
    public const long Plenty = 1024L * 1024 * 1024 * 1024;

    private static readonly string SystemMount = Path.GetPathRoot(Path.GetTempPath())!;

    private readonly Dictionary<string, (string Id, long? FreeBytes, long? TotalBytes)> _disks =
        new() { [SystemMount] = ("system", systemFreeBytes, systemFreeBytes) };

    public long? SystemFreeBytes { set => _disks[SystemMount] = ("system", value, value); }

    /// <summary>Läuft bei jeder Messung, z. B. um ein hängendes Netzlaufwerk nachzustellen.</summary>
    public Action<string>? OnMeasure { get; init; }

    /// <param name="id">Gleich bei zwei Einhängepunkten derselben Platte.</param>
    /// <param name="totalBytes">Ohne Angabe so groß wie der freie Platz.</param>
    public FakeDisks Add(string mount, long? freeBytes = Plenty, string? id = null, long? totalBytes = null)
    {
        var free = freeBytes == Plenty ? Plenty + _disks.Count : freeBytes;
        _disks[PathText.Normalize(mount)] = (id ?? mount, free, totalBytes ?? free);
        return this;
    }

    /// <summary>Ändert den freien Platz eines Laufwerks, etwa weil inzwischen etwas anderes darauf geschrieben hat.</summary>
    public void SetFree(string mount, long? freeBytes)
    {
        var key = PathText.Normalize(mount);
        _disks[key] = _disks[key] with { FreeBytes = freeBytes };
    }

    protected override IReadOnlyList<MountPoint> GetMounts() => _disks.Select(d => new MountPoint(d.Key, d.Value.Id)).ToList();

    protected override DiskSize Measure(string path)
    {
        OnMeasure?.Invoke(path);
        var disk = _disks.Where(d => PathText.IsEqualOrBelow(path, d.Key)).MaxBy(d => d.Key.Length).Value;
        return new DiskSize(disk.FreeBytes, disk.TotalBytes);
    }
}
