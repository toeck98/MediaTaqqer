using MediaTaqqer.Core.Media;

namespace MediaTaqqer.Core.FileSystem;

/// <summary>Ein Pfad, der beim Einlesen übersprungen werden musste, mit lesbarem Grund.</summary>
public record ScanProblem(string Path, string Reason);

/// <summary>
/// Ergebnis eines Verzeichnisscans. <see cref="Problems"/> nennt alles, was nicht gelesen werden konnte - eine leere
/// Dateiliste bedeutet also nur dann „keine Videos“, wenn es auch keine Probleme gab.
/// </summary>
public record DirectoryScan(List<MediaFile> Files, List<ScanProblem> Problems)
{
    public bool HasProblems => Problems.Count > 0;

    /// <summary>Kurze, für Snackbars geeignete Zusammenfassung (maximal <paramref name="maxEntries"/> Pfade).</summary>
    public string FormatProblems(int maxEntries = 3)
    {
        var summary = string.Join(" | ", Problems.Take(maxEntries).Select(p => $"{p.Path}: {p.Reason}"));
        return Problems.Count > maxEntries
            ? $"{summary} | … und {Problems.Count - maxEntries} weitere"
            : summary;
    }
}
