using MediaTaqqer.Core.Media;
using MediaTaqqer.Core.Results;
using MediaTaqqer.Library.Catalog;

namespace MediaTaqqer.Services.Jobs;

/// <summary>Aufträge rund um die Bibliothek, die mehrere Seiten starten.</summary>
public sealed class LibraryJobs(JobService jobs, LibraryScanner scanner, LibraryCatalog catalog, TitleRenamer renamer, LibraryTracks tracks, LibraryRemuxer remuxer)
{
    public const string JobKey = "library";

    /// <summary>Ein Auftrag von Bibliothek oder Eingang wartet oder läuft. So lange bleiben die Zielordner, wie sie sind.</summary>
    public bool IsLibraryInUse => jobs.FindActive(JobKey) != null || jobs.FindActive(InboxJobs.JobKey) != null;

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
        var title = plans.Count == 1 ? plans[0].Title.DisplayName : $"{plans.Count} Titel";
        Start($"Umbenennen: {title}", async (progress, ct) =>
        {
            var result = await renamer.ExecuteAsync(plans, progress, ct);
            return new JobOutcome($"{Count(result.FileCount, "Datei", "Dateien")} und {Count(result.FolderCount, "Ordner", "Ordner")} umbenannt.", result.Errors.ToList(), result.WasCancelled);
        });
    }

    public void Fix(IReadOnlyCollection<long> titleIds) => Start("Spuren korrigieren", async (progress, ct) =>
        Describe(await tracks.FixAsync(titleIds, progress, ct), "korrigiert"));

    public void SetLanguages(CatalogEntry entry, IReadOnlyCollection<(UnnamedTracks Tracks, string Language)> choices) =>
        Start($"Sprache setzen: {entry.Title.DisplayName}", async (progress, ct) => Describe(await tracks.SetLanguagesAsync(entry, choices, progress, ct), "geändert"));

    /// <summary>Läuft auf der Spur für lange Vorgänge, denn jede Datei wird ganz neu geschrieben.</summary>
    public void Remux(IReadOnlyList<(CatalogEntry Entry, RemuxPlan Plan)> plans) =>
        Start($"Spuren bereinigen: {Count(plans.Count, "Datei", "Dateien")}", async (progress, ct) => Describe(await remuxer.ExecuteAsync(plans, progress, ct), "neu geschrieben"), JobLane.Background);

    private void Start(string title, Func<IProgress<int>, CancellationToken, Task<JobOutcome>> run, JobLane lane = JobLane.Foreground)
    {
        if (jobs.FindActive(JobKey) == null) jobs.Enqueue(new JobRequest(JobKey, title, lane, run));
    }

    private static JobOutcome Describe(BatchResult result, string verb) =>
        new($"{Count(result.SuccessCount, "Datei", "Dateien")} {verb}{(result.Errors.Count > 0 ? $", {result.Errors.Count} fehlgeschlagen" : "")}.", result.Errors.Select(e => (Path.GetFileName(e.Item1), e.Item2)).ToList(), result.WasCancelled);

    private static string Count(int count, string one, string many) => $"{count} {(count == 1 ? one : many)}";
}
