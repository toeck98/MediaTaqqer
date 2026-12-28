using MediaTaqqer.Core.FileSystem;
using MediaTaqqer.Core.Import;
using MediaTaqqer.Core.Media;
using MediaTaqqer.Core.Naming;
using MediaTaqqer.Core.Parsing;
using MediaTaqqer.Library.History;
using MediaTaqqer.Library.Settings;

namespace MediaTaqqer.Library.Catalog;

public sealed record FolderRename(string From, string To);

/// <summary>Vorschau für einen Titel. Erst laufen die Dateien, dann die Staffelordner, zuletzt der Titelordner.</summary>
public sealed record TitleRenamePlan
{
    public required CatalogTitle Title { get; init; }
    public IReadOnlyList<RenameJob> Files { get; init; } = [];
    public IReadOnlyList<FolderRename> SeasonFolders { get; init; } = [];
    public FolderRename? TitleFolder { get; init; }

    /// <summary>Was liegen bleibt und warum.</summary>
    public IReadOnlyList<string> Problems { get; init; } = [];

    public int ChangeCount => Files.Count(f => f.Status == RenameStatus.Ok) + SeasonFolders.Count + (TitleFolder == null ? 0 : 1);
    public bool HasChanges => ChangeCount > 0;
}

public sealed record TitleRenameResult(int FileCount, int FolderCount, bool WasCancelled, IReadOnlyList<(string File, string Error)> Errors);

/// <summary>Bringt vorhandene Titel auf Wunsch in die Form der Namensvorlagen. Jeder Schritt steht im Verlauf.</summary>
public sealed class TitleRenamer(
    SettingsService settings,
    LibraryCatalog catalog,
    LibraryScanner scanner,
    RenameService renameService,
    FileOperations fileOperations,
    OperationHistory history)
{
    /// <summary>Berechnet die neuen Namen, ohne etwas zu ändern.</summary>
    public async Task<TitleRenamePlan> PlanAsync(CatalogEntry entry, CancellationToken ct = default)
    {
        if (!entry.Title.IsMatched) return new TitleRenamePlan { Title = entry.Title, Problems = ["Der Titel ist noch nicht sicher zugeordnet."] };

        var current = await settings.GetSettingsAsync();
        var category = current.GetCategories().FindByPath(entry.Title.Path, entry.Title.Kind);
        if (!entry.Title.IsInTitleLanguage(current, category))
        {
            return new TitleRenamePlan { Title = entry.Title, Problems = ["Die Titelsprache hat sich geändert. Lies die Bibliothek zuerst ein, sonst entstünden Namen in der alten Sprache."] };
        }

        var naming = current.CreateNaming(category);
        try
        {
            return await Task.Run(() => entry.Title.Kind == MediaKind.Movie ? PlanMovie(entry, naming) : PlanShow(entry, naming), ct);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new TitleRenamePlan { Title = entry.Title, Problems = [ex.Message] };
        }
    }

    /// <summary>Führt die Pläne aus und liest die Titel danach neu ein.</summary>
    public async Task<TitleRenameResult> ExecuteAsync(IReadOnlyList<TitleRenamePlan> plans, IProgress<int>? progress = null, CancellationToken ct = default)
    {
        var active = plans.Where(p => p.HasChanges).ToList();
        if (active.Count == 0) return new TitleRenameResult(0, 0, false, []);

        var (files, folders, done) = (0, 0, 0);
        var errors = new List<(string File, string Error)>();
        var touched = new List<(MediaKind Kind, string Path)>();
        using (var recording = history.Begin($"Umbenennen: {(active.Count <= 2 ? string.Join(", ", active.Select(p => p.Title.DisplayName)) : $"{active[0].Title.DisplayName} und {active.Count - 1} weitere")}"))
        {
            foreach (var plan in active)
            {
                if (ct.IsCancellationRequested) break;

                var result = await renameService.ExecuteRenamesAsync(plan.Files, null, ct, recording);
                files += result.SuccessCount;
                errors.AddRange(result.Errors);
                touched.Add((plan.Title.Kind, plan.Title.Path));

                // Ordner nur anfassen, wenn alle Dateien passen, sonst stimmen Ordner- und Dateiname nicht mehr überein
                if (result.Errors.Count == 0 && !result.WasCancelled)
                {
                    folders += await Task.Run(() => RenameFolders(plan, recording, errors, touched), CancellationToken.None);
                }

                progress?.Report(++done * 100 / active.Count);
            }
        }

        await scanner.ScanTitlesAsync(touched, CancellationToken.None);
        return new TitleRenameResult(files, folders, ct.IsCancellationRequested, errors);
    }

    private int RenameFolders(TitleRenamePlan plan, OperationRecording recording, List<(string, string)> errors, List<(MediaKind, string)> touched)
    {
        var count = 0;
        try
        {
            foreach (var folder in plan.SeasonFolders)
            {
                Move(folder, recording);
                count++;
            }

            // Ordner, aus denen alle Folgen in ihre Staffel gewandert sind
            foreach (var folder in plan.Files.Where(f => f.Status == RenameStatus.Done).Select(f => f.OriginalDirectory).Distinct())
            {
                if (folder != plan.Title.Path && PathText.IsEqualOrBelow(folder, plan.Title.Path)) fileOperations.DeleteDirectoryIfEmpty(folder, recording);
            }

            var newPath = plan.Title.Path;
            if (plan.TitleFolder is { } title)
            {
                Move(title, recording);
                count++;
                newPath = title.To;
            }
            else if (plan.Title.IsLooseFile)
            {
                newPath = plan.Files[0].TargetDirectory;
            }

            if (newPath != plan.Title.Path)
            {
                // Die Zuordnung zieht mit um, der neue Name muss nicht erst wieder erkannt werden
                catalog.ChangePath(plan.Title, newPath);
                touched.Add((plan.Title.Kind, newPath));
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            errors.Add((plan.Title.Path, ex.Message));
        }

        return count;
    }

    private void Move(FolderRename folder, OperationRecording recording)
    {
        if (FileOperations.IsCaseOnlyChange(folder.From, folder.To))
        {
            // Manche Dateisysteme halten beide Namen für denselben Ordner
            var parked = FileOperations.GetFreeTempPath(folder.From);
            fileOperations.MoveDirectory(folder.From, parked, recording);
            fileOperations.MoveDirectory(parked, folder.To, recording);
            return;
        }

        if (Path.Exists(folder.To)) throw new IOException($"„{Path.GetFileName(folder.To)}“ gibt es inzwischen schon.");
        fileOperations.MoveDirectory(folder.From, folder.To, recording);
    }

    private static TitleInfo ToInfo(CatalogTitle title) => new()
    {
        Kind = title.Kind,
        TmdbId = title.TmdbId!.Value,
        Title = title.Title,
        OriginalTitle = title.OriginalTitle,
        OriginalLanguage = title.OriginalLanguage,
        Year = title.Year,
        ImdbId = title.ImdbId,
        TvdbId = title.TvdbId
    };

    private static TitleRenamePlan PlanMovie(CatalogEntry entry, LibraryNaming naming)
    {
        var title = entry.Title;
        var problems = new List<string>();
        var parent = Path.GetDirectoryName(title.Path)!;
        var wanted = Path.Combine(parent, naming.GetMovieFolder(ToInfo(title)));
        FolderRename? folder = null;
        if (title.IsLooseFile)
        {
            if (Path.Exists(wanted)) return new TitleRenamePlan { Title = title, Problems = [$"Der Ordner „{Path.GetFileName(wanted)}“ gehört schon zu einem anderen Eintrag."] };
        }
        else
        {
            folder = GetFolderRename(title.Path, wanted, problems);
        }

        // Alle Dateien müssen mit dem Namen des Ordners beginnen, sonst hält Jellyfin sie für verschiedene Filme
        var folderName = Path.GetFileName(title.IsLooseFile || folder != null ? wanted : title.Path);
        var targetFolder = title.IsLooseFile ? wanted : title.Path;
        var hasVersions = entry.Files.Count(f => f.DiscNumber == null) > 1;
        var taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var jobs = new List<RenameJob>();
        foreach (var file in entry.Files)
        {
            string name;
            if (file.DiscNumber is { } disc)
            {
                name = $"{LibraryNaming.GetMovieFile(folderName)}-cd{disc}";
            }
            else
            {
                var label = hasVersions ? LibraryNaming.GetVersionLabel(ReleaseNameParser.Parse(file.FileName), file.Details) : null;
                name = LibraryNaming.GetMovieFile(folderName, label);
                for (var i = 2; !taken.Add(name); i++) name = LibraryNaming.GetMovieFile(folderName, $"{label} {i}");
            }

            // Dateien in Unterordnern gehören zu einem Aufbau, den jemand so wollte
            jobs.Add(CreateJob(file, title.IsLooseFile ? targetFolder : Path.GetDirectoryName(file.Path)!, name));
        }

        return Finish(title, jobs, [], folder, problems);
    }

    private static TitleRenamePlan PlanShow(CatalogEntry entry, LibraryNaming naming)
    {
        var title = entry.Title;
        var info = ToInfo(title);
        var problems = new List<string>();
        var known = entry.Episodes.ToDictionary(e => (e.Season, e.Number));
        var jobs = new List<RenameJob>();
        var seasonFolders = new List<FolderRename>();
        var targets = new Dictionary<int, string>();
        foreach (var file in entry.Files)
        {
            if (file.Season is not { } season || file.Episodes.Count == 0 || !file.Episodes.All(e => known.ContainsKey((season, e))))
            {
                problems.Add($"„{file.FileName}“ bleibt, wie sie ist: Die Folge ist bei TMDb nicht bekannt.");
                continue;
            }

            if (!targets.TryGetValue(season, out var target))
            {
                target = Path.Combine(title.Path, naming.GetSeasonFolder(info, season));
                if (LibraryIndex.FindSeasonFolder(title.Path, season) is { } existing && existing != title.Path)
                {
                    if (GetFolderRename(existing, target, problems) is { } rename) seasonFolders.Add(rename);
                    target = existing; // Die Dateien laufen vor dem Ordner
                }

                targets[season] = target;
            }

            var episodes = file.Episodes.Select(e => known[(season, e)]).Select(e => new EpisodeInfo(e.Season, e.Number, e.Title, AirDate: e.AirDate)).ToList();
            jobs.Add(CreateJob(file, target, naming.GetEpisodeFile(info, episodes)));
        }

        var folder = GetFolderRename(title.Path, Path.Combine(Path.GetDirectoryName(title.Path)!, naming.GetShowFolder(info)), problems);
        return Finish(title, jobs, seasonFolders, folder, problems);
    }

    private static FolderRename? GetFolderRename(string from, string to, List<string> problems)
    {
        if (from == to) return null;
        if (!Path.Exists(to) || FileOperations.IsCaseOnlyChange(from, to)) return new FolderRename(from, to);

        problems.Add($"„{Path.GetFileName(from)}“ behält seinen Namen, denn „{Path.GetFileName(to)}“ gibt es schon.");
        return null;
    }

    private static RenameJob CreateJob(CatalogFile file, string targetFolder, string baseName)
    {
        var folder = Path.GetDirectoryName(file.Path)!;
        var oldBase = Path.GetFileNameWithoutExtension(file.Path);
        var job = new RenameJob
        {
            SourceFile = new MediaFile { FullPath = file.Path, FileSizeBytes = file.SizeBytes },
            IsFilm = true,
            TargetDirectory = targetFolder,
            NewFileName = baseName + Path.GetExtension(file.Path)
        };
        job.CompanionRenames.AddRange(Directory.EnumerateFiles(folder)
            .Where(f => f != file.Path && SidecarMatcher.HasSidecarExtension(f) && SidecarMatcher.BelongsTo(oldBase, Path.GetFileName(f)))
            .Select(f => new CompanionRenameItem { OriginalPath = f, NewPath = Path.Combine(targetFolder, baseName + SidecarMatcher.GetSuffix(oldBase, Path.GetFileName(f))) }));
        job.Status = IsUnchanged(job) ? RenameStatus.Pending : RenameStatus.Ok;
        return job;
    }

    private static bool IsUnchanged(RenameJob job) => job.OriginalFullPath == job.NewFullPath && job.CompanionRenames.All(c => c.OriginalPath == c.NewPath);

    private static TitleRenamePlan Finish(CatalogTitle title, List<RenameJob> jobs, List<FolderRename> seasonFolders, FolderRename? folder, List<string> problems)
    {
        // Gleicher Name mit anderer Endung wäre keine Kollision, aber dieselbe Folge zweimal
        foreach (var same in jobs.GroupBy(j => Path.ChangeExtension(j.NewFullPath, null), StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1))
        {
            foreach (var job in same.Where(j => j.Status == RenameStatus.Ok))
            {
                job.Status = RenameStatus.Conflict;
                job.Message = "Diese Folge gibt es mehrfach.";
            }
        }

        RenameService.MarkConflicts(jobs);
        var conflicts = jobs.Where(j => j.Status == RenameStatus.Conflict).ToList();
        problems.AddRange(conflicts.Select(j => $"„{j.OriginalFileName}“ bleibt, wie sie ist: {j.Message}"));

        // Ein Film, dessen Datei nicht mitkann, behält auch seinen Ordner
        if (title.Kind == MediaKind.Movie && conflicts.Count > 0) folder = null;
        return new TitleRenamePlan { Title = title, Files = jobs, SeasonFolders = seasonFolders, TitleFolder = folder, Problems = problems };
    }
}
