using System.Text.RegularExpressions;
using MediaTaqqer.Core.FileSystem;
using MediaTaqqer.Core.Matching;
using MediaTaqqer.Core.Parsing;

namespace MediaTaqqer.Core.Import;

/// <param name="Path"><c>null</c>, wenn es noch keinen Ordner gibt.</param>
/// <param name="Issue">Grund zur Nachfrage, z. B. zwei passende Ordner.</param>
/// <param name="Alternatives">Alle passenden Ordner, wenn es mehrere sind.</param>
public sealed record FolderMatch(string? Path, ImportIssue? Issue = null, IReadOnlyList<string>? Alternatives = null);

/// <summary>
/// Die Titelordner einer Film- oder Serienbibliothek. Findet zu einem Titel den vorhandenen Ordner, auch wenn er anders
/// heißt, als MediaTaqqer ihn anlegen würde. Gilt für einen Durchlauf, danach neu einlesen.
/// </summary>
public sealed partial class LibraryIndex
{
    private sealed record Folder(string Path, ReleaseName Name)
    {
        private readonly Lazy<NfoIds?> _nfo = new(() => NfoIds.ReadFromFolder(Path));
        public NfoIds? Nfo => _nfo.Value;
    }

    private readonly List<Folder> _folders;

    private LibraryIndex(List<Folder> folders, bool isEmpty) => (_folders, IsEmpty) = (folders, isEmpty);

    /// <summary>Es gibt weder Titelordner noch Videos. So sieht auch ein Ordner aus, dessen Laufwerk nicht eingehängt ist.</summary>
    public bool IsEmpty { get; }

    /// <exception cref="FileAccessDeniedException">Der Ordner liegt außerhalb der Freigaben.</exception>
    /// <exception cref="IOException">Der Ordner ist nicht lesbar.</exception>
    public static LibraryIndex Read(string libraryPath, IFileAccessPolicy policy)
    {
        policy.EnsureAllowed(libraryPath, FileAccessKind.Read);
        var folders = GetTitleFolders(libraryPath)
            .Where(d => policy.GetDenialReason(d, FileAccessKind.Read) == null)
            .Select(d => new Folder(d, ReleaseNameParser.Parse(Path.GetFileName(d))))
            .ToList();
        return new LibraryIndex(folders, folders.Count == 0 && IsEmptyLibrary(libraryPath));
    }

    /// <inheritdoc cref="IsEmpty"/>
    /// <exception cref="IOException">Der Ordner ist nicht lesbar.</exception>
    public static bool IsEmptyLibrary(string libraryPath) =>
        !GetTitleFolders(libraryPath).Any() && !Directory.EnumerateFiles(libraryPath).Any(FileService.IsVideo);

    /// <summary>Verwaltungsordner wie „lost+found“ zählen nicht, sonst gälte eine frisch formatierte Platte nie als leer.</summary>
    private static IEnumerable<string> GetTitleFolders(string libraryPath) =>
        Directory.EnumerateDirectories(libraryPath).Where(d => !MediaFolders.IsHidden(Path.GetFileName(d)));

    public FolderMatch Find(TitleInfo title)
    {
        var byId = _folders.Where(f => HasSameId(title, f.Name.TmdbId, f.Name.ImdbId, f.Name.TvdbId) == true).ToList();
        if (byId.Count > 0) return Choose(byId, null);

        // Der Name kann auch zu einer gleichnamigen Serie gehören, eine andere ID im Namen oder in der NFO schließt das aus
        var byName = _folders
            .Where(f => title.AllTitles.Any(t => TitleComparer.AreEqual(t, f.Name.Title)))
            .Where(f => f.Name.Year == null || title.Year == null || f.Name.Year == title.Year)
            .Where(f => (HasSameId(title, f.Name.TmdbId, f.Name.ImdbId, f.Name.TvdbId) ?? HasSameNfo(title, f)) != false)
            .ToList();
        if (byName.Count > 1 && byName.Where(f => f.Name.Year != null && f.Name.Year == title.Year).ToList() is { Count: 1 } sameYear) byName = sameYear;
        if (byName.Count > 0)
        {
            var isCertain = byName[0].Name.Year != null || HasSameNfo(title, byName[0]) == true;
            return Choose(byName, isCertain
                ? null
                : new ImportIssue(ImportLevel.Check, $"Der vorhandene Ordner „{Path.GetFileName(byName[0].Path)}“ nennt kein Jahr. Gehört er zu {title.DisplayName}?"));
        }

        // Zuletzt Ordner mit ganz anderem Namen, das liest beim ersten Mal jede NFO-Datei
        return Choose(_folders.Where(f => HasSameNfo(title, f) == true).ToList(), null);
    }

    private static FolderMatch Choose(List<Folder> folders, ImportIssue? issue) => folders.Count switch
    {
        0 => new FolderMatch(null),
        1 => new FolderMatch(folders[0].Path, issue),
        _ => new FolderMatch(folders[0].Path, new ImportIssue(ImportLevel.Check,
            $"Mehrere Ordner passen: {string.Join(", ", folders.Select(f => $"„{Path.GetFileName(f.Path)}“"))}. Vorgeschlagen ist der erste."),
            folders.Select(f => f.Path).ToList())
    };

    private static bool? HasSameNfo(TitleInfo title, Folder folder) =>
        folder.Nfo is { } nfo ? HasSameId(title, nfo.TmdbId, nfo.ImdbId, nfo.TvdbId) : null;

    /// <summary><c>null</c>, wenn sich keine gemeinsame ID vergleichen lässt.</summary>
    private static bool? HasSameId(TitleInfo title, int? tmdbId, string? imdbId, int? tvdbId)
    {
        if (tmdbId != null) return tmdbId == title.TmdbId;
        if (imdbId != null && title.ImdbId != null) return imdbId.Equals(title.ImdbId, StringComparison.OrdinalIgnoreCase);
        return tvdbId != null && title.TvdbId != null ? tvdbId == title.TvdbId : null;
    }

    /// <summary>
    /// Welche Folgen je Staffel in einem Serienordner liegen, aus den Staffelordnern und den Dateien direkt darin. Staffeln ohne
    /// Videos fehlen, denn auf ihnen wurde noch nichts fortgesetzt.
    /// </summary>
    /// <exception cref="IOException">Der Ordner ist nicht lesbar.</exception>
    public static IReadOnlyDictionary<int, IReadOnlySet<int>> ReadSeasons(string showFolder)
    {
        var seasons = new Dictionary<int, HashSet<int>>();
        if (Directory.Exists(showFolder))
        {
            foreach (var folder in Directory.EnumerateDirectories(showFolder).Where(d => GetSeason(Path.GetFileName(d)) != null)) Add(folder, GetSeason(Path.GetFileName(folder)));
            Add(showFolder, null);
        }

        return seasons.ToDictionary(s => s.Key, s => (IReadOnlySet<int>)s.Value);

        void Add(string folder, int? folderSeason)
        {
            foreach (var file in Directory.EnumerateFiles(folder).Where(FileService.IsVideo))
            {
                var name = MediaPathParser.Parse(Path.GetFileName(file), [Path.GetFileName(folder)]).Name;
                if (name.IsSample || name.IsExtra || (name.Season ?? folderSeason) is not { } season) continue;

                if (!seasons.TryGetValue(season, out var episodes)) seasons[season] = episodes = [];
                episodes.UnionWith(name.Episodes);
            }
        }
    }

    /// <summary>
    /// Der vorhandene Ordner einer Staffel, egal ob „Season 1“ oder „Staffel 01“. Liegen alle Folgen ohne Staffelordner
    /// direkt im Serienordner, ist es dieser. <c>null</c>, wenn ein Ordner anzulegen ist.
    /// </summary>
    public static string? FindSeasonFolder(string showFolder, int season)
    {
        if (!Directory.Exists(showFolder)) return null;

        var seasons = Directory.EnumerateDirectories(showFolder)
            .Select(d => (Path: d, Season: GetSeason(Path.GetFileName(d))))
            .Where(d => d.Season != null)
            .ToList();
        if (seasons.Where(d => d.Season == season).Select(d => d.Path).Order(StringComparer.Ordinal).FirstOrDefault() is { } existing) return existing;

        var isFlat = seasons.Count == 0 && Directory.EnumerateFiles(showFolder).Any(f => FileService.IsVideo(f));
        return isFlat ? showFolder : null;
    }

    /// <summary>
    /// Name für einen neuen Staffelordner im Stil der vorhandenen: Neben „Staffel 1“ entsteht „Staffel 2“ und nicht „Season 02“.
    /// <c>null</c>, wenn es kein Vorbild gibt. Für Specials gilt immer die Vorlage, denn „Staffel 0“ erkennt Jellyfin nicht.
    /// </summary>
    public static string? GetSeasonFolderLike(string showFolder, int season)
    {
        if (season == 0 || !Directory.Exists(showFolder)) return null;

        var model = Directory.EnumerateDirectories(showFolder).Select(d => Path.GetFileName(d))
            .Where(n => GetSeason(n) > 0)
            .Order(StringComparer.Ordinal)
            .FirstOrDefault();
        if (model == null) return null;

        var number = SeasonFolder().Match(model).Groups["number"];
        var text = season.ToString(number.Value.StartsWith('0') ? new string('0', number.Length) : "0");
        return model[..number.Index] + text + model[(number.Index + number.Length)..];
    }

    private static int? GetSeason(string folderName)
    {
        if (folderName.Equals("Specials", StringComparison.OrdinalIgnoreCase)) return 0;
        var match = SeasonFolder().Match(folderName);
        return match.Success ? int.Parse(match.Groups["number"].Value) : null;
    }

    [GeneratedRegex(@"^(?:(?:season|staffel|s)[\s._-]*(?<number>\d{1,4})|(?<number>\d{1,3})\.\s*staffel)$", RegexOptions.IgnoreCase)]
    private static partial Regex SeasonFolder();
}
