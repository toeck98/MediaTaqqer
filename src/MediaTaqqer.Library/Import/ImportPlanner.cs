using MediaTaqqer.Core.FileSystem;
using MediaTaqqer.Core.Import;
using MediaTaqqer.Core.Matching;
using MediaTaqqer.Core.Media;
using MediaTaqqer.Core.Naming;
using MediaTaqqer.Core.Parsing;
using MediaTaqqer.Core.Quality;
using MediaTaqqer.Library.Catalog;
using MediaTaqqer.Library.MediaTools;
using MediaTaqqer.Library.Online;
using MediaTaqqer.Library.Settings;

namespace MediaTaqqer.Library.Import;

/// <summary>
/// Der Bestand der Bibliothek, wie er beim Einlesen aussah. Solange nur an Entscheidungen gearbeitet wird, genügt derselbe
/// Stand für jeden neuen Plan.
/// </summary>
public sealed class LibrarySnapshot
{
    internal Dictionary<string, LibraryState> Libraries { get; } = [];
    internal Dictionary<string, MediaDetails?> Details { get; } = [];

    /// <summary>Titel und Folgen in der Sprache einer Kategorie, damit erneutes Planen nicht erneut fragt.</summary>
    internal Dictionary<(MediaKind Kind, int TmdbId, string Language), string> LocalTitles { get; } = [];
    internal Dictionary<(int ShowId, int Season, string Language), IReadOnlyList<EpisodeInfo>> LocalSeasons { get; } = [];

    /// <summary>Kategorien, nach denen zuletzt geplant wurde, soweit sie das Ziel bestimmen.</summary>
    internal string? CategoryStamp { get; set; }

    /// <summary>Der Eingang, für den zuletzt geplant wurde.</summary>
    internal InboxSettings? Inbox { get; set; }
}

/// <summary>Ein Zielordner, wie er beim Einlesen aussah.</summary>
/// <param name="Index"><c>null</c>, wenn er gerade nicht verlässlich lesbar ist.</param>
/// <param name="Problem">Warum <paramref name="Index"/> fehlt.</param>
/// <param name="KnownTitles">Was laut Verzeichnis dort liegt.</param>
internal sealed record LibraryState(string Path, LibraryIndex? Index, string? Problem, IReadOnlyList<CatalogTitle> KnownTitles)
{
    public bool Contains(string path) => PathText.IsEqualOrBelow(PathText.Normalize(path), PathText.Normalize(Path));
}

/// <summary>Bestimmt für jede Datei den Zielpfad und was dort schon liegt. Ändert nichts.</summary>
public sealed class ImportPlanner(
    SettingsService settings,
    IFileAccessPolicy policy,
    MediaDetailsReader detailsReader,
    DiskSpace diskSpace,
    LibraryCatalog catalog,
    TitleMatcher titleMatcher,
    EpisodeResolver episodeResolver)
{
    private static readonly string[] SubtitleFolders = ["subs", "sub", "subtitles", "untertitel"];

    /// <summary>Wo der Titel hinkommt.</summary>
    /// <param name="Path">Sein vorhandener Ordner, <c>null</c>, wenn einer anzulegen ist.</param>
    /// <param name="Alternatives">Alle vorhandenen Ordner des Titels, wenn es mehrere sind.</param>
    /// <param name="OnOtherDisks">Ordner desselben Titels in anderen Bibliotheken.</param>
    /// <param name="Reason">Warum die Kategorie, falls das nicht offensichtlich ist.</param>
    private sealed record TitleFolder(
        string? Path, LibraryState Library, IReadOnlyList<string> Alternatives, IReadOnlyList<string> OnOtherDisks, string? Reason = null);

    /// <summary>So lange darf ein Zielordner zum Antworten brauchen. Ein weggebrochenes Netzlaufwerk blockiert sonst endlos.</summary>
    public TimeSpan FolderTimeout { get; init; } = TimeSpan.FromSeconds(15);

    /// <summary>Plant alle Dateien gemeinsam, denn zwei im Eingang können dieselbe Folge enthalten.</summary>
    /// <param name="inbox">Eingang der Dateien. Wie übertragen wird, gilt wie übergeben, seine feste Kategorie wie zuletzt gespeichert.</param>
    public async Task<List<ImportPlanItem>> PlanAsync(
        IReadOnlyList<ImportSelection> selections, InboxSettings inbox, LibrarySnapshot snapshot, CancellationToken ct = default)
    {
        var current = await settings.GetSettingsAsync();
        var categories = current.GetCategories();
        var fixedId = GetFixedCategoryId(current, inbox);
        snapshot.Inbox = inbox;
        snapshot.CategoryStamp = GetStamp(categories, fixedId);
        return await Task.Run(async () =>
        {
            var videosPerFolder = selections.Where(s => !s.Item.IsClutter).CountBy(s => s.Item.File.DirectoryPath).ToDictionary();
            var plan = new List<ImportPlanItem>();
            foreach (var selection in selections)
            {
                ct.ThrowIfCancellationRequested();
                var isOnlyVideo = videosPerFolder.GetValueOrDefault(selection.Item.File.DirectoryPath) == 1;
                plan.Add(await PlanAsync(selection, inbox.Mode, fixedId, current, categories, snapshot, isOnlyVideo, ct));
            }

            return MarkDuplicates(plan);
        }, ct);
    }

    /// <summary>Haben sich seit dem letzten Plan Kategorien so geändert, dass Dateien woanders hinkämen?</summary>
    public async Task<bool> IsOutdatedAsync(LibrarySnapshot snapshot)
    {
        if (snapshot.CategoryStamp == null) return false;

        var current = await settings.GetSettingsAsync();
        return snapshot.CategoryStamp != GetStamp(current.GetCategories(), GetFixedCategoryId(current, snapshot.Inbox!));
    }

    private static string? GetFixedCategoryId(AppSettings current, InboxSettings inbox) =>
        (current.Inboxes.Find(i => i.Path == inbox.Path) ?? inbox).CategoryId is { Length: > 0 } id ? id : null;

    /// <summary>Name, Symbol und Profil fehlen darin, sie ändern kein Ziel.</summary>
    private static string GetStamp(CategorySet categories, string? fixedId) => string.Join('\n', categories.Categories
        .Select(c => $"{c.Id}|{c.Kind}|{c.IsDefault}|{c.Naming}|{c.TitleLanguage}|{c.Rules}|{string.Join('|', c.Folders.Select(f => f.Path))}")
        .Prepend(fixedId));

    private async Task<ImportPlanItem> PlanAsync(
        ImportSelection selection, TransferMode mode, string? fixedId, AppSettings current, CategorySet categories, LibrarySnapshot snapshot, bool isOnlyVideo,
        CancellationToken ct)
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

        var inboxCategory = fixedId == null ? null : categories.FindById(fixedId);
        if (fixedId != null && inboxCategory == null && selection is { CategoryId: null, FolderPath: null, LibraryPath: null })
        {
            issues.Add(new ImportIssue(ImportLevel.Check, "Die feste Kategorie dieses Eingangs gibt es nicht mehr. Bitte prüfe das Ziel."));
        }

        TitleFolder? titleFolder;
        LibraryCategory? category;
        var named = title;
        var episodes = item.Candidate.Episodes;
        try
        {
            var searched = title;
            TmdbException? searchFailure = null;
            try
            {
                searched = await AddLocalTitlesAsync(title, categories, snapshot, ct);
            }
            catch (TmdbException ex)
            {
                searchFailure = ex;
            }

            titleFolder = await FindTitleFolderAsync(selection, searched, inboxCategory, categories, snapshot, issues, ct);
            if (titleFolder == null) return new ImportPlanItem { Selection = selection, Issues = issues };

            // Ein neuer Ordner könnte einen doppeln, der nur unter dem unbekannten Titel zu finden wäre. Ein vorhandener ist sicher
            if (searchFailure != null && titleFolder.Path == null) throw searchFailure;

            // Es gelten Vorlagen und Sprache der Kategorie, in deren Ordner der Titel liegt oder kommt
            category = categories.FindByPath(titleFolder.Library.Path, title.Kind);
            if (GetOtherLanguage(category, title) is { } language)
            {
                named = title with { Title = await GetLocalTitleAsync(title, language, snapshot, ct) };
                if (!isMovie) episodes = await GetLocalEpisodesAsync(title.TmdbId, episodes, language, snapshot, ct);
                issues.AddRange(episodes.Where(e => !e.HasTitle && item.Candidate.Episodes.Any(o => o.Number == e.Number && o.HasTitle))
                    .Select(e => new ImportIssue(ImportLevel.Check, $"Folge {e.Number} hat bei TMDb in der Sprache von „{category!.Name}“ noch keinen Titel.")));
            }
        }
        catch (TmdbException ex)
        {
            // Lieber gar nicht einsortieren als unter einem Namen in der falschen Sprache
            issues.Add(new ImportIssue(ImportLevel.Blocked, $"Der Titel ließ sich nicht in der Sprache der Kategorie laden: {ex.Message}"));
            return new ImportPlanItem { Selection = selection, Issues = issues };
        }

        var naming = current.CreateNaming(category);
        var folder = titleFolder.Path ?? Path.Combine(titleFolder.Library.Path, isMovie ? naming.GetMovieFolder(named) : naming.GetShowFolder(named));
        var targetFolder = isMovie
            ? folder
            : LibraryIndex.FindSeasonFolder(folder, item.Candidate.Episodes[0].Season)
              ?? Path.Combine(folder, LibraryIndex.GetSeasonFolderLike(folder, item.Candidate.Episodes[0].Season)
                                      ?? naming.GetSeasonFolder(named, item.Candidate.Episodes[0].Season));

        var existing = await FindExistingAsync(targetFolder, item, snapshot, ct);
        if (!isMovie)
        {
            // Bei einer verteilten Serie kann die Folge auf einer anderen Platte liegen
            foreach (var other in titleFolder.OnOtherDisks)
            {
                if (LibraryIndex.FindSeasonFolder(other, item.Candidate.Episodes[0].Season) is { } season) existing.AddRange(await FindExistingAsync(season, item, snapshot, ct));
            }
        }

        var isAlreadyImported = existing.Any(e => e.SizeBytes == item.File.FileSizeBytes);
        var baseName = isMovie
            ? GetMovieBaseName(folder, item, selection.Choice, existing)
            : naming.GetEpisodeFile(named, episodes);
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
            issues.Add(new ImportIssue(ImportLevel.Check, DescribeExisting(existing, targetFolder, item, canReplace)));
        }

        return new ImportPlanItem
        {
            Selection = selection,
            Issues = issues,
            TargetPath = target,
            TitleFolder = folder,
            IsNewTitleFolder = titleFolder.Path == null,
            TargetLibrary = titleFolder.Library.Path,
            CategoryId = category?.Id,
            CategoryReason = titleFolder.Reason,
            IsTargetLibraryEmpty = titleFolder.Library.Index!.IsEmpty,
            FolderAlternatives = titleFolder.Alternatives,
            Companions = FindSubtitles(item.File, target, isOnlyVideo),
            Existing = existing,
            IsAlreadyImported = isAlreadyImported,
            NeedsChoice = isUndecided,
            CanAddVersion = isMovie,
            CanReplace = canReplace
        };
    }

    /// <summary>Die Sprache der Kategorie, wenn sie eine eigene hat und der Titel nicht schon in ihr vorliegt.</summary>
    private static string? GetOtherLanguage(LibraryCategory? category, TitleInfo title) =>
        !string.IsNullOrWhiteSpace(category?.TitleLanguage) && !category.TitleLanguage.Equals(title.Language, StringComparison.OrdinalIgnoreCase)
            ? category.TitleLanguage
            : null;

    /// <summary>
    /// Vorhandene Ordner können in der Sprache ihrer Kategorie benannt sein. Damit sie gefunden werden, zählt der Titel auch in
    /// diesen Sprachen. Ohne eigene Sprachen fragt das nichts an.
    /// </summary>
    private async Task<TitleInfo> AddLocalTitlesAsync(TitleInfo title, CategorySet categories, LibrarySnapshot snapshot, CancellationToken ct)
    {
        var languages = categories.GetUsable(title.Kind).Select(c => GetOtherLanguage(c, title)).OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (languages.Count == 0) return title;

        var titles = title.OtherTitles.ToList();
        foreach (var language in languages) titles.Add(await GetLocalTitleAsync(title, language, snapshot, ct));
        return title with { OtherTitles = titles };
    }

    private async Task<string> GetLocalTitleAsync(TitleInfo title, string language, LibrarySnapshot snapshot, CancellationToken ct)
    {
        var key = (title.Kind, title.TmdbId, language);
        if (!snapshot.LocalTitles.TryGetValue(key, out var local))
        {
            snapshot.LocalTitles[key] = local = (await titleMatcher.GetTitleAsync(title.Kind, title.TmdbId, ct, language)).Title;
        }

        return local;
    }

    /// <summary>Dieselben Folgen mit ihren Titeln in einer anderen Sprache. Alle gehören zu einer Staffel.</summary>
    private async Task<IReadOnlyList<EpisodeInfo>> GetLocalEpisodesAsync(
        int showId, IReadOnlyList<EpisodeInfo> episodes, string language, LibrarySnapshot snapshot, CancellationToken ct)
    {
        var key = (showId, episodes[0].Season, language);
        if (!snapshot.LocalSeasons.TryGetValue(key, out var season))
        {
            snapshot.LocalSeasons[key] = season = await episodeResolver.GetSeasonAsync(showId, episodes[0].Season, ct, language);
        }

        return episodes.Select(e => season.FirstOrDefault(s => s.Number == e.Number) ?? e).ToList();
    }

    /// <returns><c>null</c>, wenn es gerade kein Ziel gibt. Der Grund steht dann in <paramref name="issues"/>.</returns>
    private async Task<TitleFolder?> FindTitleFolderAsync(
        ImportSelection selection, TitleInfo title, LibraryCategory? inboxCategory, CategorySet categories, LibrarySnapshot snapshot, List<ImportIssue> issues,
        CancellationToken ct)
    {
        var kindName = title.Kind == MediaKind.Movie ? "Filme" : "Serien";
        var paths = categories.GetFolders(title.Kind).Select(f => f.Path).Distinct().ToList();
        if (paths.Count == 0)
        {
            issues.Add(new ImportIssue(ImportLevel.Blocked, $"Für {kindName} ist noch kein Zielordner eingestellt."));
            return null;
        }

        var libraries = await GetLibrariesAsync(paths, title.Kind, snapshot, ct);
        var available = libraries.Where(l => l.Index != null).ToList();

        // Was von Hand gewählt wurde, wird nicht stillschweigend durch etwas anderes ersetzt
        if ((selection.FolderPath ?? selection.LibraryPath) is { } wish && libraries.Find(l => l.Index == null && l.Contains(wish)) is { } missing)
        {
            issues.Add(new ImportIssue(ImportLevel.Blocked, missing.Problem!));
            return null;
        }

        var matches = new List<(LibraryState Library, FolderMatch Match)>();
        foreach (var library in available)
        {
            if (library.Index!.Find(title) is { Path: not null } match) matches.Add((library, match));
        }

        // Das Verzeichnis kennt auch Ordner, die nach nichts klingen und von Hand zugeordnet wurden
        var known = catalog.FindTitles(title.Kind, title.TmdbId)
            .Select(t => (Title: t, Library: available.Where(l => l.Contains(t.Path)).MaxBy(l => l.Path.Length)))
            .Where(t => t.Library != null && matches.All(m => m.Library != t.Library) && Path.Exists(t.Title.Path))
            .ToList();
        var isFound = matches.Count > 0 || known.Count > 0;
        matches.AddRange(known.Where(t => !t.Title.IsLooseFile).Select(t => (t.Library!, new FolderMatch(t.Title.Path))));
        if (matches.Count == 0 && known.Count > 0)
        {
            issues.Add(new ImportIssue(ImportLevel.Check, $"Den Film gibt es schon als „{Path.GetFileName(known[0].Title.Path)}“ ohne eigenen Ordner."));
        }

        var wanted = GetChosenCategory(selection, title.Kind, categories);
        // Durch eine Wahl von Hand oder die feste Kategorie steht schon fest, wohin ein neuer Titel kommt
        var destination = wanted ?? categories.GetUsable(title.Kind).Find(c => c == inboxCategory);
        CheckLibraries(title, libraries, isFound, l => destination == null || GetCategory(l) == destination, issues);
        if (available.Count == 0) return null;

        var folders = matches.SelectMany(m => m.Match.Alternatives ?? [m.Match.Path!]).ToList();
        if (selection.FolderPath is { } chosen && folders.Contains(chosen)) return CreateExisting(chosen, folders);

        // Vorhandene Titel bleiben, wo sie sind, außer jemand hat ausdrücklich eine andere Kategorie gewählt
        // Liegt der Titel mehrfach vor, ist der Ordner in der festen Kategorie des Eingangs der bessere Vorschlag
        var candidates = wanted == null
            ? matches.OrderByDescending(m => GetCategory(m.Library) == inboxCategory).ToList()
            : matches.Where(m => GetCategory(m.Library) == wanted).ToList();
        if (candidates.Count > 0)
        {
            if (candidates[0].Match.Issue is { } issue) issues.Add(issue);
            else if (candidates.Count > 1) issues.Add(new ImportIssue(ImportLevel.Check, DescribeSeveralPlaces(candidates.ConvertAll(m => GetCategory(m.Library).Name))));
            if (wanted == null && CategorySelector.CheckInbox(title, GetCategory(candidates[0].Library), inboxCategory) is { } conflict) issues.Add(conflict);
            return CreateExisting(candidates[0].Match.Path!, folders.Count > 1 ? folders : []);
        }

        if (matches.Count > 0)
        {
            issues.Add(new ImportIssue(
                ImportLevel.Check, $"„{title.DisplayName}“ liegt schon in „{GetCategory(matches[0].Library).Name}“. In „{wanted!.Name}“ entsteht ein zweiter Ordner."));
        }

        var choice = CategorySelector.Select(categories, title, wanted, known.Count > 0 ? GetCategory(known[0].Library!) : null, inboxCategory)!;
        if (choice.Issue is { } question) issues.Add(question);
        var target = GetFolderForNewTitle(selection, available.Where(l => GetCategory(l) == choice.Category).ToList());
        if (target == null)
        {
            issues.Add(new ImportIssue(ImportLevel.Blocked, $"„{title.DisplayName}“ käme nach „{choice.Category.Name}“, dort ist gerade kein Zielordner erreichbar."));
            return null;
        }

        return new TitleFolder(null, target, [], folders, choice.Reason);

        LibraryCategory GetCategory(LibraryState library) => categories.FindByPath(library.Path, title.Kind)!;

        string DescribeSeveralPlaces(List<string> names) => names.Distinct().ToList() is { Count: > 1 } different
            ? $"„{title.DisplayName}“ gibt es in {string.Join(" und ", different.Select(n => $"„{n}“"))}. Vorgeschlagen ist „{names[0]}“."
            : $"„{title.DisplayName}“ gibt es in mehreren Ordnern von „{names[0]}“. Vorgeschlagen ist der erste.";

        TitleFolder CreateExisting(string path, IReadOnlyList<string> alternatives)
        {
            var library = matches.First(m => (m.Match.Alternatives ?? [m.Match.Path!]).Contains(path)).Library;
            // Mehrere passende Ordner in derselben Bibliothek sind eine unklare Benennung, keine verteilte Serie
            var others = matches.Where(m => m.Library != library).SelectMany(m => m.Match.Alternatives ?? [m.Match.Path!]).ToList();
            return new TitleFolder(path, library, alternatives, others);
        }
    }

    /// <summary>
    /// Von Hand gewählte Kategorie, auch mittelbar über einen ihrer Ordner. Gibt es sie nicht mehr oder ist der Titel inzwischen von
    /// der anderen Art, gilt sie als nicht gewählt.
    /// </summary>
    private static LibraryCategory? GetChosenCategory(ImportSelection selection, MediaKind kind, CategorySet categories)
    {
        if (selection.CategoryId is { } id && categories.GetUsable(kind).Find(c => c.Id == id) is { } category) return category;
        return selection.LibraryPath is { } path ? categories.FindByPath(path, kind) : null;
    }

    /// <summary>Der von Hand gewählte Zielordner, sonst der erste erreichbare. Hier setzt die Verteilung auf mehrere Platten an (Plan 03).</summary>
    /// <param name="available">Erreichbare Ordner der Kategorie.</param>
    /// <returns><c>null</c>, wenn keiner erreichbar ist. In eine andere Kategorie weicht MediaTaqqer nie aus.</returns>
    private static LibraryState? GetFolderForNewTitle(ImportSelection selection, List<LibraryState> available) =>
        available.Find(l => l.Path == selection.LibraryPath) ?? available.FirstOrDefault();

    /// <summary>
    /// Fehlt ein Zielordner, ist unklar, ob es den Titel dort schon gibt. Was das Verzeichnis noch darüber weiß, entscheidet, ob
    /// eine Bestätigung genügt.
    /// </summary>
    /// <param name="isPossibleTarget">Ein leerer Ordner gibt nur zu denken, wenn der Titel dorthin kommen könnte.</param>
    private void CheckLibraries(TitleInfo title, List<LibraryState> libraries, bool isFound, Func<LibraryState, bool> isPossibleTarget, List<ImportIssue> issues)
    {
        var hasAvailable = libraries.Exists(l => l.Index != null);
        foreach (var library in libraries)
        {
            if (library.Index == null)
            {
                if (library.KnownTitles.Any(t => IsSameTitle(t, title)))
                {
                    issues.Add(new ImportIssue(ImportLevel.Blocked, $"{library.Problem} „{title.DisplayName}“ liegt {(isFound ? "auch " : string.Empty)}dort."));
                }
                else if (!isFound && hasAvailable && library.KnownTitles.Count > 0)
                {
                    issues.Add(new ImportIssue(ImportLevel.Check, $"{library.Problem} Dort ist kein Titel dieses Namens bekannt."));
                }
                else if (!isFound)
                {
                    issues.Add(new ImportIssue(ImportLevel.Blocked, library.Problem!));
                }
            }
            else if (!isFound && library.Index.IsEmpty && libraries.Count > 1 && isPossibleTarget(library))
            {
                issues.Add(new ImportIssue(ImportLevel.Check, $"Der Zielordner {policy.ToDisplayPath(library.Path)} ist noch leer. Ist das Laufwerk eingehängt?"));
            }
        }
    }

    /// <summary>Im Zweifel ja: Das Verzeichnis kann auf einem Vorschlag beruhen oder den Titel noch gar nicht zugeordnet haben.</summary>
    private static bool IsSameTitle(CatalogTitle known, TitleInfo title)
    {
        if (known.TmdbId == title.TmdbId) return true;
        if (known.IsMatched) return false;
        return (known.Year == null || title.Year == null || known.Year == title.Year) && title.AllTitles.Any(t => TitleComparer.AreEqual(t, known.Title));
    }

    /// <summary>Alle Zielordner werden gleichzeitig gelesen, ein hängendes Netzlaufwerk hält so nur einmal auf.</summary>
    private async Task<List<LibraryState>> GetLibrariesAsync(List<string> paths, MediaKind kind, LibrarySnapshot snapshot, CancellationToken ct)
    {
        var unread = paths.Where(p => !snapshot.Libraries.ContainsKey(p)).ToList();
        if (unread.Count > 0)
        {
            var titles = catalog.GetTitles().Where(t => t.Kind == kind).ToList();
            foreach (var state in await Task.WhenAll(unread.Select(p => ReadLibraryAsync(p, titles, ct)))) snapshot.Libraries[state.Path] = state;
        }

        return paths.Select(p => snapshot.Libraries[p]).ToList();
    }

    private async Task<LibraryState> ReadLibraryAsync(string path, List<CatalogTitle> titles, CancellationToken ct)
    {
        var root = PathText.Normalize(path);
        var known = titles.Where(t => PathText.IsEqualOrBelow(t.Path, root)).ToList();
        try
        {
            var index = await Task.Run(() => LibraryIndex.Read(path, policy), ct).WaitAsync(FolderTimeout, ct);

            // Ein nicht eingebundenes Laufwerk sieht aus wie ein leerer Ordner, siehe LibraryScanner
            return index.IsEmpty && known.Count > 0
                ? Missing("ist plötzlich leer, vermutlich fehlt das Laufwerk. Stimmt das nicht, baue in der Bibliothek das Verzeichnis neu auf.")
                : new LibraryState(path, index, null, known);
        }
        catch (TimeoutException)
        {
            return Missing("antwortet nicht. Ist das Netzlaufwerk verbunden?");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return Missing(ex is DirectoryNotFoundException ? "ist nicht erreichbar." : $"ist nicht lesbar: {ex.Message}");
        }

        LibraryState Missing(string reason) => new(path, null, $"Der Zielordner {policy.ToDisplayPath(path)} {reason}", known);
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

    private string DescribeExisting(List<ExistingFile> existing, string targetFolder, ImportItem item, bool canReplace)
    {
        var known = string.Join(", ", existing.Select(e =>
        {
            var folder = Path.GetDirectoryName(e.Path)!;
            var place = folder == targetFolder ? string.Empty : $" in {policy.ToDisplayPath(folder)}";
            return $"„{Path.GetFileName(e.Path)}“{place} ({Describe(e.Details, e.SizeBytes)})";
        }));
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
