using MediaTaqqer.Core.FileSystem;
using MediaTaqqer.Core.Import;
using MediaTaqqer.Core.Parsing;
using MediaTaqqer.Library.History;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace MediaTaqqer.Library.Import;

public enum ImportOutcome
{
    Success,
    Failed,
    Cancelled
}

public sealed record ImportFileResult(ImportPlanItem Plan, ImportOutcome Outcome, string? Error = null);

/// <summary>
/// Führt einen Plan aus. Jede Datei gelingt ganz oder gar nicht, ein Fehler hält die übrigen nicht auf. Ausgeführt wird, was
/// angezeigt wurde: Auf eine andere Platte weicht nichts von selbst aus.
/// </summary>
public sealed class ImportExecutor(
    FileOperations fileOperations,
    FileTransfer transfer,
    RecycleBin recycleBin,
    DiskSpace diskSpace,
    OperationHistory history,
    IFileAccessPolicy policy,
    ILogger<ImportExecutor>? logger = null)
{
    private readonly ILogger _logger = logger ?? NullLogger<ImportExecutor>.Instance;

    /// <summary>So lange darf ein anderer Zielordner zum Antworten brauchen.</summary>
    public TimeSpan FolderTimeout { get; init; } = TimeSpan.FromSeconds(15);

    /// <param name="progress">Prozent, nach Bytes gerechnet.</param>
    public async Task<List<ImportFileResult>> ExecuteAsync(
        IReadOnlyList<ImportPlanItem> plan, InboxSettings inbox, IProgress<int>? progress = null, CancellationToken ct = default)
    {
        var items = plan.Where(p => p.CanExecute).ToList();
        if (items.Count == 0) return [];

        var results = new List<ImportFileResult>();
        var totalBytes = Math.Max(1, items.Sum(p => p.Item.File.FileSizeBytes));
        long doneBytes = 0;
        using var recording = history.Begin($"Einsortieren: {Describe(items)}");
        foreach (var item in items)
        {
            if (ct.IsCancellationRequested)
            {
                results.Add(new ImportFileResult(item, ImportOutcome.Cancelled));
                continue;
            }

            var before = doneBytes;
            results.Add(await ImportAsync(item, inbox.Mode, recording, new ByteProgress(b => progress?.Report((int)((before + b) * 100 / totalBytes))), ct));
            doneBytes += item.Item.File.FileSizeBytes;
            progress?.Report((int)(doneBytes * 100 / totalBytes));
        }

        if (inbox.Mode == TransferMode.Move) await Task.Run(() => CleanUp(results, inbox, recording), CancellationToken.None);
        return results;
    }

    private static string Describe(List<ImportPlanItem> items)
    {
        var titles = items.Select(i => i.Item.Candidate.Title!.DisplayName).Distinct().ToList();
        return titles.Count <= 2 ? string.Join(", ", titles) : $"{titles[0]} und {titles.Count - 1} weitere";
    }

    private async Task<ImportFileResult> ImportAsync(ImportPlanItem plan, TransferMode mode, OperationRecording recording, IProgress<long> progress, CancellationToken ct)
    {
        // Erledigte Schritte, um sie bei einem Fehler in umgekehrter Reihenfolge zurückzunehmen
        var undo = new Stack<(long ChangeId, Func<Task> Revert)>();
        var createdDirectories = new List<string>();
        try
        {
            EnsureUnchanged(plan);
            EnsureTargetIsMounted(plan);
            await EnsureNoSecondTitleFolderAsync(plan, ct);
            // Vor jeder Datei neu, denn in der anderen Spur kann gerade ein Remux dieselbe Platte füllen
            await Task.Run(() => EnsureSpace(plan, mode), CancellationToken.None);
            await Task.Run(() => fileOperations.CreateDirectoryTracked(Path.GetDirectoryName(plan.TargetPath!)!, createdDirectories, recording), CancellationToken.None);

            var source = plan.Item.File.FullPath;
            var target = plan.TargetPath!;
            if (plan.Selection.Choice == ExistingFileChoice.Replace)
            {
                // Die neue Datei liegt vollständig daneben, bevor die alte weicht
                var parked = FileTransfer.GetFreePartPath(target);
                await TransferAsync(source, parked, progress);
                foreach (var old in plan.Existing) await Task.Run(() => DiscardExisting(old.Path), CancellationToken.None);
                await Task.Run(() => Move(parked, target), CancellationToken.None);
            }
            else
            {
                await TransferAsync(source, target, progress);
            }

            foreach (var companion in plan.Companions.Where(c => File.Exists(c.Source))) await TransferAsync(companion.Source, companion.Target, null);
            return new ImportFileResult(plan, ImportOutcome.Success);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or OperationCanceledException)
        {
            var problem = await RollBackAsync(undo, createdDirectories, recording);
            if (ex is OperationCanceledException) return new ImportFileResult(plan, ImportOutcome.Cancelled, problem);

            _logger.LogWarning(ex, "{File} ließ sich nicht einsortieren", plan.Item.File.FileName);
            return new ImportFileResult(plan, ImportOutcome.Failed, problem == null ? ex.Message : $"{ex.Message} {problem}");
        }

        async Task TransferAsync(string from, string to, IProgress<long>? bytes)
        {
            var id = await Task.Run(() => transfer.TransferAsync(from, to, mode, recording, bytes, ct), CancellationToken.None);
            undo.Push((id, () => transfer.RevertAsync(from, to, mode)));
        }

        void Move(string from, string to)
        {
            var id = fileOperations.MoveFile(from, to, recording);
            undo.Push((id, () => Task.Run(() => fileOperations.MoveFile(to, from))));
        }

        void DiscardExisting(string path)
        {
            // Alte Untertitel passen selten zur neuen Fassung
            var baseName = Path.GetFileNameWithoutExtension(path);
            var companions = Directory.EnumerateFiles(Path.GetDirectoryName(path)!)
                .Where(f => SidecarMatcher.HasSidecarExtension(f) && SidecarMatcher.BelongsTo(baseName, Path.GetFileName(f)))
                .ToList();
            foreach (var file in companions.Prepend(path))
            {
                var id = 0L;
                var binned = recycleBin.Discard(file, new CapturingJournal(recording, i => id = i));
                undo.Push((id, () => Task.Run(() => fileOperations.MoveFile(binned, file))));
            }
        }
    }

    private static void EnsureUnchanged(ImportPlanItem plan)
    {
        var file = plan.Item.File;
        var now = new FileInfo(file.FullPath);
        if (!now.Exists) throw new FileNotFoundException("Die Datei ist nicht mehr vorhanden.");

        // Bei Verknüpfungen stammen Größe und Zeit vom Ziel
        var content = now.ResolveLinkTarget(returnFinalTarget: true) as FileInfo ?? now;
        if (content.Length != file.FileSizeBytes || content.LastWriteTime != file.LastWriteTime)
        {
            throw new IOException("Die Datei hat sich seit der Prüfung geändert. Bitte den Eingang neu einlesen.");
        }

        if (plan.Existing.FirstOrDefault(e => !File.Exists(e.Path)) is { } missing)
        {
            throw new IOException($"„{Path.GetFileName(missing.Path)}“ gibt es in der Bibliothek nicht mehr. Bitte den Eingang neu einlesen.");
        }
    }

    /// <summary>
    /// Zwischen Einlesen und Einsortieren können Stunden liegen. Ist das Laufwerk inzwischen ausgehängt, entstünden die
    /// fehlenden Ordner sonst unter dem leeren Einhängepunkt auf der Systemplatte.
    /// </summary>
    private static void EnsureTargetIsMounted(ImportPlanItem plan)
    {
        if (!plan.IsNewTitleFolder)
        {
            if (!Directory.Exists(plan.TitleFolder)) throw new IOException($"Der Ordner „{Path.GetFileName(plan.TitleFolder)}“ ist nicht mehr da. Ist das Laufwerk eingehängt? Bitte den Eingang neu einlesen.");
            return;
        }

        if (!Directory.Exists(plan.TargetLibrary)) throw new IOException("Der Zielordner ist nicht mehr erreichbar. Ist das Laufwerk eingehängt?");
        if (!plan.IsTargetLibraryEmpty && LibraryIndex.IsEmptyLibrary(plan.TargetLibrary)) throw new IOException("Der Zielordner ist plötzlich leer, vermutlich fehlt das Laufwerk. Bitte den Eingang neu einlesen.");
    }

    /// <summary>
    /// Seit neue Titel verteilt werden, kann ein zweiter Eingang oder ein älterer Plan denselben Titel auf einer anderen Platte
    /// angelegt haben. Dann darf kein zweiter Ordner entstehen.
    /// </summary>
    private async Task EnsureNoSecondTitleFolderAsync(ImportPlanItem plan, CancellationToken ct)
    {
        // Steht der Ordner schon, etwa durch die Folge davor, ist er der, der angezeigt wurde
        if (!plan.IsNewTitleFolder || plan.SearchTitle is not { } title || Directory.Exists(plan.TitleFolder)) return;

        foreach (var library in plan.SiblingLibraries)
        {
            FolderMatch match;
            try
            {
                match = await Task.Run(() => LibraryIndex.Read(library, policy).Find(title), ct).WaitAsync(FolderTimeout, ct);
            }
            catch (Exception ex) when (ex is DirectoryNotFoundException or UnauthorizedAccessException or TimeoutException)
            {
                // Fehlt ein Laufwerk, hat es der Plan schon berücksichtigt
                _logger.LogInformation(ex, "{Library} ließ sich nicht nach dem Titel durchsuchen", library);
                continue;
            }

            if (match.Path != null) throw new IOException($"„{title.DisplayName}“ liegt inzwischen auf {policy.ToDisplayPath(library)}. Bitte neu einlesen.");
        }
    }

    private void EnsureSpace(ImportPlanItem plan, TransferMode mode)
    {
        if (mode == TransferMode.Hardlink) return;

        var transfers = plan.Companions.Where(c => File.Exists(c.Source))
            .Select(c => new PlannedTransfer(c.Source, c.Target, new FileInfo(c.Source).Length))
            .Prepend(new PlannedTransfer(plan.Item.File.FullPath, plan.TargetPath!, plan.Item.File.FileSizeBytes));
        if (diskSpace.GetProblem(transfers, alwaysCopies: mode == TransferMode.Copy) is { } problem) throw new IOException(problem);
    }

    /// <returns>Hinweis, wenn etwas nicht zurückging. Es steht dann noch im Verlauf.</returns>
    private async Task<string?> RollBackAsync(Stack<(long ChangeId, Func<Task> Revert)> undo, List<string> createdDirectories, OperationRecording recording)
    {
        string? problem = null;
        while (undo.TryPop(out var step))
        {
            try
            {
                recording.Reopen(step.ChangeId);
                await step.Revert();
                recording.Discard(step.ChangeId);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                recording.Complete(step.ChangeId);
                _logger.LogWarning(ex, "Ein Schritt ließ sich nicht zurücknehmen");
                problem = "Nicht alles ließ sich zurücknehmen, Einzelheiten stehen im Verlauf.";
            }
        }

        foreach (var directory in createdDirectories.AsEnumerable().Reverse()) TryDeleteIfEmpty(directory, null);
        return problem;
    }

    /// <summary>
    /// Räumt die Ordner auf, aus denen gerade verschoben wurde. Andere Videos, Untertitel und laufende Downloads halten das auf,
    /// der Eingangsordner selbst bleibt immer unberührt.
    /// </summary>
    private void CleanUp(List<ImportFileResult> results, InboxSettings inbox, OperationRecording recording)
    {
        var inboxPath = PathOf(inbox.Path);
        var folders = results.Where(r => r.Outcome == ImportOutcome.Success)
            .SelectMany(r => r.Plan.Companions.Select(c => c.Source).Prepend(r.Plan.Item.File.FullPath))
            .Select(f => PathOf(Path.GetDirectoryName(f)!))
            .Distinct()
            .OrderByDescending(f => f.Length);

        foreach (var folder in folders)
        {
            if (!IsBelow(folder, inboxPath) || !Directory.Exists(folder)) continue;

            try
            {
                if (inbox.DiscardLeftovers) DiscardLeftovers(folder, recording);
                foreach (var directory in Directory.EnumerateDirectories(folder, "*", OwnFiles).OrderByDescending(d => d.Length).ToList()) TryDeleteIfEmpty(directory, recording);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Aufräumen ist Kür, die Dateien sind einsortiert
                _logger.LogInformation(ex, "{Folder} ließ sich nicht aufräumen", folder);
            }

            for (var current = folder; IsBelow(current, inboxPath) && TryDeleteIfEmpty(current, recording); current = Path.GetDirectoryName(current)!)
            {
            }
        }
    }

    /// <summary>Verknüpfungen nicht folgen: Was dahinter liegt, gehört nicht zum Download.</summary>
    private static readonly EnumerationOptions OwnFiles = new() { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint };

    private void DiscardLeftovers(string folder, OperationRecording recording)
    {
        var files = Directory.EnumerateFiles(folder, "*", OwnFiles).ToList();
        if (files.Any(f => IsWorthKeeping(f, folder))) return;
        foreach (var file in files) recycleBin.Discard(file, recording);
    }

    private static bool IsWorthKeeping(string path, string folder)
    {
        if (SidecarMatcher.IsSubtitle(path) || UnfinishedFileRule.IsUnfinished(path)) return true;
        if (!FileService.IsVideo(path)) return false;

        var folders = Path.GetRelativePath(folder, Path.GetDirectoryName(path)!).Split(Path.DirectorySeparatorChar).Where(f => f != ".").Reverse();
        var name = MediaPathParser.Parse(Path.GetFileName(path), folders).Name;
        return !name.IsSample;
    }

    private bool TryDeleteIfEmpty(string directory, OperationRecording? recording)
    {
        try
        {
            return fileOperations.DeleteDirectoryIfEmpty(directory, recording);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.LogInformation(ex, "Ordner {Folder} ließ sich nicht entfernen", directory);
            return false;
        }
    }

    private static string PathOf(string path) => Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));

    private static bool IsBelow(string path, string parent) =>
        path.Length > parent.Length && path.StartsWith(parent + Path.DirectorySeparatorChar, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
}
