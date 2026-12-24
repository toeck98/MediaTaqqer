using MediaTaqqer.Library.History;
using MediaTaqqer.Services.Jobs;
using MudBlazor;

namespace MediaTaqqer.Services;

/// <summary>Fragt vor dem Zurücknehmen nach und startet dafür einen Auftrag. Der Vorgang kann Tage alt sein, ein Versehen wäre teuer.</summary>
public sealed class UndoDialog(OperationHistory history, IDialogService dialogService, JobService jobs, LibraryJobs libraryJobs)
{
    /// <summary>Liefert <c>true</c>, wenn etwas zurückgenommen wurde.</summary>
    public async Task<bool> ConfirmAndUndoAsync(Operation operation)
    {
        var confirmed = await dialogService.ShowMessageBoxAsync(
            "Vorgang zurücknehmen?",
            $"{operation.DisplayText} vom {operation.StartedAt.LocalDateTime:dd.MM.yyyy HH:mm}",
            yesText: "Zurücknehmen",
            cancelText: "Abbrechen");
        if (confirmed != true) return false;

        var job = jobs.Enqueue(new JobRequest("undo", $"Zurücknehmen: {operation.Description}", JobLane.Foreground, async (progress, ct) =>
        {
            var result = await history.UndoAsync(operation.Id, progress, ct);
            return new JobOutcome(result.Message, result.Errors, ct.IsCancellationRequested, result);
        }));
        await job.Completion;
        if (job.Outcome?.Result is not UndoResult { RestoredCount: > 0 }) return false;

        libraryJobs.RefreshIfUsed();
        return true;
    }
}
