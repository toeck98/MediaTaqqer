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

    private readonly Dictionary<string, (string Id, long? FreeBytes)> _disks = new() { [SystemMount] = ("system", systemFreeBytes) };

    public long? SystemFreeBytes { set => _disks[SystemMount] = ("system", value); }

    /// <summary>Läuft bei jeder Messung, z. B. um ein hängendes Netzlaufwerk nachzustellen.</summary>
    public Action<string>? OnMeasure { get; init; }

    /// <param name="id">Gleich bei zwei Einhängepunkten derselben Platte.</param>
    public FakeDisks Add(string mount, long? freeBytes = Plenty, string? id = null)
    {
        _disks[PathText.Normalize(mount)] = (id ?? mount, freeBytes == Plenty ? Plenty + _disks.Count : freeBytes);
        return this;
    }

    protected override IReadOnlyList<MountPoint> GetMounts() => _disks.Select(d => new MountPoint(d.Key, d.Value.Id)).ToList();

    protected override DiskSize Measure(string path)
    {
        OnMeasure?.Invoke(path);
        var disk = _disks.Where(d => PathText.IsEqualOrBelow(path, d.Key)).MaxBy(d => d.Key.Length).Value;
        return new DiskSize(disk.FreeBytes, disk.FreeBytes);
    }
}
