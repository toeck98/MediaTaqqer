using MediaTaqqer.Core.FileSystem;
using MediaTaqqer.Core.Import;

namespace MediaTaqqer.Core.Placement;

/// <summary>
/// Verteilt neue Titel auf die Zielordner ihrer Kategorie. Eine reine Entscheidung ohne Dateizugriff: Gleiche Eingaben ergeben
/// immer dasselbe, bei Gleichstand zählt die Reihenfolge der Ordner. Ein Titel wird nie aufgeteilt.
/// </summary>
public static class PlacementPlanner
{
    /// <summary>Die Reserve gilt nur, wo es etwas zu verteilen gibt, also bei mehreren Zielordnern.</summary>
    public static StorageReserve GetReserve(int folders, StorageReserve reserve) => folders > 1 ? reserve : default;

    /// <summary>Wer zuerst seinen Platz bekommt: sicher Erkanntes, darin das Größte, dann nach Name.</summary>
    public static IEnumerable<PlacementRequest> Order(IEnumerable<PlacementRequest> requests) => requests
        .OrderByDescending(r => r.IsSure)
        .ThenByDescending(r => r.Files.Sum(f => f.Bytes))
        .ThenBy(r => r.DisplayName, StringComparer.OrdinalIgnoreCase)
        .ThenBy(r => r.TitleKey, StringComparer.Ordinal);

    /// <summary>Wählt für einen Titel den Zielordner und bucht dort seinen Platz.</summary>
    /// <returns>
    /// Passt er nirgends, ist es der Ordner, dem am wenigsten fehlt, mit einem Grund in <see cref="PlacementDecision.Issue"/>. Gebucht ist
    /// dann nichts.
    /// </returns>
    /// <exception cref="ArgumentException">Kein Zielordner war erreichbar.</exception>
    public static PlacementDecision Place(PlacementRequest request, SpaceBudget budget, StorageReserve reserve)
    {
        var targets = request.Targets.Where(t => t.IsAvailable).ToList();
        if (targets.Count == 0) throw new ArgumentException("Kein Zielordner ist erreichbar.", nameof(request));

        // Ohne beschreibbaren oder passenden Ordner bleibt es bei einem, die Gründe dafür nennt die Prüfung des Ziels
        targets = Prefer(targets, t => t.IsWritable);
        if (request.RequiredMount is { } mount) targets = Prefer(targets, t => IsSamePath(t.Volume.Mount, mount));

        var hasChoice = request.Targets.Count > 1;
        var wished = targets.Find(t => IsSamePath(t.Path, request.Wish));
        if (wished != null) targets = [wished];
        var applied = wished == null ? GetReserve(request.Targets.Count, reserve) : default;

        var fitting = targets.Where(t => budget.Fits(t.Volume, GetNeed(t), GetKeep(t))).ToList();
        if (fitting.Count > 0)
        {
            var known = fitting.Where(t => budget.GetRemaining(t.Volume) != null).ToList();
            var chosen = known.Count > 0 ? Select(known, budget.GetRemaining) : fitting[0];
            var reason = hasChoice ? Explain(chosen, fitting.Count, budget.GetRemaining(chosen.Volume)) : null;
            var issue = !hasChoice || wished != null ? null : Question(chosen, known.Count > 0);
            budget.Book(chosen.Volume, GetNeed(chosen));
            return new PlacementDecision(chosen, reason, issue);
        }

        var alone = targets.Where(t => budget.FitsAlone(t.Volume, GetNeed(t), GetKeep(t))).ToList();
        if (alone.Count > 0)
        {
            var chosen = Select(alone, v => v.FreeBytes);
            return new PlacementDecision(chosen, hasChoice ? Explain(chosen, alone.Count, chosen.Volume.FreeBytes) : null,
                new ImportIssue(ImportLevel.Check, $"Auf {chosen.Name} passt „{request.DisplayName}“ nur, wenn anderes liegen bleibt."));
        }

        var closest = targets.MinBy(t => GetShortfall(t))!;
        var missing = FileSizeText.Format(GetShortfall(closest));
        return new PlacementDecision(closest, null, new ImportIssue(ImportLevel.Blocked, targets.Count > 1
            ? $"„{request.DisplayName}“ passt auf keinen Zielordner. Am wenigsten fehlt auf {closest.Name}: {missing}."
            : $"Auf {closest.Name} fehlen {missing}."));

        long GetNeed(StorageTarget target) =>
            request.Files.Where(f => f.FreeOnMount == null || !IsSamePath(f.FreeOnMount, target.Volume.Mount)).Sum(f => f.Bytes);

        long GetKeep(StorageTarget target) => applied.GetBytes(target.Volume.TotalBytes);

        // Nur für Ordner, auf die es auch allein nicht passt, deren freier Platz also bekannt ist
        long GetShortfall(StorageTarget target) => GetNeed(target) + GetKeep(target) - target.Volume.FreeBytes!.Value;

        // MaxBy nimmt bei Gleichstand den ersten, also den weiter oben in der Liste
        StorageTarget Select(List<StorageTarget> candidates, Func<Volume, long?> free) => request.Strategy switch
        {
            PlacementStrategy.ListOrder => candidates[0],
            PlacementStrategy.MostFreePercent => candidates.MaxBy(t => (GetShare(t.Volume, free(t.Volume)), free(t.Volume)))!,
            _ => candidates.MaxBy(t => free(t.Volume))!
        };

        string Explain(StorageTarget chosen, int candidates, long? free)
        {
            if (wished != null) return "Von dir gewählt";

            var text = $"Neu auf {chosen.Name}";
            if (request.Strategy == PlacementStrategy.ListOrder) return $"{text}, der erste Zielordner mit genug Platz";
            if (candidates == 1) return $"{text}, nur dieser Zielordner kommt in Frage";
            if (free == null) return text;

            return request.Strategy == PlacementStrategy.MostFreePercent && GetShare(chosen.Volume, free) is >= 0 and var share
                ? $"{text}, dort ist anteilig am meisten frei ({share:P0})"
                : $"{text}, dort ist am meisten frei ({FileSizeText.Format(free.Value)})";
        }

        ImportIssue? Question(StorageTarget chosen, bool isFreeSpaceKnown)
        {
            if (!isFreeSpaceKnown) return new ImportIssue(ImportLevel.Check, $"Wie viel auf {chosen.Name} frei ist, ließ sich nicht ermitteln. Bitte prüfe das Ziel.");

            return request.Strategy == PlacementStrategy.Ask
                ? new ImportIssue(ImportLevel.Check, $"Wohin soll „{request.DisplayName}“? Vorgeschlagen ist {chosen.Name}.")
                : null;
        }
    }

    private static double GetShare(Volume volume, long? free) => free is { } bytes && volume.TotalBytes is > 0 and var total ? (double)bytes / total : -1;

    private static List<StorageTarget> Prefer(List<StorageTarget> targets, Func<StorageTarget, bool> condition) =>
        targets.Where(condition).ToList() is { Count: > 0 } preferred ? preferred : targets;

    private static bool IsSamePath(string first, string? second) => string.Equals(first, second, PathText.Comparison);
}
