using MediaTaqqer.Core.Matching;
using MediaTaqqer.Core.Media;

namespace MediaTaqqer.Core.Naming;

/// <summary>
/// Betrachtet einen Stapel von Umbenennungen als Ganzes: Konflikte werden gegen den Zustand NACH dem Stapel geprüft,
/// und die Ausführungsreihenfolge sorgt dafür, dass ein belegter Zielname vorher frei wird (E01 → E02, E02 → E03).
/// </summary>
internal static class RenameBatch
{
    private static readonly StringComparer PathComparer = StringComparer.OrdinalIgnoreCase;

    /// <summary>Alle Verschiebungen eines Jobs: zuerst das Video, dann die Begleitdateien.</summary>
    public static IEnumerable<(string Source, string Target)> MovesOf(RenameJob job)
    {
        yield return (job.OriginalFullPath, job.NewFullPath);
        foreach (var companion in job.CompanionRenames)
        {
            yield return (companion.OriginalPath, companion.NewPath);
        }
    }

    /// <summary>Setzt bei allen ausführbaren Jobs, die nicht gefahrlos laufen können, den Status auf Konflikt.</summary>
    public static void MarkConflicts(IReadOnlyList<RenameJob> jobs)
    {
        MarkSharedEpisodes(jobs);
        MarkSharedTargets(jobs);
        MarkOccupiedTargets(jobs);
    }

    /// <summary>
    /// Teilt die Jobs in Gruppen, die nacheinander laufen. Eine Gruppe mit mehreren Jobs ist ein Ring
    /// (E01 ↔ E02) und muss über Zwischennamen laufen.
    /// </summary>
    public static List<List<RenameJob>> OrderForExecution(IEnumerable<RenameJob> jobs)
    {
        var pending = jobs.ToList();
        var sources = pending.ToDictionary(
            job => job,
            job => MovesOf(job).Select(m => m.Source).ToHashSet(PathComparer));
        var groups = new List<List<RenameJob>>();

        while (pending.Count > 0)
        {
            var next = pending.FirstOrDefault(job =>
                !pending.Any(other => other != job && MovesOf(job).Any(m => sources[other].Contains(m.Target))));

            if (next != null)
            {
                pending.Remove(next);
                groups.Add([next]);
                continue;
            }

            // Kein Job hat ein freies Ziel: Der Rest hängt an mindestens einem Ring und wird gemeinsam ausgeführt.
            groups.Add(pending);
            break;
        }

        return groups;
    }

    private static void MarkSharedEpisodes(IReadOnlyList<RenameJob> jobs)
    {
        var byNumber = jobs
            .Where(j => j.TargetEpisode != null && !j.IsFilm)
            .SelectMany(j => EpisodeMatcher.NumbersOf(j.TargetEpisode!).Select(n => (Number: n, Job: j)))
            .GroupBy(x => x.Number)
            .Where(g => g.Count() > 1)
            .ToList();

        foreach (var group in byNumber)
        {
            // Eine bereits richtig benannte Datei bleibt unverändert, die übrigen dürfen ihr nicht in die Quere kommen.
            foreach (var (_, job) in group.Where(x => x.Job.Status == RenameStatus.Ok))
            {
                SetConflict(job, $"Folge {group.Key} ist mehreren Dateien zugeordnet. Bitte bei einer Datei lösen.");
            }
        }
    }

    private static void MarkSharedTargets(IReadOnlyList<RenameJob> jobs)
    {
        var shared = jobs
            .Where(j => j.Status == RenameStatus.Ok)
            .SelectMany(j => MovesOf(j).Select(m => (m.Target, Job: j)))
            .GroupBy(x => x.Target, PathComparer)
            .Where(g => g.Count() > 1)
            .ToList();

        foreach (var group in shared)
        {
            foreach (var (_, job) in group)
            {
                SetConflict(job, $"Mehrere Dateien würden den Namen '{Path.GetFileName(group.Key)}' erhalten.");
            }
        }
    }

    private static void MarkOccupiedTargets(IReadOnlyList<RenameJob> jobs)
    {
        // Fällt ein Job aus, bleibt seine Quelle liegen und kann den nächsten blockieren: bis zum Fixpunkt wiederholen.
        bool changed;
        do
        {
            changed = false;
            var executable = jobs.Where(j => j.Status == RenameStatus.Ok).ToList();
            var vacated = executable
                .SelectMany(MovesOf)
                .Where(m => !PathComparer.Equals(m.Source, m.Target))
                .Select(m => m.Source)
                .ToHashSet(PathComparer);

            foreach (var job in executable)
            {
                foreach (var (source, target) in MovesOf(job))
                {
                    if (PathComparer.Equals(source, target) || vacated.Contains(target) || !Exists(target)) continue;

                    SetConflict(job, $"'{Path.GetFileName(target)}' existiert bereits im Zielordner.");
                    changed = true;
                    break;
                }
            }
        } while (changed);
    }

    private static bool Exists(string path) => File.Exists(path) || Directory.Exists(path);

    private static void SetConflict(RenameJob job, string message)
    {
        job.Status = RenameStatus.Conflict;
        job.Message = message;
    }
}
