using MediaTaqqer.Library.Updates;

namespace MediaTaqqer.Services.Jobs;

/// <summary>Wechselt die Version und startet MediaTaqqer neu.</summary>
public sealed class UpdateJobs(JobService jobs, ReleaseInstaller installer, IHostApplicationLifetime lifetime)
{
    public const string JobKey = "update";

    /// <summary>
    /// Damit beendet sich MediaTaqqer, wenn es neu gestartet werden will. Der Dienst drumherum muss darauf reagieren, siehe
    /// <c>docs/HOSTING.md</c>.
    /// </summary>
    public const int RestartExitCode = 75;

    /// <summary>Andere Aufträge würde der Neustart abbrechen.</summary>
    public bool IsBlocked => jobs.Jobs.Any(j => !j.IsFinished && j.Key != JobKey);

    /// <param name="release">Zum Herunterladen, falls die Version noch nicht bereitliegt.</param>
    public Job SwitchTo(Version version, AppRelease? release = null)
    {
        var job = jobs.Enqueue(new JobRequest(JobKey, $"Auf Version {version.ToString(3)} wechseln", JobLane.Background, async (progress, ct) =>
        {
            if (release != null) await installer.InstallAsync(release, progress, ct);
            await installer.ActivateAsync(version, ct);
            return new JobOutcome($"Version {version.ToString(3)} ist bereit. MediaTaqqer startet neu.");
        }));
        _ = RestartAfterAsync(job);
        return job;
    }

    private async Task RestartAfterAsync(Job job)
    {
        await job.Completion;
        if (job.State == JobState.Succeeded) Restart();
    }

    public void Restart()
    {
        Environment.ExitCode = RestartExitCode;
        lifetime.StopApplication();
    }
}
