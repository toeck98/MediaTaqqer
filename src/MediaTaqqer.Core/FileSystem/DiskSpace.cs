namespace MediaTaqqer.Core.FileSystem;

/// <summary>Eine geplante Übertragung.</summary>
public readonly record struct PlannedTransfer(string Source, string Target, long Bytes);

/// <summary>
/// Prüft vor dem Start, ob der Platz reicht. Innerhalb eines Laufwerks braucht Verschieben keinen zusätzlichen Platz, über
/// Laufwerksgrenzen wird kopiert.
/// </summary>
public class DiskSpace
{
    /// <summary>So viel soll nach dem Vorgang mindestens frei bleiben.</summary>
    public const long Reserve = 200L * 1024 * 1024;

    /// <summary>Was fehlt, oder <c>null</c>, wenn der Platz reicht.</summary>
    /// <param name="alwaysCopies">Auch innerhalb eines Laufwerks wird kopiert statt verschoben.</param>
    public string? GetProblem(IEnumerable<PlannedTransfer> transfers, bool alwaysCopies = false)
    {
        var mounts = GetMounts();
        var needed = transfers
            .Select(t => (Mount: FindMount(mounts, t.Target), SourceMount: FindMount(mounts, t.Source), t.Bytes))
            .Where(t => alwaysCopies || t.Mount != t.SourceMount)
            .GroupBy(t => t.Mount, t => t.Bytes);

        foreach (var group in needed)
        {
            var bytes = group.Sum();
            if (GetFreeBytes(group.Key) is { } free && free < bytes + Reserve)
            {
                return $"Zu wenig Speicherplatz am Ziel: {FileSizeText.Format(bytes)} werden gebraucht, dazu {FileSizeText.Format(Reserve)} Reserve. Frei sind {FileSizeText.Format(free)}.";
            }
        }

        return null;
    }

    /// <summary>Liegen beide Pfade auf demselben Laufwerk bzw. unter demselben Einhängepunkt? Nur dort ist Verschieben ein Umbenennen.</summary>
    public bool IsSameVolume(string first, string second)
    {
        var mounts = GetMounts();
        return string.Equals(FindMount(mounts, first), FindMount(mounts, second), PathText.Comparison);
    }

    /// <summary>Freier Platz am angegebenen Ort, <c>null</c>, wenn er sich nicht ermitteln lässt (z. B. manche Netzlaufwerke).</summary>
    public virtual long? GetFreeBytes(string path)
    {
        try
        {
            return new DriveInfo(path).AvailableFreeSpace;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return null;
        }
    }

    /// <summary>Einhängepunkte bzw. Laufwerke.</summary>
    protected virtual IReadOnlyList<string> GetMounts()
    {
        try
        {
            return DriveInfo.GetDrives().Select(d => PathText.Normalize(d.Name)).ToList();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    /// <summary>Der tiefste Einhängepunkt über dem Pfad. Windows-Netzfreigaben stehen in keiner Liste und zählen als eigener.</summary>
    private static string FindMount(IReadOnlyList<string> mounts, string path)
    {
        var fullPath = PathText.Normalize(path);
        return mounts.Where(m => PathText.IsEqualOrBelow(fullPath, m)).MaxBy(m => m.Length)
               ?? Path.GetPathRoot(fullPath)!;
    }
}
