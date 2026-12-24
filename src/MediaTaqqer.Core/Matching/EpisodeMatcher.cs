using MediaTaqqer.Core.Media;
using MediaTaqqer.Core.Naming;

namespace MediaTaqqer.Core.Matching;

/// <summary>
/// Ordnet Dateien anhand der erkannten Staffel- und Folgennummer den Folgen zu.
/// Was nicht eindeutig ist, bleibt offen und nennt den Grund, statt eine Folge zu raten.
/// </summary>
public static class EpisodeMatcher
{
    /// <summary>
    /// Ordnet jede Datei über ihre erkannte Nummer zu. Die Reihenfolge der Dateien bleibt erhalten.
    /// </summary>
    /// <param name="files">Dateien in Anzeigereihenfolge.</param>
    /// <param name="episodes">Geladene Folgen einer Staffel.</param>
    /// <param name="seasonNumber">Staffel, zu der die geladenen Folgen gehören.</param>
    public static List<EpisodeAssignment> MatchByNumber(
        IEnumerable<MediaFile> files,
        IReadOnlyList<Episode> episodes,
        int seasonNumber)
    {
        return files.Select(file => Match(file, episodes, seasonNumber)).ToList();
    }

    /// <summary>
    /// Ordnet Dateien und Folgen der Reihe nach zu. Nur auf ausdrücklichen Wunsch des Benutzers verwenden,
    /// etwa wenn die Dateinamen keine Nummern enthalten.
    /// </summary>
    public static List<EpisodeAssignment> AssignInOrder(IReadOnlyList<MediaFile> files, IReadOnlyList<Episode> episodes)
    {
        return files
            .Select((file, index) => index < episodes.Count
                ? new EpisodeAssignment(file, episodes[index], IsManual: true)
                : new EpisodeAssignment(file, null, "Die Liste enthält keine weitere Folge."))
            .ToList();
    }

    /// <summary>Folgen, denen keine Datei zugeordnet ist.</summary>
    public static List<Episode> FindMissing(IEnumerable<Episode> episodes, IEnumerable<EpisodeAssignment> assignments)
    {
        var covered = assignments
            .Where(a => a.Episode != null)
            .SelectMany(a => NumbersOf(a.Episode!))
            .ToHashSet();

        return episodes.Where(e => !NumbersOf(e).All(covered.Contains)).ToList();
    }

    /// <summary>Alle Folgennummern, die ein Eintrag abdeckt (Doppelfolge: mehrere).</summary>
    public static IEnumerable<int> NumbersOf(Episode episode)
    {
        var last = episode.IsDoubleEpisode ? episode.SecondEpisodeNumber!.Value : episode.EpisodeNumber;
        return Enumerable.Range(episode.EpisodeNumber, last - episode.EpisodeNumber + 1);
    }

    private static EpisodeAssignment Match(MediaFile file, IReadOnlyList<Episode> episodes, int seasonNumber)
    {
        if (episodes.Count == 0)
        {
            return new EpisodeAssignment(file, null, "Noch keine Folgen geladen.");
        }

        var info = RenameService.ParseSceneFileName(file.FileName);
        if (info.Episode is not { } first)
        {
            return new EpisodeAssignment(file, null, "Keine Folgennummer im Dateinamen erkannt.");
        }

        if (info.Season is { } season && season != seasonNumber)
        {
            return new EpisodeAssignment(file, null,
                $"Die Datei gehört zu Staffel {season}, eingestellt ist Staffel {seasonNumber}.");
        }

        if (info.Season == null && seasonNumber != 1)
        {
            // „Folge 27“ kann durchlaufend gezählt sein und dann in jeder Staffel liegen
            return new EpisodeAssignment(file, null, $"Der Dateiname nennt Folge {first}, aber keine Staffel.");
        }

        var last = info.SecondEpisode ?? first;
        var covering = new List<Episode>();
        for (var number = first; number <= last; number++)
        {
            var candidates = episodes.Where(e => NumbersOf(e).Contains(number)).ToList();
            if (candidates.Count == 0)
            {
                return new EpisodeAssignment(file, null, $"Folge {number} steht nicht in der Liste.");
            }

            if (candidates.Count > 1)
            {
                return new EpisodeAssignment(file, null, $"Folge {number} steht mehrfach in der Liste.");
            }

            if (!covering.Contains(candidates[0]))
            {
                covering.Add(candidates[0]);
            }
        }

        if (covering.Count == 1)
        {
            // Zusammengefasste Doppelfolge in der Liste: Die Datei trägt üblicherweise die erste Nummer.
            // Nennt sie nur die zweite, liegt die Doppelfolge vermutlich doch in zwei Dateien vor.
            return covering[0].EpisodeNumber == first
                ? new EpisodeAssignment(file, covering[0])
                : new EpisodeAssignment(file, null,
                    $"Folge {first} ist in der Liste Teil der Doppelfolge {covering[0].FormattedEpisodeNumber()}.");
        }

        if (covering[0].EpisodeNumber != first || NumbersOf(covering[^1]).Last() != last)
        {
            return new EpisodeAssignment(file, null, "Die Doppelfolgen in Datei und Liste passen nicht zusammen.");
        }

        return new EpisodeAssignment(file, Combine(covering));
    }

    /// <summary>Fasst einzeln gelistete Folgen für eine Datei zusammen, die mehrere Folgen enthält.</summary>
    private static Episode Combine(IReadOnlyList<Episode> episodes) => new()
    {
        EpisodeNumber = episodes[0].EpisodeNumber,
        SecondEpisodeNumber = NumbersOf(episodes[^1]).Last(),
        SeasonNumber = episodes[0].SeasonNumber,
        Title = string.Join(" & ", episodes.Select(e => e.Title).Where(t => !string.IsNullOrWhiteSpace(t))),
        Source = episodes[0].Source
    };
}
