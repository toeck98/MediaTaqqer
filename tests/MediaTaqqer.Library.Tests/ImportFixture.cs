using MediaTaqqer.Core.FileSystem;
using MediaTaqqer.Core.Import;
using MediaTaqqer.Core.Media;
using MediaTaqqer.Core.Naming;
using MediaTaqqer.Library.Catalog;
using MediaTaqqer.Library.Compliance;
using MediaTaqqer.Library.Data;
using MediaTaqqer.Library.History;
using MediaTaqqer.Library.Import;
using MediaTaqqer.Library.MediaTools;
using MediaTaqqer.Library.Online;
using MediaTaqqer.Library.Settings;

namespace MediaTaqqer.Library.Tests;

internal sealed class MutableClock : TimeProvider
{
    public DateTimeOffset Now { get; set; } = new(2026, 6, 1, 12, 0, 0, TimeSpan.Zero);
    public override DateTimeOffset GetUtcNow() => Now;
}

/// <summary>Eingang, Bibliothek und ein kleiner TMDb-Bestand in einem temporären Ordner.</summary>
internal sealed class ImportFixture : IDisposable
{
    /// <summary>Liefert je Datei die im Test festgelegte Laufzeit, sonst 50 Minuten.</summary>
    private sealed class FakeDetailsReader() : MediaDetailsReader(null!, TestAccess.Everything)
    {
        public Dictionary<string, int> Minutes { get; } = [];
        public Dictionary<string, List<MkvTrack>> Tracks { get; } = [];
        public System.Collections.Concurrent.ConcurrentQueue<string> Reads { get; } = [];

        public override Task<MediaDetails?> ReadAsync(string filePath, CancellationToken ct = default)
        {
            Reads.Enqueue(Path.GetFileName(filePath));
            return Task.FromResult<MediaDetails?>(new MediaDetails
            {
                Duration = TimeSpan.FromMinutes(Minutes.GetValueOrDefault(Path.GetFileName(filePath), 50)),
                Width = filePath.Contains("2160p") ? 3840 : 1920,
                Height = filePath.Contains("2160p") ? 2160 : 1080,
                Tracks = Tracks.GetValueOrDefault(Path.GetFileName(filePath), []),
                AudioTrackCount = 1
            });
        }
    }

    private readonly AppDatabase _database;
    private readonly FakeDetailsReader _details = new();
    private readonly ImportPlanner _planner;
    private readonly ImportExecutor _executor;
    private readonly SettingsService _settings;
    private readonly MkvToolService _mkvTool;

    /// <param name="folderTimeout">So lange darf ein Zielordner zum Antworten brauchen.</param>
    public ImportFixture(TimeSpan? folderTimeout = null)
    {
        foreach (var folder in new[] { "eingang", "filme", "serien" }) Directory.CreateDirectory(Temp.Combine(folder));
        Inbox = new InboxSettings { Path = Temp.Combine("eingang") };

        _database = new AppDatabase(Temp.Combine("daten", AppDatabase.FileName));
        _settings = new SettingsService(Temp.Combine("daten", "settings.json"));
        ConfigureAsync(_ => { }).GetAwaiter().GetResult();

        var tmdb = Server.CreateService(_settings);
        var decisions = new ImportDecisions(_database);
        EpisodeResolver = new EpisodeResolver(tmdb, decisions);
        Decisions = decisions;
        var matcher = new TitleMatcher(tmdb, decisions);
        Analyzer = new ImportAnalyzer(new FileService(TestAccess.Everything), _details, matcher, EpisodeResolver, decisions);
        Catalog = new LibraryCatalog(_database);
        var access = Access = new TestAccess(Temp.Path);
        Scanner = new LibraryScanner(Catalog, _settings, new FileService(TestAccess.Everything), access, _details, matcher, EpisodeResolver, tmdb, Clock);

        var bin = new RecycleBin(access, TestAccess.Operations, Disks);
        _mkvTool = new MkvToolService(_settings, Processes, access);
        var transfer = new FileTransfer(access, TestAccess.Operations, Disks);
        History = new OperationHistory(_database, TestAccess.Operations, bin, transfer, Disks, _mkvTool);
        History.Initialize();
        _planner = new ImportPlanner(_settings, access, _details, Disks, bin, Catalog, matcher, EpisodeResolver) { FolderTimeout = folderTimeout ?? TimeSpan.FromSeconds(15) };
        _executor = new ImportExecutor(TestAccess.Operations, transfer, bin, Disks, History, access);
        Renamer = new TitleRenamer(_settings, Catalog, Scanner, new RenameService(TestAccess.Operations), TestAccess.Operations, History);
        Compliance = new MkvComplianceService(_mkvTool, new FileService(TestAccess.Everything), presetDirectory: Temp.Combine("daten", "presets"));
        Tracks = new LibraryTracks(Catalog, Scanner, Compliance, _mkvTool, _settings, History);
        Duplicates = new DuplicateAdvisor(Scanner, bin, History);
        Remuxer = new LibraryRemuxer(Catalog, Scanner, Tracks, _mkvTool, TestAccess.Operations, bin, Disks, History);
        Sessions = new InboxSessions(() => new InboxSession(Analyzer, _planner, _executor, Catalog, Scanner));
        Watcher = new InboxWatcher(_settings, TestAccess.Everything, Clock);
        Tmdb = tmdb;

        Server.BodyFor = TmdbData
            .AddShow(1, "Dark", 2017, new() { [1] = TmdbCatalog.Episodes(10), [2] = TmdbCatalog.Episodes(8), [3] = TmdbCatalog.Episodes(8) }, runtime: 50)
            .AddShow(2, "Haus des Geldes", 2017, new() { [1] = TmdbCatalog.Episodes(13) }, original: "La casa de papel", language: "es", others: ["Money Heist"])
            .AddShow(3, "Das Büro", 2005, new() { [0] = TmdbCatalog.Episodes(3), [1] = TmdbCatalog.Episodes(6) }, original: "The Office", popularity: 90)
            .AddShow(4, "The Office", 2001, new() { [1] = TmdbCatalog.Episodes(6) }, popularity: 20)
            .AddOrder("dvd", 1, 3, (0, [(1, 10)]), (1, [(1, 2), (1, 1), (2, 1)]), (2, [(1, 3)]))
            .AddOrder("absolut", 1, 2, (1, [(1, 1), (1, 2), (2, 5), (3, 1)]))
            .AddMovie(10, "Inception", 2010, runtime: 148)
            .AddMovie(11, "Die Verurteilten", 1994, original: "The Shawshank Redemption", runtime: 142)
            .AddMovie(12, "Dune", 1984, popularity: 20, runtime: 137)
            .AddMovie(13, "Dune", 2021, popularity: 80, runtime: 155)
            .AddMovie(14, "Dune Teil Eins", 2005, runtime: 100)
            .AddMovie(15, "Dune Buggy", 1995)
            .Answer;
    }

    /// <summary>Der Bestand hinter <see cref="Server"/>. Tests ergänzen ihn, z. B. um Übersetzungen.</summary>
    public TmdbCatalog TmdbData { get; } = new();
    public TempDirectory Temp { get; } = new();
    public StubTmdbServer Server { get; } = new();
    public ImportAnalyzer Analyzer { get; }
    public OperationHistory History { get; }
    public InboxSessions Sessions { get; }
    public InboxSession Session => Sessions.Get(Inbox.Path);
    public InboxWatcher Watcher { get; }
    public LibraryCatalog Catalog { get; }
    public LibraryScanner Scanner { get; }
    public TitleRenamer Renamer { get; }
    public MkvComplianceService Compliance { get; }
    public LibraryTracks Tracks { get; }
    public DuplicateAdvisor Duplicates { get; }
    public LibraryRemuxer Remuxer { get; }
    public FakeProcessRunner Processes { get; } = new();

    /// <summary>Legt die Spuren einer Datei fest, z. B. „audio:ger*“ für eine deutsche Standardspur und „sub:eng!“ für erzwungene Untertitel.</summary>
    public void SetTracks(string fileName, List<MkvTrack> tracks) => _details.Tracks[fileName] = tracks;

    /// <inheritdoc cref="SetTracks(string, List{MkvTrack})"/>
    public void SetTracks(string fileName, params string[] tracks) => _details.Tracks[fileName] = tracks.Select((t, i) => new MkvTrack
    {
        Id = i + 1, Uid = (ulong)(100 + i), Type = t.StartsWith("audio") ? TrackType.Audio : TrackType.Subtitles,
        Language = t.Split(':')[1].TrimEnd('*', '!'), IsDefault = t.Contains('*'), IsForced = t.Contains('!'), Channels = t.StartsWith("audio") ? 2 : null
    }).ToList();
    public MutableClock Clock { get; } = new();

    /// <summary>Namen der Dateien, die seit dem letzten Aufruf geöffnet wurden.</summary>
    public List<string> TakeReads()
    {
        var reads = _details.Reads.Order(StringComparer.Ordinal).ToList();
        _details.Reads.Clear();
        return reads;
    }
    public TMDbService Tmdb { get; }
    public EpisodeResolver EpisodeResolver { get; }
    public ImportDecisions Decisions { get; }
    public SettingsService Settings => _settings;
    public InboxSettings Inbox { get; }

    public TestAccess Access { get; }

    /// <summary>Zu Beginn liegt alles auf einem Laufwerk.</summary>
    public FakeDisks Disks { get; } = new();

    /// <summary>Legt einen Ordner an, der ein eigenes Laufwerk ist.</summary>
    public string AddDisk(string folder, long? freeBytes = FakeDisks.Plenty, long? totalBytes = null)
    {
        var path = Temp.Combine(folder.Split('/'));
        Directory.CreateDirectory(path);
        Disks.Add(path, freeBytes, totalBytes: totalBytes);
        return path;
    }

    /// <summary>Film- und Serienordner liegen auf anderen Laufwerken als der Eingang.</summary>
    public void SeparateLibrary(long? freeBytes = FakeDisks.Plenty)
    {
        AddDisk("filme", freeBytes);
        AddDisk("serien", freeBytes);
    }

    public Task ConfigureAsync(Action<AppSettings> change)
    {
        var settings = new AppSettings
        {
            TmdbApiKey = "key",
            Libraries =
            [
                new LibrarySettings { Kind = MediaKind.Movie, Path = Temp.Combine("filme") },
                new LibrarySettings { Kind = MediaKind.Show, Path = Temp.Combine("serien") }
            ]
        };
        change(settings);
        return _settings.SaveSettingsAsync(settings);
    }

    /// <summary>Legt eine Datei in den Eingang, alt genug, um als fertig zu gelten.</summary>
    public string Add(string path, int? minutes = null, string? content = null)
    {
        var fullPath = Temp.CreateFile(Path.Combine("eingang", path), content ?? path);
        File.SetLastWriteTime(fullPath, new DateTime(2020, 1, 1));
        if (minutes != null) _details.Minutes[Path.GetFileName(path)] = minutes.Value;
        return fullPath;
    }

    public async Task<List<ImportItem>> AnalyzeAsync() => (await Analyzer.AnalyzeAsync(Inbox.Path)).Items;

    public async Task<List<ImportPlanItem>> PlanAsync(ExistingFileChoice choice = ExistingFileChoice.Ask) =>
        await PlanAsync((await AnalyzeAsync()).Select(i => new ImportSelection(i, choice)));

    public Task<List<ImportPlanItem>> PlanAsync(IEnumerable<ImportSelection> selections) => _planner.PlanAsync(selections.ToList(), Inbox, new LibrarySnapshot());

    public Task<List<ImportFileResult>> ExecuteAsync(IReadOnlyList<ImportPlanItem> plan, IProgress<int>? progress = null, CancellationToken ct = default) =>
        _executor.ExecuteAsync(plan, Inbox, progress, ct);

    /// <summary>Alle Dateien unter einem Ordner, mit „/“ als Trenner. Auf eigenen Laufwerken liegt der Papierkorb mit darin.</summary>
    public List<string> FilesIn(string folder, bool withRecycleBins = false) => !Directory.Exists(Temp.Combine(folder))
        ? []
        : Directory.GetFiles(Temp.Combine(folder), "*", SearchOption.AllDirectories)
            .Select(f => Path.GetRelativePath(Temp.Combine(folder), f).Replace('\\', '/'))
            .Where(f => withRecycleBins || !f.Split('/').Contains(RecycleBin.FolderName))
            .Order(StringComparer.Ordinal).ToList();

    /// <summary>Namen der Dateien in den Papierkörben aller Laufwerke.</summary>
    public List<string> Discarded => FilesIn(".", withRecycleBins: true)
        .Where(f => f.Split('/').Contains(RecycleBin.FolderName))
        .Select(f => f.Split('/')[^1])
        .Where(f => f != ".ignore")
        .ToList();

    public void Dispose()
    {
        Watcher.Dispose();
        _database.Dispose();
        Temp.Dispose();
    }
}
