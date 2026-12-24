using Microsoft.AspNetCore.Components;

namespace MediaTaqqer.Services.Jobs;

/// <summary>
/// Basis für Seiten, die Aufträge starten. Der Auftrag überlebt das Verlassen der Seite; beim Zurückkehren findet sie ihn
/// über <see cref="JobKey"/> wieder.
/// </summary>
public abstract class JobPage : ComponentBase, IDisposable
{
    [Inject] protected JobService Jobs { get; set; } = null!;

    /// <summary>Eindeutig je Seite.</summary>
    protected abstract string JobKey { get; }

    /// <summary>Der wartende oder laufende Auftrag dieser Seite.</summary>
    protected Job? ActiveJob { get; private set; }

    protected bool IsBusy => ActiveJob != null;

    protected override void OnInitialized()
    {
        ActiveJob = Jobs.FindActive(JobKey);
        Jobs.OnChanged += HandleChanged;
        Jobs.OnFinished += HandleFinished;
    }

    protected void StartJob(string title, JobLane lane, Func<IProgress<int>, CancellationToken, Task<JobOutcome>> run)
    {
        if (IsBusy) return;
        ActiveJob = Jobs.Enqueue(new JobRequest(JobKey, title, lane, run));
    }

    /// <summary>Der Auftrag ist fertig und die Seite noch offen, z. B. um den Ordner neu einzulesen.</summary>
    protected virtual Task OnJobFinishedAsync(Job job) => Task.CompletedTask;

    private void HandleChanged(Job job)
    {
        if (job.Key != JobKey) return;
        _ = InvokeAsync(() =>
        {
            // Auch die Überwachung oder ein zweites Fenster kann einen Auftrag dieser Seite starten
            ActiveJob ??= Jobs.FindActive(JobKey);
            StateHasChanged();
        });
    }

    private void HandleFinished(Job job)
    {
        if (job.Key != JobKey) return;
        _ = InvokeAsync(async () =>
        {
            ActiveJob = Jobs.FindActive(JobKey);
            try
            {
                await OnJobFinishedAsync(job);
                StateHasChanged();
            }
            catch (Exception ex)
            {
                await DispatchExceptionAsync(ex);
            }
        });
    }

    public virtual void Dispose()
    {
        Jobs.OnChanged -= HandleChanged;
        Jobs.OnFinished -= HandleFinished;
        GC.SuppressFinalize(this);
    }
}
