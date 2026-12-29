using MediaTaqqer.Core.FileSystem;
using MediaTaqqer.Core.Import;
using MediaTaqqer.Library.Catalog;
using MediaTaqqer.Library.MediaTools;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace MediaTaqqer.Library.Import;

/// <param name="Error">Warum das letzte Einsortieren dieser Datei gescheitert ist.</param>
public sealed record InboxRow(ImportPlanItem Plan, bool IsSelected, string? Error)
{
    public string Path => Plan.Item.File.FullPath;
}

/// <summary>
/// Der eingelesene Eingang mit allen Entscheidungen. Er lebt unabhängig von der Seite, damit nach einem Seitenwechsel oder
/// im zweiten Browserfenster nichts verloren ist.
/// </summary>
public sealed class InboxSession(
    ImportAnalyzer analyzer,
    ImportPlanner planner,
    ImportExecutor executor,
    LibraryCatalog catalog,
    LibraryScanner scanner,
    DiskSpace? diskSpace = null,
    ILogger<InboxSession>? logger = null)
{
    private readonly SemaphoreSlim _lock = new(1, 1);

    /// <summary>Von Hand gesetzte oder entfernte Haken, sonst gilt der Vorschlag.</summary>
    private readonly Dictionary<string, bool> _checked = [];
    private readonly Dictionary<string, string> _errors = [];
    private List<ImportSelection> _selections = [];
    private List<ImportPlanItem> _plan = [];
    private LibrarySnapshot _snapshot = new();

    public event Action? OnChanged;

    /// <summary>Der Eingang mit den Einstellungen, die beim Einlesen galten.</summary>
    public InboxSettings? Inbox { get; private set; }
    public DateTimeOffset? ReadAt { get; private set; }
    public IReadOnlyList<InboxRow> Rows { get; private set; } = [];
    public IReadOnlyList<ScanProblem> Problems { get; private set; } = [];

    /// <summary>Gemessene Laufwerke je Zielordner aus dem letzten Einlesen.</summary>
    public IReadOnlyDictionary<string, Volume> Volumes => _snapshot.Volumes;

    /// <summary>Verschieben auf demselben Laufwerk und Hardlinks belegen keinen neuen Speicher.</summary>
    public bool IsFreeMove(ImportPlanItem item)
    {
        if (Inbox == null || item.TargetPath == null) return false;
        if (Inbox.Mode == TransferMode.Hardlink) return true;
        return Inbox.Mode == TransferMode.Move && diskSpace != null && diskSpace.IsSameVolume(item.Item.File.FullPath, item.TargetPath);
    }

    /// <summary>Liest den Ordner neu ein. Bei Fehler oder Abbruch bleibt der bisherige Stand.</summary>
    public async Task ReadAsync(InboxSettings inbox, IProgress<int>? progress = null, CancellationToken ct = default)
    {
        await _lock.WaitAsync(ct);
        try
        {
            var settings = inbox.Clone();
            var percent = progress == null ? null : new PercentProgress(progress);
            var (items, problems) = await analyzer.AnalyzeAsync(settings.Path, percent, ct);
            var selections = items.Select(i => new ImportSelection(i)).ToList();
            var snapshot = new LibrarySnapshot();
            var plan = await planner.PlanAsync(selections, settings, snapshot, ct);

            (Inbox, ReadAt, Problems) = (settings, DateTimeOffset.Now, problems);
            (_selections, _snapshot, _plan) = (selections, snapshot, plan);
            _checked.Clear();
            _errors.Clear();
            Publish();
        }
        finally
        {
            _lock.Release();
        }
    }

    /// <summary>
    /// Nimmt neu angekommene Dateien und Ordner in die Liste auf. Alles Übrige bleibt, samt allem, was von Hand entschieden wurde.
    /// </summary>
    /// <returns>Pfade der Dateien, die vorher nicht in der Liste standen.</returns>
    public async Task<IReadOnlySet<string>> AddAsync(InboxSettings inbox, IReadOnlyCollection<string> entries, IProgress<int>? progress = null, CancellationToken ct = default)
    {
        await _lock.WaitAsync(ct);
        try
        {
            var settings = inbox.Clone();
            var percent = progress == null ? null : new PercentProgress(progress);
            var (items, problems) = await analyzer.AnalyzeAsync(settings.Path, percent, ct, entries);

            var known = _selections.Where(s => File.Exists(s.Item.File.FullPath)).ToDictionary(s => s.Item.File.FullPath);
            var added = items.Select(i => i.File.FullPath).Where(p => !known.ContainsKey(p)).ToHashSet();
            foreach (var item in items)
            {
                var isDecided = known.TryGetValue(item.File.FullPath, out var old) && old.Item.File.FileSizeBytes == item.File.FileSizeBytes && old.IsDecided;
                if (!isDecided) known[item.File.FullPath] = new ImportSelection(item);
            }

            var snapshot = new LibrarySnapshot();
            var plan = await planner.PlanAsync(known.Values.ToList(), settings, snapshot, ct);
            UncheckChanged(plan);
            (Inbox, ReadAt, Problems) = (settings, DateTimeOffset.Now, problems);
            (_selections, _snapshot, _plan) = ([.. known.Values], snapshot, plan);
            Publish();
            return added;
        }
        finally
        {
            _lock.Release();
        }
    }

    private sealed class PercentProgress(IProgress<int> progress) : IProgress<(int Done, int Total, string FileName)>
    {
        public void Report((int Done, int Total, string FileName) value) => progress.Report(value.Total == 0 ? 100 : value.Done * 100 / value.Total);
    }

    public void SetChecked(IEnumerable<string> paths, bool isChecked)
    {
        foreach (var path in paths) _checked[path] = isChecked;
        Publish();
    }

    /// <summary>Entscheidet für Dateien, was mit dem schon Vorhandenen geschieht.</summary>
    public Task SetChoiceAsync(IReadOnlyCollection<string> paths, ExistingFileChoice choice, CancellationToken ct = default) =>
        ChangeAsync(paths, s => Task.FromResult(s with { Choice = choice }), ct);

    /// <summary>Legt fest, wohin ein Titel kommt: in einen vorhandenen Ordner oder in eine Kategorie und auf Wunsch in einen ihrer Zielordner.</summary>
    public Task SetFolderAsync(IReadOnlyCollection<string> paths, string? folderPath, string? libraryPath, string? categoryId = null, CancellationToken ct = default) =>
        ChangeAsync(paths, s => Task.FromResult(s with { FolderPath = folderPath, LibraryPath = libraryPath, CategoryId = categoryId }), ct);

    /// <summary>Ordnet Dateien einem anderen Titel zu.</summary>
    /// <param name="categoryId">Kategorie für den Titel, ohne Angabe schlägt MediaTaqqer sie vor.</param>
    /// <exception cref="Online.TmdbException">TMDb ist nicht erreichbar.</exception>
    public Task AssignAsync(IReadOnlyCollection<string> paths, ManualChoice choice, string? categoryId = null, CancellationToken ct = default) =>
        ChangeAsync(paths, async s => new ImportSelection(await analyzer.ApplyChoiceAsync(s.Item, choice, ct), CategoryId: categoryId), ct);

    private async Task ChangeAsync(IReadOnlyCollection<string> paths, Func<ImportSelection, Task<ImportSelection>> change, CancellationToken ct)
    {
        await _lock.WaitAsync(ct);
        try
        {
            var selections = new List<ImportSelection>();
            foreach (var selection in _selections)
            {
                selections.Add(paths.Contains(selection.Item.File.FullPath) ? await change(selection) : selection);
            }

            await PlanAgainAsync(selections, ct);
            // Der alte Haken galt einem anderen Vorschlag
            foreach (var path in paths)
            {
                _checked.Remove(path);
                _errors.Remove(path);
            }

            Publish();
        }
        finally
        {
            _lock.Release();
        }
    }

    /// <summary>Plant nach Entscheidungen neu. Der Bestand wird nur dann neu gelesen, wenn sich inzwischen die Kategorien geändert haben.</summary>
    /// <returns>Dateien, die dadurch ihren Haken verloren haben.</returns>
    private async Task<List<ImportPlanItem>> PlanAgainAsync(List<ImportSelection> selections, CancellationToken ct)
    {
        var isOutdated = await planner.IsOutdatedAsync(_snapshot);
        var snapshot = isOutdated ? new LibrarySnapshot() : _snapshot;
        var plan = await planner.PlanAsync(selections, Inbox!, snapshot, ct);
        // Auch ohne neuen Stand: Weil der ganze Stapel zählt, kann eine Entscheidung andere Titel verschieben
        var changed = UncheckChanged(plan);
        (_selections, _snapshot, _plan) = (selections, snapshot, plan);
        return changed;
    }

    /// <summary>Ein Haken gilt dem Ziel, das dabei zu sehen war. Führt der neue Plan woandershin, muss jemand noch einmal hinsehen.</summary>
    private List<ImportPlanItem> UncheckChanged(List<ImportPlanItem> plan)
    {
        var selected = Rows.Where(r => r.IsSelected).ToDictionary(r => r.Path, r => r.Plan);
        var changed = plan
            .Where(p => selected.TryGetValue(p.Item.File.FullPath, out var old) && (p.TargetPath != old.TargetPath || p.Level > old.Level || !p.CanExecute))
            .ToList();
        foreach (var item in changed) _checked[item.Item.File.FullPath] = false;
        return changed;
    }

    /// <summary>Sortiert die angehakten Dateien ein. Was gelungen ist, verschwindet aus der Liste.</summary>
    public Task<List<ImportFileResult>> ExecuteAsync(IProgress<int>? progress = null, CancellationToken ct = default) => ExecuteAsync(r => r.IsSelected, progress, ct);

    /// <summary>Sortiert ohne Rückfrage ein, was ohne jeden Zweifel erkannt wurde. Wo schon jemand eingegriffen hat, entscheidet weiter dieser Mensch.</summary>
    /// <param name="paths">Nur diese Dateien.</param>
    public Task<List<ImportFileResult>> ExecuteSureAsync(IReadOnlySet<string> paths, IProgress<int>? progress = null, CancellationToken ct = default) => ExecuteAsync(
        r => paths.Contains(r.Path) && r.IsSelected && r.Plan is { IsPreselected: true, Selection.IsDecided: false }, progress, ct);

    private async Task<List<ImportFileResult>> ExecuteAsync(Func<InboxRow, bool> filter, IProgress<int>? progress, CancellationToken ct)
    {
        await _lock.WaitAsync(ct);
        try
        {
            if (Inbox == null) return [];

            // Zwischen Ansehen und Einsortieren können sich die Kategorien geändert haben
            var requested = Rows.Where(filter).Select(r => r.Path).ToHashSet();
            var changed = new List<ImportPlanItem>();
            if (await planner.IsOutdatedAsync(_snapshot))
            {
                changed = await PlanAgainAsync(_selections.Where(s => File.Exists(s.Item.File.FullPath)).ToList(), ct);
                Publish();
            }

            var results = await executor.ExecuteAsync(Rows.Where(filter).Select(r => r.Plan).ToList(), Inbox, progress, ct);
            foreach (var path in results.Select(r => r.Plan.Item.File.FullPath)) _checked.Remove(path);
            results.AddRange(changed
                .Where(p => requested.Contains(p.Item.File.FullPath))
                .Select(p => new ImportFileResult(p, ImportOutcome.Failed, "Die Kategorien haben sich geändert. Bitte prüfe das Ziel noch einmal.")));
            foreach (var result in results)
            {
                var path = result.Plan.Item.File.FullPath;
                if (result.Error == null) _errors.Remove(path);
                else _errors[path] = result.Error;
            }

            // Beim Aufräumen können auch Beispielvideos verschwunden sein
            var done = results.Where(r => r.Outcome == ImportOutcome.Success).Select(r => r.Plan.Item.File.FullPath).ToHashSet();
            _selections = _selections.Where(s => !done.Contains(s.Item.File.FullPath) && File.Exists(s.Item.File.FullPath)).ToList();
            _snapshot = new LibrarySnapshot();
            _plan = await planner.PlanAsync(_selections, Inbox, _snapshot, CancellationToken.None);
            // Was liegen blieb, wurde mit neu gemessenem Platz geplant
            UncheckChanged(_plan);
            Publish();
            await UpdateCatalogAsync(results);
            return results;
        }
        finally
        {
            _lock.Release();
        }
    }

    /// <summary>Trägt die neuen Dateien ein. Wurde die Bibliothek noch nie eingelesen, bliebe das Verzeichnis lückenhaft.</summary>
    private async Task UpdateCatalogAsync(List<ImportFileResult> results)
    {
        var titles = results.Where(r => r.Outcome == ImportOutcome.Success)
            .Select(r => (r.Plan.Item.Candidate.Title!.Kind, r.Plan.TitleFolder!))
            .Distinct()
            .ToList();
        if (titles.Count == 0 || catalog.GetTitles().Count == 0) return;

        try
        {
            await scanner.ScanTitlesAsync(titles);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ExternalToolException)
        {
            // Die Dateien sind einsortiert, das nächste Einlesen holt es nach
            (logger ?? NullLogger<InboxSession>.Instance).LogWarning(ex, "Das Verzeichnis der Bibliothek ließ sich nicht aktualisieren");
        }
    }

    private void Publish()
    {
        Rows = _plan
            .Select(p => new InboxRow(
                p,
                p.CanExecute && _checked.GetValueOrDefault(p.Item.File.FullPath, p.IsPreselected),
                _errors.GetValueOrDefault(p.Item.File.FullPath)))
            .OrderBy(r => r.Plan.Item.IsClutter)
            .ThenBy(r => r.Plan.Item.Candidate.Title?.Title ?? r.Plan.Item.Name.Title, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(r => r.Plan.Item.Candidate.Episodes.FirstOrDefault()?.Season ?? r.Plan.Item.Name.Season)
            .ThenBy(r => r.Plan.Item.Candidate.Episodes.FirstOrDefault()?.Number ?? r.Plan.Item.Name.Episodes.FirstOrDefault())
            .ThenBy(r => r.Path, StringComparer.OrdinalIgnoreCase)
            .ToList();
        OnChanged?.Invoke();
    }
}
