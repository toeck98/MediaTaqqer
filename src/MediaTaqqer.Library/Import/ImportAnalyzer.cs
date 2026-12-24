using MediaTaqqer.Core.FileSystem;
using MediaTaqqer.Core.Import;
using MediaTaqqer.Core.Media;
using MediaTaqqer.Core.Parsing;
using MediaTaqqer.Library.MediaTools;
using MediaTaqqer.Library.Online;

namespace MediaTaqqer.Library.Import;

/// <summary>Vorschlag für eine Datei mit allen Gründen.</summary>
public sealed record ImportItem(ImportCandidate Candidate, IReadOnlyList<ImportIssue> Issues)
{
    public MediaFile File => Candidate.File;
    public ReleaseName Name => Candidate.Name;

    /// <summary>Beispielvideos, Trailer und Ähnliches bleiben im Eingang und werden nie einsortiert.</summary>
    public bool IsClutter => Name.IsSample || Name.IsExtra;

    public ImportLevel Level => Issues.Count == 0 ? ImportLevel.Sure : Issues.Max(i => i.Level);
    public bool IsMatched => Candidate.Title != null && (Candidate.Title.Kind == MediaKind.Movie || Candidate.Episodes.Count > 0);
}

/// <summary>Eine Festlegung von Hand.</summary>
/// <param name="Season">Bei Filmen <c>null</c>.</param>
/// <param name="OrderId">Zählweise, nach der die Dateien dieser Serie benannt sind. <c>null</c> heißt wie bei TMDb.</param>
public sealed record ManualChoice(MediaKind Kind, int TmdbId, int? Season = null, IReadOnlyList<int>? Episodes = null, string? OrderId = null);

/// <summary>Liest den Eingangsordner und schlägt für jede Datei Titel und Folge vor. Ändert nichts.</summary>
public sealed class ImportAnalyzer(
    FileService fileService,
    MediaDetailsReader detailsReader,
    TitleMatcher titleMatcher,
    EpisodeResolver episodeResolver,
    ImportDecisions decisions,
    TimeProvider? timeProvider = null)
{
    private readonly IReadOnlyList<IImportRule> _rules = ImportRules.Default(timeProvider);

    /// <param name="entries">Nur diese Dateien und Ordner direkt im Eingang ansehen. Sie sind vollständig, auch wenn sie sich gerade erst geändert haben.</param>
    /// <exception cref="TmdbException">TMDb ist nicht nutzbar. Ohne Titeldaten hat ein Vorschlag keinen Sinn.</exception>
    /// <exception cref="ExternalToolException">mkvmerge fehlt.</exception>
    public async Task<(List<ImportItem> Items, List<ScanProblem> Problems)> AnalyzeAsync(
        string inboxPath, IProgress<(int Done, int Total, string FileName)>? progress = null, CancellationToken ct = default, IReadOnlyCollection<string>? entries = null)
    {
        var scan = await fileService.ScanDirectoryAsync(inboxPath, recursive: true, FileService.AllVideoExtensions, ct);
        var files = entries == null ? scan.Files : scan.Files.Where(f => entries.Any(e => PathText.IsEqualOrBelow(f.FullPath, e))).ToList();
        var items = new List<ImportItem>();

        // Alle Folgen einer Serie fragen denselben Titel an, einmal suchen genügt
        var titles = new Dictionary<string, TitleMatch>();
        foreach (var file in files)
        {
            ct.ThrowIfCancellationRequested();
            progress?.Report((items.Count, files.Count, file.FileName));
            items.Add(await AnalyzeFileAsync(file, inboxPath, entries != null, titles, ct));
        }

        progress?.Report((items.Count, files.Count, string.Empty));
        return (items, scan.Problems);
    }

    private async Task<ImportItem> AnalyzeFileAsync(MediaFile file, string inboxPath, bool isComplete, Dictionary<string, TitleMatch> titles, CancellationToken ct)
    {
        var (name, conflicts) = MediaPathParser.Parse(file.FileName, GetFolders(file.DirectoryPath, inboxPath));
        var candidate = new ImportCandidate { File = file, Name = name, NameConflicts = conflicts, IsComplete = isComplete };
        if (name.IsSample || name.IsExtra) return new ImportItem(candidate, []);

        candidate = candidate with { Details = await detailsReader.ReadAsync(file.FullPath, ct) };

        var key = $"{name.IsEpisode}|{name.Title}|{string.Join('/', name.TitleVariants)}|{name.Year}|{name.TmdbId}|{name.TvdbId}|{name.ImdbId}";
        if (!titles.TryGetValue(key, out var title)) titles[key] = title = await titleMatcher.MatchAsync(name, ct);

        var issues = new List<ImportIssue>();
        if (title.Issue != null) issues.Add(title.Issue);

        candidate = candidate with { Title = title.Title };
        if (title.Title is { Kind: MediaKind.Show } show)
        {
            var episodes = await episodeResolver.ResolveAsync(show.TmdbId, name, ct);
            candidate = candidate with { Episodes = episodes.Episodes };
            if (episodes.Issue != null) issues.Add(episodes.Issue);
        }

        return new ImportItem(candidate, [.. issues, .. _rules.CheckAll(candidate)]);
    }

    /// <summary>Übernimmt eine Festlegung von Hand und merkt sich den Titel für weitere Dateien mit diesem Namen.</summary>
    public async Task<ImportItem> ApplyChoiceAsync(ImportItem item, ManualChoice choice, CancellationToken ct = default)
    {
        var title = await titleMatcher.GetTitleAsync(choice.Kind, choice.TmdbId, ct);
        var issues = new List<ImportIssue>();
        IReadOnlyList<EpisodeInfo> episodes = [];
        if (choice.Kind == MediaKind.Show)
        {
            decisions.RememberOrder(choice.TmdbId, choice.OrderId);
            if (choice is { Season: { } season, Episodes: { Count: > 0 } numbers })
            {
                episodes = (await episodeResolver.GetSeasonAsync(choice.TmdbId, season, ct)).Where(e => numbers.Contains(e.Number)).ToList();
            }
            else
            {
                var match = await episodeResolver.ResolveAsync(choice.TmdbId, item.Name, ct);
                episodes = match.Episodes;
                if (match.Issue != null) issues.Add(match.Issue);
            }
        }

        decisions.Remember(choice.Kind, item.Name, choice.TmdbId);
        var candidate = item.Candidate with { Title = title, Episodes = episodes, IsManual = true };
        return new ImportItem(candidate, [.. issues, .. _rules.CheckAll(candidate)]);
    }

    /// <summary>Ordnernamen zwischen Datei und Eingangsordner, der nächste zuerst.</summary>
    private static IEnumerable<string> GetFolders(string directoryPath, string inboxPath)
    {
        var relative = Path.GetRelativePath(inboxPath, directoryPath);
        return relative == "." ? [] : relative.Split(Path.DirectorySeparatorChar).Reverse();
    }
}
