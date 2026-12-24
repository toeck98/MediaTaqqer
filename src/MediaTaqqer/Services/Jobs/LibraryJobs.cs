using MediaTaqqer.Library.Catalog;

namespace MediaTaqqer.Services.Jobs;

/// <summary>Aufträge rund um die Bibliothek, die mehrere Seiten starten.</summary>
public sealed class LibraryJobs(JobService jobs, LibraryScanner scanner, LibraryCatalog catalog, TitleRenamer renamer)
{
    public const string JobKey = "library";

    public Job Scan() => jobs.FindActive(JobKey) ?? jobs.Enqueue(new JobRequest(JobKey, "Bibliothek einlesen", JobLane.Background, async (progress, ct) =>
    {
        var summary = await scanner.ScanAsync(progress, ct);
        return new JobOutcome(
            $"{Count(summary.Titles, "Titel", "Titel")} mit {Count(summary.Files, "Datei", "Dateien")}, {summary.ReadFiles} neu gelesen.",
            summary.Problems.Select(p => (p.Path, p.Reason)).ToList());
    }));

    /// <summary>Nach dem Zurücknehmen eines Vorgangs stimmt das Verzeichnis nicht mehr. Ohne Verzeichnis ist nichts zu tun.</summary>
    public void RefreshIfUsed()
    {
        if (catalog.GetTitles().Count > 0) Scan();
    }

    public void Rename(IReadOnlyList<TitleRenamePlan> plans)
    {
        if (jobs.FindActive(JobKey) != null) return;
        var title = plans.Count == 1 ? plans[0].Title.DisplayName : $"{plans.Count} Titel";
        jobs.Enqueue(new JobRequest(JobKey, $"Umbenennen: {title}", JobLane.Foreground, async (progress, ct) =>
        {
            var result = await renamer.ExecuteAsync(plans, progress, ct);
            return new JobOutcome($"{Count(result.FileCount, "Datei", "Dateien")} und {Count(result.FolderCount, "Ordner", "Ordner")} umbenannt.", result.Errors.ToList(), result.WasCancelled);
        }));
    }

    private static string Count(int count, string one, string many) => $"{count} {(count == 1 ? one : many)}";
}
