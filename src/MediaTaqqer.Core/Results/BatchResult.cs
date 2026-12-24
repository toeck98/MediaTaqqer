namespace MediaTaqqer.Core.Results;

/// <summary>
/// Ergebnis einer Batch-Operation über mehrere Dateien: Erfolge werden gezählt,
/// Fehler pro Datei gesammelt, damit die UI sie anzeigen kann (statt sie zu verschlucken).
/// </summary>
public class BatchResult
{
    public int SuccessCount { get; set; }
    public List<(string File, string Error)> Errors { get; set; } = [];

    /// <summary>Der Lauf wurde abgebrochen; bereits bearbeitete Dateien bleiben geändert.</summary>
    public bool WasCancelled { get; set; }

    public bool HasErrors => Errors.Count > 0;

    /// <summary>Kurze, für Snackbars geeignete Zusammenfassung der Fehler (maximal drei Dateien).</summary>
    public string FormatErrorSummary(int maxEntries = 3)
    {
        var lines = Errors
            .Take(maxEntries)
            .Select(e => $"{Path.GetFileName(e.File)}: {e.Error}");
        var summary = string.Join(" | ", lines);
        return Errors.Count > maxEntries
            ? $"{summary} | … und {Errors.Count - maxEntries} weitere"
            : summary;
    }
}
