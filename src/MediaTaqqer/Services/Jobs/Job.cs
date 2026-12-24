namespace MediaTaqqer.Services.Jobs;

public enum JobState
{
    Queued,
    Running,

    /// <summary>Abbruch angefordert, die laufende Datei wird noch fertig.</summary>
    Cancelling,
    Succeeded,
    CompletedWithErrors,
    Failed,
    Cancelled
}

/// <summary>In jeder Spur läuft ein Auftrag nach dem anderen, die beiden Spuren laufen nebeneinander.</summary>
public enum JobLane
{
    /// <summary>Lange Läufe über viele Dateien, z. B. Prüfungen.</summary>
    Background,

    /// <summary>Kurze Aktionen, auf die jemand wartet, z. B. Umbenennen.</summary>
    Foreground
}

/// <summary>Was ein Auftrag am Ende meldet.</summary>
/// <param name="Message">Ein Satz für die Oberfläche.</param>
/// <param name="Result">Fachliches Ergebnis für die Seite, die den Auftrag gestartet hat.</param>
public sealed record JobOutcome(
    string Message,
    IReadOnlyList<(string File, string Error)>? Errors = null,
    bool WasCancelled = false,
    object? Result = null);

/// <param name="Key">Gehört zu welcher Seite, damit sie ihren Auftrag nach dem Zurückkehren wiederfindet.</param>
/// <param name="Run">
/// Die Arbeit. Läuft unabhängig vom Browser und darf deshalb nicht auf Felder der Seite zugreifen, nur auf vorher
/// festgehaltene Werte.
/// </param>
public sealed record JobRequest(string Key, string Title, JobLane Lane, Func<IProgress<int>, CancellationToken, Task<JobOutcome>> Run);

/// <summary>Ein Auftrag. Die Oberfläche liest nur, geändert wird er ausschließlich vom <see cref="JobService"/>.</summary>
public sealed class Job
{
    private readonly TaskCompletionSource _completion = new(TaskCreationOptions.RunContinuationsAsynchronously);

    internal Job(JobRequest request)
    {
        Request = request;
    }

    internal JobRequest Request { get; }
    internal CancellationTokenSource Cancellation { get; } = new();

    public string Key => Request.Key;
    public string Title => Request.Title;
    public JobLane Lane => Request.Lane;
    public DateTimeOffset CreatedAt { get; } = DateTimeOffset.Now;
    public JobState State { get; internal set; }

    /// <summary>Fortschritt in Prozent.</summary>
    public int Progress { get; internal set; }

    public JobOutcome? Outcome { get; internal set; }

    public bool IsFinished => State is not (JobState.Queued or JobState.Running or JobState.Cancelling);

    /// <summary>Endet mit dem Auftrag, auch bei Fehler oder Abbruch, und wirft nie.</summary>
    public Task Completion => _completion.Task;

    internal void SignalCompletion() => _completion.TrySetResult();
}
