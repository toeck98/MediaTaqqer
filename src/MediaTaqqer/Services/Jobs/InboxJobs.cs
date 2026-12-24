using MediaTaqqer.Library.Import;
using MediaTaqqer.Library.Webhooks;

namespace MediaTaqqer.Services.Jobs;

/// <summary>Verarbeitet, was die Überwachung im Eingang gefunden hat.</summary>
public sealed class InboxJobs(JobService jobs, InboxSessions sessions, InboxWatcher watcher, WebhookSender webhook)
{
    public const string JobKey = "inbox";

    public bool IsBusy => jobs.FindActive(JobKey) != null;

    public Job Process(InboxArrival arrival) => jobs.Enqueue(new JobRequest(JobKey, "Neues im Eingang einlesen", JobLane.Background, async (progress, ct) =>
    {
        try
        {
            var outcome = await RunAsync(arrival, progress, ct);
            watcher.Complete(arrival);
            return outcome;
        }
        catch
        {
            watcher.Postpone(arrival);
            throw;
        }
    }));

    private async Task<JobOutcome> RunAsync(InboxArrival arrival, IProgress<int> progress, CancellationToken ct)
    {
        var session = sessions.Get(arrival.Inbox.Path);
        var added = await session.AddAsync(arrival.Inbox, arrival.Entries.Select(e => e.Path).ToList(), progress, ct);
        List<ImportFileResult> results = arrival.Inbox.ImportsAutomatically ? await session.ExecuteSureAsync(added, progress, ct) : [];

        var waiting = session.Rows.Where(r => added.Contains(r.Path) && IsWaiting(r)).ToList();
        if (waiting.Count > 0) webhook.Enqueue(CreateEvent(waiting));

        var done = results.Count(r => r.Outcome == ImportOutcome.Success);
        var parts = new[]
        {
            done > 0 ? $"{Count(done)} einsortiert" : null,
            waiting.Count > 0 ? $"{Count(waiting.Count)} im Eingang zu bestätigen" : null
        }.OfType<string>().ToList();
        return new JobOutcome(
            parts.Count == 0 ? "Nichts Neues zum Einsortieren." : $"{string.Join(", ", parts)}.",
            results.Where(r => r.Outcome == ImportOutcome.Failed).Select(r => (r.Plan.Item.File.FileName, r.Error ?? string.Empty)).ToList(),
            results.Any(r => r.Outcome == ImportOutcome.Cancelled));
    }

    /// <summary>Die Datei könnte in die Bibliothek und wartet auf einen Menschen.</summary>
    public static bool IsWaiting(InboxRow row) => row.Plan is { IsAlreadyImported: false, Item.IsClutter: false } plan && plan.Selection.Choice != ExistingFileChoice.Skip;

    internal static WebhookEvent CreateEvent(IReadOnlyCollection<InboxRow> waiting)
    {
        var sure = waiting.Count(r => r.Plan.IsPreselected);
        var message = sure == waiting.Count ? $"{Count(sure)} bereit zum Einsortieren."
            : sure == 0 ? $"{Count(waiting.Count)} zu prüfen."
            : $"{Count(sure)} bereit zum Einsortieren, {waiting.Count - sure} zu prüfen.";
        return new WebhookEvent("inbox_ready", sure == waiting.Count ? "success" : "warning", "Neu im Eingang", message);
    }

    private static string Count(int count) => count == 1 ? "1 Datei" : $"{count} Dateien";
}
