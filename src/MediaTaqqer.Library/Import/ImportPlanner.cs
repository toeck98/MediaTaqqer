using MediaTaqqer.Core.FileSystem;
using MediaTaqqer.Core.Import;
using MediaTaqqer.Core.Media;
using MediaTaqqer.Core.Naming;
using MediaTaqqer.Core.Parsing;
using MediaTaqqer.Core.Quality;
using MediaTaqqer.Library.Catalog;
using MediaTaqqer.Library.MediaTools;
using MediaTaqqer.Library.Settings;

namespace MediaTaqqer.Library.Import;

/// <summary>
/// Der Bestand der Bibliothek, wie er beim Einlesen aussah. Solange nur an Entscheidungen gearbeitet wird, genügt derselbe
/// Stand für jeden neuen Plan.
/// </summary>
public sealed class LibrarySnapshot
{
    internal Dictionary<string, LibraryIndex> Indexes { get; } = [];
    internal Dictionary<string, string> Problems { get; } = [];
    internal Dictionary<string, MediaDetails?> Details { get; } = [];
}

/// <summary>Bestimmt für jede Datei den Zielpfad und was dort schon liegt. Ändert nichts.</summary>
public sealed class ImportPlanner(SettingsService settings, IFileAccessPolicy policy, MediaDetailsReader detailsReader, DiskSpace diskSpace, LibraryCatalog catalog)
{
    private static readonly string[] SubtitleFolders = ["subs", "sub", "subtitles", "untertitel"];

    /// <summary>Plant alle Dateien gemeinsam, denn zwei im Eingang können dieselbe Folge enthalten.</summary>
    public async Task<List<ImportPlanItem>> PlanAsync(
        IReadOnlyList<ImportSelection> selections, TransferMode mode, LibrarySnapshot snapshot, CancellationToken ct = default)
    {
        var current = await settings.GetSettingsAsync();
        return await Task.Run(async () =>
        {
            var videosPerFolder = selections.Where(s => !s.Item.IsClutter).CountBy(s => s.Item.File.DirectoryPath).ToDictionary();
            var plan = new List<ImportPlanItem>();
            foreach (var selection in selections)
            {
                ct.ThrowIfCancellationRequested();
                plan.Add(await PlanAsync(selection, mode, current, snapshot, videosPerFolder.GetValueOrDefault(selection.Item.File.DirectoryPath) == 1, ct));
            }

            return MarkDuplicates(plan);
        }, ct);
    }

    private async Task<ImportPlanItem> PlanAsync(
        ImportSelection selection, TransferMode mode, AppSettings current, LibrarySnapshot snapshot, bool isOnlyVideo, CancellationToken ct)
    {
        var item = selection.Item;
        var issues = item.Issues.ToList();
        if (item.IsClutter || !item.IsMatched) return new ImportPlanItem { Selection = selection, Issues = issues };

        var title = item.Candidate.Title!;
        var isMovie = title.Kind == MediaKind.Movie;
        if (item.Candidate.Episodes.Select(e => e.Season).Distinct().Count() > 1)
        {
            issues.Add(new ImportIssue(ImportLevel.Open, "Die Folgen gehören zu verschiedenen Staffeln."));
            return new ImportPlanItem { Selection = selection, Issues = issues };
        }

        var naming = new LibraryNaming(current.LibraryNaming, current.ReplaceUmlauts);
        var (folder, isNew, alternatives) = FindTitleFolder(selection, title, naming, current, snapshot, issues);
        if (folder == null) return new ImportPlanItem { Selection = selection, Issues = issues };

        var targetFolder = isMovie
            ? folder
            : LibraryIndex.FindSeasonFolder(folder, item.Candidate.Episodes[0].Season)
              ?? Path.Combine(folder, LibraryIndex.GetSeasonFolderLike(folder, item.Candidate.Episodes[0].Season)
                                      ?? naming.GetSeasonFolder(title, item.Candidate.Episodes[0].Season));

        var existing = await FindExistingAsync(targetFolder, item, snapshot, ct);
        var isAlreadyImported = existing.Any(e => e.SizeBytes == item.File.FileSizeBytes);
        var baseName = isMovie
            ? GetMovieBaseName(folder, item, selection.Choice, existing)
            : naming.GetEpisodeFile(title, item.Candidate.Episodes);
        var target = Path.Combine(targetFolder, baseName + item.File.Extension.ToLowerInvariant());

        CheckAccess(item.File, target, mode, issues);
        var ownEpisodes = item.Candidate.Episodes.Select(e => e.Number).ToList();
        var canReplace = existing.Count == 1 && existing[0].Episodes.All(ownEpisodes.Contains);
        var isUndecided = existing.Count > 0 && !isAlreadyImported && selection.Choice switch
        {
            ExistingFileChoice.Ask => true,
            ExistingFileChoice.AddVersion => !isMovie,
            ExistingFileChoice.Replace => !canReplace,
            _ => false
        };
        if (isUndecided)
        {
            issues.Add(new ImportIssue(ImportLevel.Check, DescribeExisting(existing, item, canReplace)));
        }

        return new ImportPlanItem
        {
            Selection = selection,
            Issues = issues,
            TargetPath = target,
            TitleFolder = folder,
            IsNewTitleFolder = isNew,
            FolderAlternatives = alternatives,
            Companions = FindSubtitles(item.File, target, isOnlyVideo),
            Existing = existing,
            IsAlreadyImported = isAlreadyImported,
            NeedsChoice = isUndecided,
            CanAddVersion = isMovie,
            CanReplace = canReplace
        };
    }

    private (string? Folder, bool IsNew, IReadOnlyList<string> Alternatives) FindTitleFolder(
        ImportSelection selection, TitleInfo title, LibraryNaming naming, AppSettings current, LibrarySnapshot snapshot, List<ImportIssue> issues)
    {
        var kindName = title.Kind == MediaKind.Movie ? "Filme" : "Serien";
        var libraries = current.Libraries.Where(l => l.Kind == title.Kind && !string.IsNullOrWhiteSpace(l.Path)).Select(l => l.Path).ToList();
        if (libraries.Count == 0)
        {
            issues.Add(new ImportIssue(ImportLevel.Blocked, $"Für {kindName} ist noch kein Zielordner eingestellt."));
            return (null, false, []);
        }

        var matches = new List<FolderMatch>();
        foreach (var library in libraries)
        {
            if (GetIndex(library, snapshot) is { } index)
            {
                if (index.Find(title) is { Path: not null } match) matches.Add(match);
            }
            else
            {
                // Ohne diesen Ordner ist unklar, ob es den Titel schon gibt
                issues.Add(new ImportIssue(ImportLevel.Blocked, snapshot.Problems[library]));
            }
        }

        // Das Verzeichnis kennt auch Ordner, die nach nichts klingen und von Hand zugeordnet wurden
        if (matches.Count == 0)
        {
            var known = catalog.FindTitles(title.Kind, title.TmdbId).Where(t => libraries.Any(l => PathText.IsEqualOrBelow(t.Path, PathText.Normalize(l))) && Path.Exists(t.Path)).ToList();
            matches.AddRange(known.Where(t => !t.IsLooseFile).Select(t => new FolderMatch(t.Path)));
            if (matches.Count == 0 && known.Count > 0)
            {
                issues.Add(new ImportIssue(ImportLevel.Check, $"Den Film gibt es schon als „{Path.GetFileName(known[0].Path)}“ ohne eigenen Ordner."));
            }
        }

        var folders = matches.SelectMany(m => m.Alternatives ?? [m.Path!]).ToList();
        if (selection.FolderPath is { } chosen && folders.Contains(chosen)) return (chosen, false, folders);

        if (matches.Count > 0)
        {
            if (matches[0].Issue is { } issue) issues.Add(issue);
            else if (matches.Count > 1) issues.Add(new ImportIssue(ImportLevel.Check, $"„{title.DisplayName}“ gibt es in mehreren Bibliotheken. Vorgeschlagen ist die erste."));
            return (matches[0].Path, false, folders.Count > 1 ? folders : []);
        }

        var target = selection.LibraryPath is { } wanted && libraries.Contains(wanted) ? wanted : libraries[0];
        return (Path.Combine(target, title.Kind == MediaKind.Movie ? naming.GetMovieFolder(title) : naming.GetShowFolder(title)), true, []);
    }

    private LibraryIndex? GetIndex(string library, LibrarySnapshot snapshot)
    {
        if (snapshot.Indexes.TryGetValue(library, out var index)) return index;
        if (snapshot.Problems.ContainsKey(library)) return null;

        try
        {
            return snapshot.Indexes[library] = LibraryIndex.Read(library, policy);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            snapshot.Problems[library] = ex is DirectoryNotFoundException
                ? $"Der Zielordner {policy.ToDisplayPath(library)} ist nicht erreichbar."
                : $"Der Zielordner {policy.ToDisplayPath(library)} ist nicht lesbar: {ex.Message}";
            return null;
        }
    }

    private async Task<List<ExistingFile>> FindExistingAsync(string folder, ImportItem item, LibrarySnapshot snapshot, CancellationToken ct)
    {
        var existing = new List<ExistingFile>();
        if (!Directory.Exists(folder)) return existing;

        var season = item.Candidate.Episodes.Count > 0 ? item.Candidate.Episodes[0].Season : (int?)null;
        foreach (var file in new DirectoryInfo(folder).EnumerateFiles().Where(f => FileService.IsVideo(f.Name)).OrderBy(f => f.Name, StringComparer.OrdinalIgnoreCase))
        {
            var name = MediaPathParser.Parse(file.Name, [Path.GetFileName(folder)]).Name;
            if (name.IsSample || name.IsExtra) continue;
            if (season == null && item.Name.DiscNumber != null && name.DiscNumber != null && name.DiscNumber != item.Name.DiscNumber) continue;
            if (season != null && ((name.Season ?? season) != season || !item.Candidate.Episodes.Any(e => name.Episodes.Contains(e.Number)))) continue;

            if (!snapshot.Details.TryGetValue(file.FullName, out var details))
            {
                snapshot.Details[file.FullName] = details = await detailsReader.ReadAsync(file.FullName, ct);
            }

            existing.Add(new ExistingFile(file.FullName, file.Length, details, season == null ? [] : name.Episodes));
        }

        return existing;
    }

    private static string GetMovieBaseName(string folder, ImportItem item, ExistingFileChoice choice, List<ExistingFile> existing)
    {
        var folderName = Path.GetFileName(folder);
        if (item.Name.DiscNumber is { } disc) return $"{LibraryNaming.GetMovieFile(folderName)}-cd{disc}";
        if (choice != ExistingFileChoice.AddVersion) return LibraryNaming.GetMovieFile(folderName);

        var label = LibraryNaming.GetVersionLabel(item.Name, item.Candidate.Details);
        var taken = existing.Select(e => Path.GetFileNameWithoutExtension(e.Path)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var name = LibraryNaming.GetMovieFile(folderName, label);
        for (var i = 2; taken.Contains(name); i++) name = LibraryNaming.GetMovieFile(folderName, $"{label} {i}");
        return name;
    }

    private string DescribeExisting(List<ExistingFile> existing, ImportItem item, bool canReplace)
    {
        var known = string.Join(", ", existing.Select(e => $"„{Path.GetFileName(e.Path)}“ ({Describe(e.Details, e.SizeBytes)})"));
        var text = $"Schon vorhanden: {known}. Neu: {Describe(item.Candidate.Details, item.File.FileSizeBytes)}.";
        if (existing.Count == 1 && existing[0].Details is { } old && item.Candidate.Details is { } details)
        {
            text += QualityRanking.Compare(details, item.File.FileSizeBytes, old, existing[0].SizeBytes, "de") switch
            {
                { Sign: > 0 } better => $" Die neue Datei ist besser ({better.Reason}).",
                { Sign: < 0 } worse => $" Die vorhandene Datei ist besser ({worse.Reason}).",
                _ => string.Empty
            };
        }

        return existing.Count == 1 && !canReplace ? $"{text} Die vorhandene Datei enthält noch weitere Folgen." : text;
    }

    private static string Describe(MediaDetails? details, long size) =>
        string.Join(", ", new[] { details?.Resolution is { } resolution ? $"{resolution}p" : null, details?.VideoCodec, FileSizeText.Format(size) }.Where(p => !string.IsNullOrEmpty(p)));

    private void CheckAccess(MediaFile file, string target, TransferMode mode, List<ImportIssue> issues)
    {
        if (policy.GetDenialReason(target, FileAccessKind.Write) is { } targetReason) issues.Add(new ImportIssue(ImportLevel.Blocked, $"Ziel: {targetReason}."));
        if (mode == TransferMode.Move && policy.GetDenialReason(file.FullPath, FileAccessKind.Write) is { } sourceReason)
        {
            issues.Add(new ImportIssue(ImportLevel.Blocked, $"Quelle: {sourceReason}. Verschieben ist nicht möglich, Kopieren schon."));
        }

        if (mode == TransferMode.Hardlink && !diskSpace.IsSameVolume(file.FullPath, target))
        {
            issues.Add(new ImportIssue(ImportLevel.Blocked, "Hardlinks gehen nur innerhalb eines Laufwerks bzw. einer Netzwerkfreigabe. Stelle den Eingangsordner auf Kopieren um."));
        }
    }

    /// <summary>
    /// Untertitel zum Video. NFO-Dateien und Bilder aus Downloads bleiben zurück, die legt Jellyfin selbst an. Liegt nur ein
    /// Video im Ordner, gehören auch anders benannte Untertitel und die im Unterordner „Subs“ dazu.
    /// </summary>
    private List<CompanionTransfer> FindSubtitles(MediaFile file, string target, bool isOnlyVideo)
    {
        var sources = file.CompanionFiles.Where(SidecarMatcher.IsSubtitle).ToList();
        if (isOnlyVideo && policy.GetDenialReason(file.DirectoryPath, FileAccessKind.Read) == null)
        {
            var folders = Directory.EnumerateDirectories(file.DirectoryPath).Where(d => SubtitleFolders.Contains(Path.GetFileName(d), StringComparer.OrdinalIgnoreCase));
            sources = folders.Prepend(file.DirectoryPath)
                .Where(d => policy.GetDenialReason(d, FileAccessKind.Read) == null)
                .SelectMany(Directory.EnumerateFiles)
                .Where(SidecarMatcher.IsSubtitle)
                .Union(sources)
                .ToList();
        }

        var sourceBase = Path.GetFileNameWithoutExtension(file.FileName);
        var targetBase = Path.Combine(Path.GetDirectoryName(target)!, Path.GetFileNameWithoutExtension(target));
        var taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var companions = new List<CompanionTransfer>();
        foreach (var source in sources.Order(StringComparer.OrdinalIgnoreCase))
        {
            var suffix = GetSubtitleSuffix(sourceBase, Path.GetFileName(source));
            var extension = Path.GetExtension(source).ToLowerInvariant();
            var path = $"{targetBase}{suffix}{extension}";
            for (var i = 2; !taken.Add(path); i++) path = $"{targetBase}.{i}{suffix}{extension}";
            companions.Add(new CompanionTransfer(source, path));
        }

        return companions;
    }

    /// <summary>Gehört der Name zum Video, bleibt sein Anhang („.de.forced“). Sonst bleibt nur übrig, was sicher erkannt ist.</summary>
    private static string GetSubtitleSuffix(string videoBaseName, string fileName)
    {
        if (SidecarMatcher.BelongsTo(videoBaseName, fileName)) return fileName[videoBaseName.Length..^Path.GetExtension(fileName).Length];

        // „2_German.srt“ wird gelesen wie „Video.2_German.srt“
        var subtitle = ExternalSubtitleParser.Parse("Video", $"Video.{fileName}");
        return (subtitle.Language == null ? string.Empty : $".{subtitle.Language}") + (subtitle.IsForced ? ".forced" : string.Empty);
    }

    /// <summary>Dieselbe Folge oder derselbe Zielname zweimal im Eingang: Dann muss jemand wählen.</summary>
    private static List<ImportPlanItem> MarkDuplicates(List<ImportPlanItem> plan)
    {
        var claims = plan
            .Where(p => p is { TargetPath: not null, IsAlreadyImported: false } && p.Selection.Choice != ExistingFileChoice.Skip)
            .SelectMany(p => GetClaims(p).Select(claim => (Claim: claim, Plan: p)))
            .GroupBy(c => c.Claim, c => c.Plan, StringComparer.OrdinalIgnoreCase)
            .Where(g => g.Count() > 1)
            .SelectMany(g => g.Select(p => (Plan: p, Others: g.Where(o => o != p).ToList())))
            .GroupBy(c => c.Plan, c => c.Others)
            .ToDictionary(g => g.Key, g => g.SelectMany(o => o).Distinct().ToList(), ReferenceEqualityComparer.Instance as IEqualityComparer<ImportPlanItem>);

        return plan.Select(p => !claims.TryGetValue(p, out var others)
            ? p
            : p with
            {
                IsDuplicate = true,
                Issues =
                [
                    .. p.Issues,
                    new ImportIssue(ImportLevel.Blocked, $"Liegt mehrfach im Eingang, auch als {string.Join(", ", others.Select(o => $"„{o.Item.File.FileName}“"))}. Überspringe, was nicht gebraucht wird.")
                ]
            }).ToList();
    }

    private static IEnumerable<string> GetClaims(ImportPlanItem plan)
    {
        var candidate = plan.Item.Candidate;
        return candidate.Title!.Kind == MediaKind.Movie
            ? [Path.ChangeExtension(plan.TargetPath!, null)]
            : candidate.Episodes.Select(e => $"{candidate.Title.TmdbId}/{e.Season}/{e.Number}");
    }
}
