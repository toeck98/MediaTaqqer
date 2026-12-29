using System.Collections.Concurrent;
using MediaTaqqer.Core.FileSystem;
using MediaTaqqer.Core.Import;
using MediaTaqqer.Core.Matching;
using MediaTaqqer.Core.Media;
using MediaTaqqer.Core.Parsing;
using MediaTaqqer.Library.Import;
using MediaTaqqer.Library.MediaTools;
using MediaTaqqer.Library.Online;
using MediaTaqqer.Library.Settings;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace MediaTaqqer.Library.Catalog;

/// <param name="ReadFiles">Dateien, die wirklich geöffnet wurden. Unverändertes zählt nicht.</param>
public sealed record ScanSummary(int Titles, int Files, int ReadFiles, IReadOnlyList<ScanProblem> Problems);

/// <summary>
/// Gleicht das Verzeichnis mit den Ordnern der Bibliothek ab. Dateien werden nur geöffnet, wenn sich Größe oder Änderungszeit
/// unterscheiden. Ändert nichts an den Dateien.
/// </summary>
public sealed class LibraryScanner(
    LibraryCatalog catalog,
    SettingsService settings,
    FileService fileService,
    IFileAccessPolicy policy,
    MediaDetailsReader detailsReader,
    TitleMatcher titleMatcher,
    EpisodeResolver episodeResolver,
    TMDbService tmdb,
    TimeProvider? timeProvider = null,
    ILogger<LibraryScanner>? logger = null)
{
    /// <summary>Mehr gleichzeitige Zugriffe bremsen ein Netzlaufwerk eher aus.</summary>
    private const int MaxParallelTitles = 3;

    /// <summary>So lange gelten die Angaben von TMDb zu einem Titel, danach kommen neue Folgen hinzu.</summary>
    private static readonly TimeSpan RefreshAfter = TimeSpan.FromDays(7);

    private readonly TimeProvider _timeProvider = timeProvider ?? TimeProvider.System;
    private readonly ILogger _logger = logger ?? NullLogger<LibraryScanner>.Instance;
    private readonly SemaphoreSlim _lock = new(1, 1);

    /// <summary>Was während eines Durchlaufs gilt.</summary>
    private sealed class Run
    {
        public required AppSettings Settings { get; init; }
        public required CategorySet Categories { get; init; }
        public required IReadOnlyDictionary<string, CatalogEntry> Known { get; init; }

        /// <summary>Dateien nach Größe und Änderungszeit, um Umbenanntes ohne erneutes Lesen wiederzuerkennen.</summary>
        public required ILookup<(long, DateTime), CatalogFile> KnownFiles { get; init; }
        public ConcurrentQueue<ScanProblem> Problems { get; } = [];
        public volatile string? OnlineProblem;
        public int Files;
        public int ReadFiles;
    }

    /// <summary>Liest alle Bibliotheken ein.</summary>
    /// <exception cref="ExternalToolException">mkvmerge fehlt.</exception>
    public async Task<ScanSummary> ScanAsync(IProgress<int>? progress = null, CancellationToken ct = default)
    {
        await _lock.WaitAsync(ct);
        try
        {
            // Einmal je Durchlauf: Wer währenddessen Zielordner ändert, soll nicht den halben Bestand aus dem Verzeichnis werfen
            var run = await CreateRunAsync();
            var categories = run.Categories;
            var found = new List<(MediaKind Kind, string Path)>();
            var gone = new List<long>();

            // Jeder Titel gehört zu genau einem Zielordner, auch wenn sich in alten Einstellungen welche überschneiden
            var knownByRoot = run.Known.Values.Select(e => e.Title).ToLookup(t => categories.FindFolder(t.Path)?.Root);
            foreach (var library in GetDistinctFolders(categories, run))
            {
                var known = knownByRoot[library.Root].ToList();
                var titles = await Task.Run(() => FindTitles(library, categories, known.Count > 0, run, ct), ct);
                if (titles == null) continue;

                found.AddRange(titles.Select(t => (library.Category.Kind, t)));
                var present = titles.ToHashSet(StringComparer.Ordinal);
                gone.AddRange(known.Where(t => !present.Contains(t.Path)).Select(t => t.Id));
            }

            // Bibliotheken, die nicht mehr eingestellt sind
            gone.AddRange(knownByRoot[null].Select(t => t.Id));

            var done = 0;
            await Parallel.ForEachAsync(found, new ParallelOptions { MaxDegreeOfParallelism = MaxParallelTitles, CancellationToken = ct }, async (title, token) =>
            {
                await ScanTitleAsync(title.Kind, title.Path, run, token);
                progress?.Report(Interlocked.Increment(ref done) * 100 / found.Count);
            });

            // Erst zum Schluss, damit Umbenanntes noch wiederzuerkennen war
            catalog.Remove(gone.Distinct());
            return Finish(run, found.Count);
        }
        finally
        {
            _lock.Release();
            catalog.NotifyChanged();
        }
    }

    /// <summary>Liest einzelne Titel neu ein, z. B. nach dem Einsortieren oder Umbenennen. Fehlende verschwinden aus dem Verzeichnis.</summary>
    public async Task<ScanSummary> ScanTitlesAsync(IReadOnlyCollection<(MediaKind Kind, string Path)> titles, CancellationToken ct = default)
    {
        await _lock.WaitAsync(ct);
        try
        {
            var run = await CreateRunAsync();
            foreach (var (kind, path) in titles)
            {
                if (Path.Exists(path)) await ScanTitleAsync(kind, path, run, ct);
                else if (run.Known.TryGetValue(path, out var gone)) catalog.Remove([gone.Title.Id]);
            }

            return Finish(run, titles.Count);
        }
        finally
        {
            _lock.Release();
            catalog.NotifyChanged();
        }
    }

    /// <summary>Ordnet einen Ordner von Hand einem Titel zu.</summary>
    /// <exception cref="TmdbException">TMDb ist nicht erreichbar oder kennt den Titel nicht.</exception>
    public async Task AssignAsync(CatalogTitle title, int tmdbId, CancellationToken ct = default)
    {
        // Vorher prüfen, damit keine unbrauchbare Zuordnung gespeichert wird. Gleich in der Sprache, die danach gebraucht wird
        var current = await settings.GetSettingsAsync();
        await titleMatcher.GetTitleAsync(title.Kind, tmdbId, ct, current.GetTitleLanguage(current.GetCategories().FindByPath(title.Path, title.Kind)));
        catalog.RememberManualMatch(title.Path, title.Kind, tmdbId);
        await ScanTitlesAsync([(title.Kind, title.Path)], ct);
    }

    private async Task<Run> CreateRunAsync()
    {
        var current = await settings.GetSettingsAsync();
        var known = catalog.GetEntries();
        return new Run
        {
            Settings = current,
            Categories = current.GetCategories(),
            Known = known.ToDictionary(e => e.Title.Path, StringComparer.Ordinal),
            KnownFiles = known.SelectMany(e => e.Files).Where(f => f.Details != null).ToLookup(f => (f.SizeBytes, f.ModifiedUtc))
        };
    }

    private static ScanSummary Finish(Run run, int titles)
    {
        var problems = run.Problems.ToList();
        if (run.OnlineProblem is { } online) problems.Insert(0, new ScanProblem("TMDb", online));
        return new ScanSummary(titles, run.Files, run.ReadFiles, problems);
    }

    /// <summary>Ein mehrfach eingetragener Ordner wird nur einmal gelesen, sonst gewänne zufällig der zuletzt gespeicherte Eintrag.</summary>
    private List<LibraryFolder> GetDistinctFolders(CategorySet categories, Run run)
    {
        var folders = new List<LibraryFolder>();
        foreach (var same in categories.GetFolders().GroupBy(f => f.Root, StringComparer.FromComparison(PathText.Comparison)))
        {
            var first = same.First();
            folders.Add(first);
            if (same.Any(f => f.Category != first.Category))
            {
                run.Problems.Enqueue(new ScanProblem(policy.ToDisplayPath(first.Root), $"Der Ordner ist mehrfach eingetragen und wird nur für „{first.Category.Name}“ eingelesen"));
            }
        }

        return folders;
    }

    /// <summary>Titelordner einer Bibliothek, <c>null</c>, wenn sie gerade nicht verlässlich lesbar ist.</summary>
    /// <param name="hasKnownTitles">Laut Verzeichnis liegt dort etwas.</param>
    private List<string>? FindTitles(LibraryFolder library, CategorySet categories, bool hasKnownTitles, Run run, CancellationToken ct)
    {
        var root = library.Root;
        // Liegt ein anderer Zielordner darin, sind dessen Titel nicht Sache dieses Ordners
        var inner = categories.GetFolders().Select(f => f.Root).Where(r => r.Length > root.Length && PathText.IsEqualOrBelow(r, root)).ToList();
        var titles = new List<string>();
        try
        {
            policy.EnsureAllowed(root, FileAccessKind.Read);
            if (library.Category.Kind == MediaKind.Show)
            {
                // Eine Serie darf „Extras“ heißen, daher gelten hier nur die Systemordner
                titles.AddRange(GetFolders(root, MediaFolders.IsHidden).Where(d => !inner.Exists(r => PathText.IsEqualOrBelow(r, d))));
                var loose = Directory.EnumerateFiles(root).Count(FileService.IsVideo);
                if (loose > 0) run.Problems.Enqueue(new ScanProblem(policy.ToDisplayPath(root), $"{loose} Videos liegen ohne Serienordner direkt in der Bibliothek und werden übergangen"));
            }
            else FindMovies(root, isRoot: true, inner, titles, run, ct);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            run.Problems.Enqueue(new ScanProblem(policy.ToDisplayPath(root), ex is DirectoryNotFoundException ? "Ordner nicht erreichbar, der Bestand bleibt unverändert" : ex.Message));
            return null;
        }

        // Ein nicht eingebundenes Netzlaufwerk sieht aus wie ein leerer Ordner
        if (titles.Count == 0 && hasKnownTitles)
        {
            run.Problems.Enqueue(new ScanProblem(policy.ToDisplayPath(root), "Der Ordner ist plötzlich leer, vermutlich fehlt das Laufwerk. Der Bestand bleibt unverändert"));
            return null;
        }

        return titles;
    }

    /// <summary>Ein Ordner mit Videos ist ein Film. Ordner ohne Videos dürfen Filme gruppieren, z. B. „Marvel/Iron Man (2008)“.</summary>
    /// <param name="inner">Andere Zielordner in dieser Bibliothek.</param>
    private void FindMovies(string folder, bool isRoot, List<string> inner, List<string> titles, Run run, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var videos = Directory.EnumerateFiles(folder).Where(f => FileService.IsVideo(f) && !IsExtra(f)).ToList();
        if (isRoot || HoldsSeveralMovies(folder, videos))
        {
            titles.AddRange(videos);
        }
        else if (videos.Count > 0 || Directory.EnumerateDirectories(folder).Any(d => MediaFolders.IsDisc(Path.GetFileName(d))))
        {
            titles.Add(folder);
            return;
        }

        foreach (var subfolder in GetFolders(folder, MediaFolders.IsIgnored).Where(d => !inner.Exists(r => r.Equals(d, PathText.Comparison))))
        {
            try
            {
                FindMovies(subfolder, isRoot: false, inner, titles, run, ct);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Unlesbar heißt nicht verschwunden: Was hier bekannt war, bleibt
                run.Problems.Enqueue(new ScanProblem(policy.ToDisplayPath(subfolder), ex.Message));
                titles.AddRange(run.Known.Keys.Where(p => PathText.IsEqualOrBelow(p, subfolder)));
            }
        }
    }

    /// <summary>
    /// „Action/Alien.mkv“ neben „Action/Dune.mkv“ sind zwei Filme. Beginnen alle Namen mit dem des Ordners, sind es Fassungen
    /// desselben Films, so hält es auch Jellyfin.
    /// </summary>
    private static bool HoldsSeveralMovies(string folder, List<string> videos)
    {
        if (videos.Count < 2 || videos.All(v => Path.GetFileName(v).StartsWith(Path.GetFileName(folder), StringComparison.OrdinalIgnoreCase))) return false;

        var titles = videos.Select(v => ReleaseNameParser.Parse(Path.GetFileName(v)).Title).ToList();
        return titles.Any(t => !TitleComparer.AreEqual(t, titles[0]));
    }

    private IEnumerable<string> GetFolders(string folder, Func<string, bool> isIgnored) => Directory.EnumerateDirectories(folder)
        .Where(d => !isIgnored(Path.GetFileName(d)) && !File.Exists(Path.Combine(d, ".ignore")) && policy.GetDenialReason(d, FileAccessKind.Read) == null)
        .Order(StringComparer.OrdinalIgnoreCase);

    private static bool IsExtra(string path)
    {
        var name = ReleaseNameParser.Parse(Path.GetFileName(path));
        return name.IsSample || name.IsExtra;
    }

    private async Task ScanTitleAsync(MediaKind kind, string path, Run run, CancellationToken ct)
    {
        var known = run.Known.GetValueOrDefault(path);
        List<CatalogFile> files;
        try
        {
            files = await ReadFilesAsync(kind, path, known, run, ct);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            run.Problems.Enqueue(new ScanProblem(policy.ToDisplayPath(path), ex.Message));
            return;
        }

        // Leere Serienordner gehören niemandem, bekannte dürfen leer werden
        if (files.Count == 0 && kind == MediaKind.Show && known == null) return;

        // Hat der Zielordner die Art gewechselt, sagt die bisherige Erkennung nichts mehr. Die gelesenen Dateien gelten weiter
        var isOtherKind = known != null && known.Title.Kind != kind;
        var (title, episodes) = await MatchAsync(kind, path, files, isOtherKind ? null : known?.Title, run, ct);
        if (kind == MediaKind.Show && title.TmdbId is { } showId) files = await ResolveAbsoluteAsync(showId, run.Settings.GetTitleLanguage(run.Categories.FindByPath(path, kind)), files, run, ct);
        catalog.Save(title, files, isOtherKind ? episodes ?? [] : episodes);
        Interlocked.Add(ref run.Files, files.Count);
    }

    private async Task<List<CatalogFile>> ReadFilesAsync(MediaKind kind, string path, CatalogEntry? known, Run run, CancellationToken ct)
    {
        var isLooseFile = kind == MediaKind.Movie && FileService.IsVideo(path) && File.Exists(path);
        var scan = await fileService.ScanDirectoryAsync(isLooseFile ? Path.GetDirectoryName(path)! : path, recursive: !isLooseFile, FileService.AllVideoExtensions, ct);
        foreach (var problem in scan.Problems) run.Problems.Enqueue(problem);

        var knownByPath = (known?.Files ?? []).ToDictionary(f => f.Path, StringComparer.Ordinal);
        var files = new List<CatalogFile>();
        foreach (var file in scan.Files.Where(f => !isLooseFile || f.FullPath == path))
        {
            ct.ThrowIfCancellationRequested();
            var folders = isLooseFile ? [] : Path.GetRelativePath(path, file.DirectoryPath).Split(Path.DirectorySeparatorChar).Where(f => f != ".").Reverse().ToList();
            if (folders.Any(MediaFolders.IsIgnored)) continue;

            var name = MediaPathParser.Parse(file.FileName, folders).Name;
            if (name.IsSample || name.IsExtra) continue;

            var modified = file.LastWriteTime?.ToUniversalTime() ?? DateTime.MinValue;
            files.Add(new CatalogFile
            {
                Path = file.FullPath,
                SizeBytes = file.FileSizeBytes,
                ModifiedUtc = modified,
                Season = kind == MediaKind.Show ? name.Season : null,
                Episodes = kind != MediaKind.Show ? [] : name.Episodes.Count > 0 ? name.Episodes : name.AbsoluteEpisodes,
                DiscNumber = name.DiscNumber,
                Subtitles = file.CompanionFiles.Where(SidecarMatcher.IsSubtitle).Select(f => Path.GetFileName(f)).ToList(),
                Details = await GetDetailsAsync(file, modified, knownByPath.GetValueOrDefault(file.FullPath), run, ct)
            });
        }

        return files;
    }

    private async Task<MediaDetails?> GetDetailsAsync(MediaFile file, DateTime modified, CatalogFile? known, Run run, CancellationToken ct)
    {
        // Unlesbares wird erneut versucht, es war vielleicht nur gesperrt
        if (known?.Details != null && known.SizeBytes == file.FileSizeBytes && known.ModifiedUtc == modified) return known.Details;

        // Umbenannt oder verschoben: Größe und Zeit stimmen überein, und am alten Ort liegt nichts mehr
        var moved = run.KnownFiles[(file.FileSizeBytes, modified)].Where(f => f.Path != file.FullPath && !File.Exists(f.Path)).Take(2).ToList();
        if (moved.Count == 1) return moved[0].Details;

        Interlocked.Increment(ref run.ReadFiles);
        return await detailsReader.ReadAsync(file.FullPath, ct);
    }

    private async Task<(CatalogTitle Title, IReadOnlyList<CatalogEpisode>? Episodes)> MatchAsync(
        MediaKind kind, string path, List<CatalogFile> files, CatalogTitle? known, Run run, CancellationToken ct)
    {
        var manual = catalog.FindManualMatch(path, kind);
        // Die Sprache steht mit dem Ordner fest, deshalb wird gleich in ihr gesucht und geladen
        var category = run.Categories.FindByPath(path, kind);
        var language = run.Settings.GetTitleLanguage(category);
        var isRecent = known is { IsMatched: true, RefreshedAt: { } refreshed } && _timeProvider.GetUtcNow() - refreshed < RefreshAfter && (manual == null || manual == known.TmdbId);
        if (isRecent && known!.IsInTitleLanguage(run.Settings, category)) return (manual == null ? known : known with { MatchState = TitleMatchState.Manual, Note = null }, null);

        var name = ReleaseNameParser.Parse(Path.GetFileName(path));
        var unmatched = known ?? new CatalogTitle { Kind = kind, Path = path, Title = name.Title.Length > 0 ? name.Title : Path.GetFileName(path), Year = name.Year };
        if (run.OnlineProblem != null) return (known == null ? unmatched with { Note = "Noch nicht mit TMDb abgeglichen." } : unmatched, null);

        try
        {
            if (!name.HasId && !FileService.IsVideo(path) && NfoIds.ReadFromFolder(path) is { } nfo) name = name with { TmdbId = nfo.TmdbId, ImdbId = nfo.ImdbId, TvdbId = nfo.TvdbId };

            // Fehlt nur die neue Sprache, gilt die bisherige Zuordnung. Der Name könnte in der anderen Sprache nicht mehr passen
            var id = manual ?? (isRecent ? known!.TmdbId : null);
            var match = id != null ? new TitleMatch(await titleMatcher.GetTitleAsync(kind, id.Value, ct, language), null) : await titleMatcher.MatchAsync(name, kind, ct, language);
            if (match.Title == null && kind == MediaKind.Movie && files.Count > 0)
            {
                // „Neu/inception.2010.mkv“: Der Ordner sagt nichts, die Datei schon
                match = await titleMatcher.MatchAsync(ReleaseNameParser.Parse(files[0].FileName), kind, ct, language);
            }

            if (match.Title is not { } found)
            {
                return (new CatalogTitle { Kind = kind, Path = path, Title = name.Title.Length > 0 ? name.Title : Path.GetFileName(path), Year = name.Year, Note = match.Issue?.Message }, []);
            }

            var title = new CatalogTitle
            {
                Kind = kind,
                Path = path,
                Title = found.Title,
                OriginalTitle = found.OriginalTitle,
                Year = found.Year,
                OriginalLanguage = found.OriginalLanguage,
                TmdbId = found.TmdbId,
                ImdbId = found.ImdbId,
                TvdbId = found.TvdbId,
                PosterUrl = found.PosterUrl,
                MatchState = manual != null ? TitleMatchState.Manual : match.Issue == null ? TitleMatchState.Sure : TitleMatchState.Check,
                Note = match.Issue?.Message,
                RefreshedAt = _timeProvider.GetUtcNow(),
                Language = language
            };
            return (title, kind == MediaKind.Show ? await LoadEpisodesAsync(found.TmdbId, language, ct) : []);
        }
        catch (TmdbException ex)
        {
            _logger.LogWarning("„{Title}“ ließ sich nicht mit TMDb abgleichen: {Reason}", unmatched.Title, ex.Message);
            // Fehlt nur dieser Eintrag, geht es mit dem nächsten Titel weiter
            if (!ex.IsNotFound) run.OnlineProblem = $"{ex.Message} Die Dateien sind eingelesen, Titel und fehlende Folgen holt der nächste Durchlauf nach.";
            return (known == null ? unmatched with { Note = ex.Message } : unmatched, null);
        }
    }

    private async Task<List<CatalogEpisode>> LoadEpisodesAsync(int showId, string language, CancellationToken ct)
    {
        var episodes = new List<CatalogEpisode>();
        foreach (var season in (await tmdb.GetTvShowAsync(showId, language, ct)).Seasons.Where(s => s.EpisodeCount > 0))
        {
            episodes.AddRange((await episodeResolver.GetSeasonAsync(showId, season.SeasonNumber, ct, language)).Select(e => new CatalogEpisode(e.Season, e.Number, e.Title, e.AirDate)));
        }

        return episodes;
    }

    /// <summary>Rechnet durchlaufende Nummern („Serie - 27.mkv“) in Staffel und Folge um.</summary>
    private async Task<List<CatalogFile>> ResolveAbsoluteAsync(int showId, string language, List<CatalogFile> files, Run run, CancellationToken ct)
    {
        if (run.OnlineProblem != null || files.All(f => f.Season != null || f.Episodes.Count == 0)) return files;

        try
        {
            var resolved = new List<CatalogFile>();
            foreach (var file in files)
            {
                if (file.Season != null || file.Episodes.Count == 0)
                {
                    resolved.Add(file);
                    continue;
                }

                // In der Bibliothek gilt immer die Zählung von TMDb, die gemerkte Zählweise betrifft nur den Eingang
                var match = await episodeResolver.ResolveAsync(showId, new ReleaseName { AbsoluteEpisodes = file.Episodes }, ct, useRememberedOrder: false, language);
                resolved.Add(match.Episodes.Count == 0 ? file : file with { Season = match.Episodes[0].Season, Episodes = match.Episodes.Select(e => e.Number).ToList() });
            }

            return resolved;
        }
        catch (TmdbException ex)
        {
            _logger.LogWarning("Durchlaufende Nummern ließen sich nicht umrechnen: {Reason}", ex.Message);
            return files;
        }
    }
}
