using MediaTaqqer.Core.FileSystem;
using MediaTaqqer.Core.Import;
using MediaTaqqer.Core.Placement;

namespace MediaTaqqer.Library.Import;

/// <summary>
/// Die Verteilung auf mehrere Platten: entschieden wird je Titel, gerechnet mit dem ganzen Stapel. Vorhandene Titel bleiben
/// zusammen und werden zuerst abgebucht, neue verteilt <see cref="PlacementPlanner"/> nach dem, was dann noch frei ist.
/// </summary>
public sealed partial class ImportPlanner
{
    /// <summary>
    /// Alle Zielordner in einem Zug, nur so fallen Freigaben desselben NAS als ein Speicher auf. Einmal je Stand, damit Ziele
    /// beim Bearbeiten nicht umspringen.
    /// </summary>
    private void MeasureVolumes(Context context)
    {
        var paths = context.Categories.GetFolders().Select(f => f.Path).Distinct().ToList();
        if (paths.TrueForAll(context.Snapshot.Volumes.ContainsKey)) return;

        foreach (var (path, volume) in paths.Zip(diskSpace.GetVolumes(paths))) context.Snapshot.Volumes[path] = volume;
    }

    private bool IsWritable(LibraryState library) => policy.GetDenialReason(Path.Combine(library.Path, "neu"), FileAccessKind.Write) == null;

    /// <summary>Bei einer verteilten Serie wird je Staffel entschieden, in welchen ihrer Ordner die Datei kommt.</summary>
    /// <param name="places">Alle Ordner der Serie in derselben Kategorie, in der Reihenfolge der Zielordner.</param>
    /// <returns>Der Ordner, warum er es ist, und eine Rückfrage, wenn es nicht eindeutig ist.</returns>
    private (string Folder, string Reason, ImportIssue? Question) ChooseSeasonFolder(
        TitleInfo title, IReadOnlyList<EpisodeInfo> episodes, List<(LibraryState Library, string Path)> places, LibrarySnapshot snapshot)
    {
        var season = episodes[0].Season;
        var found = places.Select(p => (p.Library, p.Path, Seasons: ReadSeasons(p.Path, snapshot))).ToList();
        var name = season == 0 ? "Specials" : $"Staffel {season}";

        var present = found.Where(f => f.Seasons.TryGetValue(season, out var numbers) && episodes.Any(e => numbers.Contains(e.Number))).ToList();
        if (present.Count > 0)
        {
            // Dort, wo sie liegt, damit „Ersetzen“ am selben Ort bleibt
            var best = Rank(present, season);
            return (best.Path, $"Die Folge liegt schon auf {Display(best.Library)}", null);
        }

        var withSeason = found.Where(f => f.Seasons.ContainsKey(season)).ToList();
        if (withSeason.Count > 0)
        {
            var best = Rank(withSeason, season);
            var question = withSeason.DistinctBy(f => f.Library).Count() == 1
                ? null
                : new ImportIssue(ImportLevel.Check, $"{name} von „{title.DisplayName}“ liegt auf mehreren Platten. Vorgeschlagen ist {Display(best.Library)}, dort sind die meisten Folgen.");
            return (best.Path, season == 0 ? $"Die Specials liegen auf {Display(best.Library)}" : $"{name} liegt auf {Display(best.Library)}", question);
        }

        // Eine neue Staffel kommt dorthin, wo die Serie zuletzt fortgesetzt wurde. Specials zählen dabei nicht
        var latest = found.Max(f => GetLatest(f.Seasons));
        var target = Rank(found.Where(f => GetLatest(f.Seasons) == latest).ToList(), latest);
        var text = $"{name} ist neu und „{title.DisplayName}“ liegt auf mehreren Platten. Vorgeschlagen ist {Display(target.Library)}";
        return (target.Path,
            latest > 0 ? $"Die neueste Staffel liegt auf {Display(target.Library)}" : $"Zur vorhandenen Serie auf {Display(target.Library)}",
            new ImportIssue(ImportLevel.Check, latest > 0 ? $"{text}, dort ging es zuletzt weiter." : $"{text}."));

        static int GetLatest(IReadOnlyDictionary<int, IReadOnlySet<int>> seasons) => seasons.Keys.DefaultIfEmpty(0).Max();

        // Mehr Folgen der Staffel, dann mehr freier Speicher, sonst die Reihenfolge der Zielordner
        (LibraryState Library, string Path, IReadOnlyDictionary<int, IReadOnlySet<int>> Seasons) Rank(
            List<(LibraryState Library, string Path, IReadOnlyDictionary<int, IReadOnlySet<int>> Seasons)> candidates, int of) => candidates
            .OrderByDescending(f => f.Seasons.TryGetValue(of, out var numbers) ? numbers.Count : 0)
            .ThenByDescending(f => snapshot.Volumes[f.Library.Path].FreeBytes)
            .First();
    }

    private static IReadOnlyDictionary<int, IReadOnlySet<int>> ReadSeasons(string folder, LibrarySnapshot snapshot)
    {
        if (!snapshot.Seasons.TryGetValue(folder, out var seasons)) snapshot.Seasons[folder] = seasons = LibraryIndex.ReadSeasons(folder);
        return seasons;
    }

    private string Display(LibraryState library) => policy.ToDisplayPath(library.Path);

    /// <summary>Plant mit dem Platz, der nach allen vorgesehenen Dateien übrig ist.</summary>
    private async Task DistributeAsync(List<Draft> drafts, List<ImportPlanItem> plan, Context context, CancellationToken ct)
    {
        // Was sich gegenseitig ausschließt, wird nicht ausgeführt und belegt also nichts
        var duplicates = MarkDuplicates(plan).Select(p => p.IsDuplicate).ToList();
        var budget = new SpaceBudget();
        BookExisting(drafts, plan, duplicates, budget, context);
        await PlaceNewAsync(drafts, plan, duplicates, budget, context, ct);
    }

    /// <summary>
    /// Ihr Ziel steht fest. Reicht der Platz nicht, gehen die Folgen der Reihe nach, solange sie passen, der Rest ist gesperrt.
    /// </summary>
    private void BookExisting(List<Draft> drafts, List<ImportPlanItem> plan, List<bool> duplicates, SpaceBudget budget, Context context)
    {
        var full = new Dictionary<string, List<int>>();
        var order = Enumerable.Range(0, plan.Count)
            .Where(i => drafts[i].Folder is { Choices.Count: 0 } && plan[i].CanExecute && !duplicates[i])
            .OrderBy(i => plan[i].Level)
            .ThenBy(i => plan[i].Item.Candidate.Title!.DisplayName, StringComparer.OrdinalIgnoreCase)
            .ThenBy(i => plan[i].Item.Candidate.Episodes.FirstOrDefault()?.Season)
            .ThenBy(i => plan[i].Item.Candidate.Episodes.FirstOrDefault()?.Number)
            .ThenBy(i => plan[i].Item.File.FullPath, StringComparer.Ordinal);

        foreach (var i in order)
        {
            var item = plan[i];
            if (IsFree(item, context.Mode)) continue;

            var volume = context.Snapshot.Volumes[item.TargetLibrary!];
            if (full.TryGetValue(item.TitleFolder!, out var rest) || !budget.Fits(volume, item.RequiredBytes))
            {
                if (rest == null) full[item.TitleFolder!] = rest = [];
                rest.Add(i);
                continue;
            }

            budget.Book(volume, item.RequiredBytes);

            // Neue Folgen dürfen die Reserve nutzen, genau dafür ist sie da
            var folders = context.Categories.FindById(item.CategoryId!)!.Folders.Count;
            var keep = PlacementPlanner.GetReserve(folders, context.Settings.Placement.ToReserve()).GetBytes(volume.TotalBytes);
            if (budget.GetRemaining(volume) is { } remaining && remaining < keep)
            {
                var note = $"Nutzt die Reserve, danach sind {FileSizeText.Format(remaining)} frei.";
                plan[i] = item with { PlacementReason = item.PlacementReason == null ? note : $"{item.PlacementReason}. {note}" };
            }
        }

        foreach (var indices in full.Values)
        {
            var library = plan[indices[0]].TargetLibrary!;
            var missing = budget.GetShortfall(context.Snapshot.Volumes[library], indices.Sum(i => plan[i].RequiredBytes));
            var message = $"Auf {policy.ToDisplayPath(library)} fehlen {FileSizeText.Format(missing)}.";
            var binned = GetRecycleBinBytes(library, context.Snapshot);
            if (binned >= missing) message += $" Im Papierkorb dort liegen {FileSizeText.Format(binned)}, ihn zu leeren schafft Platz.";

            foreach (var i in indices) plan[i] = plan[i] with { Issues = [.. plan[i].Issues, new ImportIssue(ImportLevel.Blocked, message)] };
        }
    }

    /// <summary>Verschieben innerhalb eines Laufwerks und Hardlinks belegen nichts.</summary>
    private bool IsFree(ImportPlanItem item, TransferMode mode) =>
        mode == TransferMode.Hardlink || (mode == TransferMode.Move && diskSpace.IsSameVolume(item.Item.File.FullPath, item.TargetPath!));

    private long GetRecycleBinBytes(string library, LibrarySnapshot snapshot)
    {
        if (snapshot.RecycleBinBytes.TryGetValue(library, out var bytes)) return bytes;

        try
        {
            bytes = recycleBin.GetBytesOn(library);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Nur ein Hinweis, ohne ihn geht es auch
            bytes = 0;
        }

        return snapshot.RecycleBinBytes[library] = bytes;
    }

    /// <summary>Verteilt neue Titel und baut ihre Zeilen für den gewählten Ordner.</summary>
    private async Task PlaceNewAsync(
        List<Draft> drafts, List<ImportPlanItem> plan, List<bool> duplicates, SpaceBudget budget, Context context, CancellationToken ct)
    {
        var groups = new Dictionary<string, (PlacementRequest Request, List<int> Files, List<int> Eligible)>();
        var titles = Enumerable.Range(0, plan.Count)
            .Where(i => drafts[i].Folder is { Choices.Count: > 0 })
            .GroupBy(i => (drafts[i].Named!.Kind, drafts[i].Named!.TmdbId, Category: drafts[i].Category!.Id));
        foreach (var title in titles)
        {
            // Wer einmal gewählt hat, hat für den ganzen Titel gewählt, auch für Folgen, die erst danach ankamen
            var firstWish = title.Select(GetWish).FirstOrDefault(w => w != null);
            foreach (var group in title.GroupBy(i => GetWish(i) ?? firstWish))
            {
                var files = group.ToList();
                var eligible = files.Where(i => IsEligible(drafts[i], duplicates[i], context.Mode)).ToList();
                var key = $"{title.Key.Kind}|{title.Key.TmdbId}|{title.Key.Category}|{group.Key}";
                groups[key] = (CreateRequest(key, drafts[files[0]], group.Key, plan, eligible, drafts, context), files, eligible);
            }
        }

        var reserve = context.Settings.Placement.ToReserve();
        foreach (var request in PlacementPlanner.Order(groups.Values.Select(g => g.Request)))
        {
            var (_, files, eligible) = groups[request.TitleKey];
            var decision = PlacementPlanner.Place(request, budget, reserve);
            foreach (var i in files)
            {
                var library = drafts[i].Folder!.Choices.First(l => l.Path == decision.Target.Path);
                var item = library == drafts[i].Folder!.Library ? plan[i] : await BuildAsync(drafts[i], library, context, ct);
                var issue = eligible.Contains(i) ? decision.Issue : null;
                plan[i] = item with
                {
                    PlacementReason = decision.Reason,
                    Issues = issue == null ? item.Issues : [.. item.Issues, issue]
                };
            }
        }

        string? GetWish(int i) => drafts[i].Folder!.Choices.FirstOrDefault(l => l.Index != null && l.Path == drafts[i].Selection.LibraryPath)?.Path;
    }

    /// <summary>Wird die Datei übertragen, sobald das Ziel steht und jemand die Hinweise bestätigt?</summary>
    private bool IsEligible(Draft draft, bool isDuplicate, TransferMode mode) =>
        !isDuplicate && draft.Selection.Choice != ExistingFileChoice.Skip && draft.Issues.All(i => i.Level <= ImportLevel.Check)
        && (mode != TransferMode.Move || policy.GetDenialReason(draft.Selection.Item.File.FullPath, FileAccessKind.Write) == null);

    private PlacementRequest CreateRequest(
        string key, Draft first, string? wish, List<ImportPlanItem> plan, List<int> eligible, List<Draft> drafts, Context context)
    {
        var targets = first.Folder!.Choices.Select(library => new StorageTarget(
            library.Path, Display(library), context.Snapshot.Volumes[library.Path], library.Index != null, library.Index != null && IsWritable(library))).ToList();
        var files = eligible.Select(i => new PlacementFile(
            plan[i].RequiredBytes, context.Mode == TransferMode.Copy ? null : diskSpace.GetMount(plan[i].Item.File.FullPath))).ToList();

        return new PlacementRequest(
            key, first.Named!.DisplayName, files, eligible.TrueForAll(i => drafts[i].Issues.Count == 0), first.Category!.Strategy, targets)
        {
            Wish = wish,
            RequiredMount = context.Mode == TransferMode.Hardlink ? diskSpace.GetMount(first.Selection.Item.File.FullPath) : null
        };
    }
}
