using MediaTaqqer.Core.FileSystem;

namespace MediaTaqqer.Core.Placement;

/// <summary>
/// Führt den freien Platz während einer Planung wie ein Konto, eines je <see cref="Volume.Id"/>. Ordner auf demselben Speicher
/// verplanen ihn so nicht doppelt. Unbekannter Platz blockiert nichts.
/// </summary>
public sealed class SpaceBudget
{
    private readonly Dictionary<string, long> _booked = new(StringComparer.Ordinal);

    /// <summary>Was nach allem bisher Gebuchten übrig ist, <c>null</c>, wenn sich der freie Platz nicht ermitteln ließ.</summary>
    public long? GetRemaining(Volume volume) => volume.FreeBytes - _booked.GetValueOrDefault(volume.Id);

    /// <summary>Passt das noch dazu, sodass <paramref name="keepFree"/> frei bleibt? Nichts passt immer.</summary>
    public bool Fits(Volume volume, long bytes, long keepFree = DiskSpace.Reserve) => GetShortfall(volume, GetRemaining(volume), bytes, keepFree) <= 0;

    /// <summary>Wie <see cref="Fits"/>, aber so, als wäre noch nichts gebucht.</summary>
    public bool FitsAlone(Volume volume, long bytes, long keepFree = DiskSpace.Reserve) => GetShortfall(volume, volume.FreeBytes, bytes, keepFree) <= 0;

    /// <summary>So viel fehlt, damit es passt, 0 oder weniger, wenn es passt.</summary>
    public long GetShortfall(Volume volume, long bytes, long keepFree = DiskSpace.Reserve) => GetShortfall(volume, GetRemaining(volume), bytes, keepFree);

    public void Book(Volume volume, long bytes) => _booked[volume.Id] = _booked.GetValueOrDefault(volume.Id) + bytes;

    private static long GetShortfall(Volume volume, long? free, long bytes, long keepFree) => bytes <= 0 || free == null ? 0 : bytes + keepFree - free.Value;
}
