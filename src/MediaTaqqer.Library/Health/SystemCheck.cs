using MediaTaqqer.Core.FileSystem;
using MediaTaqqer.Library.Jellyfin;
using MediaTaqqer.Library.MediaTools;
using MediaTaqqer.Library.Online;
using MediaTaqqer.Library.Settings;

namespace MediaTaqqer.Library.Health;

public enum CheckState
{
    Ok,

    /// <summary>Nicht eingerichtet, aber auch nicht nötig.</summary>
    Info,
    Warning,
    Error
}

/// <summary>Ein Punkt der Systemprüfung. <paramref name="Message"/> ist für die Anzeige gedacht.</summary>
public sealed record SystemCheckItem(string Name, CheckState State, string Message);

/// <summary>Prüft, ob alles da ist, was MediaTaqqer zum Arbeiten braucht. Das letzte Ergebnis bleibt für die Oberfläche stehen.</summary>
public sealed class SystemCheck(
    IFileAccessPolicy policy,
    DiskSpace diskSpace,
    IProcessRunner processRunner,
    MkvToolService mkvTools,
    MetadataService metadata,
    SettingsService settingsService,
    TMDbService tmdb,
    JellyfinClient jellyfin,
    string dataDirectory)
{
    /// <summary>Darunter warnt die Prüfung. Eine einzelne Folge in 4K passt dann oft schon nicht mehr.</summary>
    public const long LowSpace = 10L * 1024 * 1024 * 1024;

    private static readonly TimeSpan ToolTimeout = TimeSpan.FromSeconds(20);

    private readonly SemaphoreSlim _lock = new(1, 1);

    /// <summary>So lange darf ein Ordner zum Antworten brauchen. Ein weggebrochenes Netzlaufwerk blockiert sonst endlos.</summary>
    public TimeSpan FolderTimeout { get; init; } = TimeSpan.FromSeconds(15);

    /// <summary>Letztes Ergebnis, <c>null</c> vor der ersten Prüfung.</summary>
    public IReadOnlyList<SystemCheckItem>? Latest { get; private set; }

    public event Action? OnChanged;

    public async Task<IReadOnlyList<SystemCheckItem>> RunAsync(CancellationToken ct = default)
    {
        IReadOnlyList<SystemCheckItem> items;
        await _lock.WaitAsync(ct);
        try
        {
            var groups = await Task.WhenAll(CheckToolsAsync(ct), CheckRootsAsync(ct), CheckCategoriesAsync(ct), CheckDataDirectoryAsync(ct), CheckTmdbAsync(ct), CheckJellyfinAsync(ct));
            Latest = items = groups.SelectMany(g => g).ToList();
        }
        finally
        {
            _lock.Release();
        }

        OnChanged?.Invoke();
        return items;
    }

    private async Task<List<SystemCheckItem>> CheckToolsAsync(CancellationToken ct) =>
    [
        await CheckToolAsync("mkvmerge", await mkvTools.GetMkvMergePathAsync(), "--version", CheckState.Error, "MKV-Dateien lassen sich nicht lesen", ct),
        await CheckToolAsync("mkvpropedit", await mkvTools.GetMkvPropEditPathAsync(), "--version", CheckState.Error, "MKV-Spuren lassen sich nicht ändern", ct),
        await CheckToolAsync("ExifTool", await metadata.GetExifToolPathAsync(), "-ver", CheckState.Warning, "Zeitstempel in MP4-Dateien lassen sich nicht ändern", ct)
    ];

    private async Task<SystemCheckItem> CheckToolAsync(
        string name, string path, string versionArgument, CheckState stateIfMissing, string consequence, CancellationToken ct)
    {
        try
        {
            var result = await processRunner.RunAsync(path, [versionArgument], ToolTimeout, ct);
            return result.ExitCode == 0
                ? new SystemCheckItem(name, CheckState.Ok, ShortenVersion(result.StdOut))
                : new SystemCheckItem(name, stateIfMissing, $"Startet nicht richtig (Code {result.ExitCode}). {consequence}.");
        }
        catch (ExternalToolException)
        {
            return new SystemCheckItem(name, stateIfMissing, $"Nicht gefunden. {consequence}.");
        }
    }

    /// <summary>Aus „mkvmerge v92.0 ('Everglow') 64-bit“ wird „v92.0“, ExifTool nennt nur die Nummer.</summary>
    private static string ShortenVersion(string output)
    {
        var words = output.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        var version = words.FirstOrDefault(w => char.IsAsciiDigit(w.TrimStart('v')[..1].FirstOrDefault()));
        return version == null ? "Bereit" : $"Version {version.TrimStart('v')}";
    }

    private async Task<List<SystemCheckItem>> CheckRootsAsync(CancellationToken ct)
    {
        if (policy.Roots.Count == 0)
        {
            return [new SystemCheckItem("Freigaben", CheckState.Warning, "Es ist noch kein Ordner freigegeben.")];
        }

        return [.. await Task.WhenAll(policy.Roots.Select(root => CheckFolderAsync($"Freigabe „{root.Name}“", () => CheckRoot(root), ct)))];
    }

    /// <summary>Ein Punkt je Kategorie mit Zielordnern. Den freien Platz nennen schon die Freigaben.</summary>
    private async Task<List<SystemCheckItem>> CheckCategoriesAsync(CancellationToken ct)
    {
        var settings = await settingsService.GetSettingsAsync();
        var categories = settings.GetCategories();
        var reserve = settings.Placement.ToReserve();
        var results = new List<SystemCheckItem>();

        foreach (var category in categories.GetUsable())
        {
            var paths = categories.GetFolders().Where(f => f.Category == category).Select(f => f.Path).Distinct().ToList();
            var folders = await Task.WhenAll(paths.Select(path => CheckFolderAsync(policy.ToDisplayPath(path), () => CheckTargetFolder(path), ct)));
            var problems = folders.Where(f => f.State >= CheckState.Warning).ToList();
            var state = folders.Max(f => f.State);
            var notes = problems.Select(p => $"{p.Name}: {p.Message}").ToList();

            if (paths.Count > 1)
            {
                var volumes = await Task.Run(() => diskSpace.GetVolumes(paths), ct).WaitAsync(FolderTimeout, ct);
                var paired = paths.Zip(volumes).ToList();
                var withSpace = paired.Where(p => p.Second.FreeBytes != null).ToList();
                if (withSpace.Count > 0)
                {
                    var belowReserve = withSpace.Where(p => p.Second.FreeBytes!.Value < reserve.GetBytes(p.Second.TotalBytes)).ToList();
                    if (belowReserve.Count == withSpace.Count)
                    {
                        state = state < CheckState.Warning ? CheckState.Warning : state;
                        notes.Add($"Für neue {category.Name} ist auf keiner Platte die Reserve frei.");
                    }
                    else if (belowReserve.Count > 0)
                    {
                        state = state < CheckState.Info ? CheckState.Info : state;
                        notes.Add($"{belowReserve.Count} {(belowReserve.Count == 1 ? "Platte liegt" : "Platten liegen")} unter der Reserve.");
                    }
                }

                var duplicates = paired.Where(p => p.Second.Id != null).GroupBy(p => p.Second.Id).Any(g => g.Count() > 1);
                if (duplicates)
                {
                    state = state < CheckState.Info ? CheckState.Info : state;
                    notes.Add("Zwei Zielordner liegen auf derselben Platte.");
                }
            }

            results.Add(new SystemCheckItem(
                $"Kategorie „{category.Name}“",
                state,
                notes.Count > 0 ? string.Join(" ", notes)
                : folders.Length == 1 ? "Der Zielordner ist bereit" : $"Alle {folders.Length} Zielordner sind bereit"));
        }

        return results;
    }

    private (CheckState, string) CheckTargetFolder(string path)
    {
        // Gefragt ist, ob darin etwas entstehen darf: Der Ordner einer Freigabe selbst wäre immer abgelehnt
        var denial = policy.GetDenialReason(Path.Combine(path, "Titel"), FileAccessKind.Write);
        if (policy.GetDenialReason(path, FileAccessKind.Read) != null) return (CheckState.Warning, $"{denial}.");
        if (!Directory.Exists(path)) return (CheckState.Error, "Der Ordner fehlt. Ist das Laufwerk verbunden?");
        if (denial != null) return (CheckState.Warning, $"{denial}. Neues lässt sich dort nicht einsortieren.");

        return GetWriteProblem(path) is { } problem
            ? (CheckState.Warning, $"Keine Schreibrechte, Neues lässt sich dort nicht einsortieren: {problem}.")
            : (CheckState.Ok, string.Empty);
    }

    private async Task<List<SystemCheckItem>> CheckDataDirectoryAsync(CancellationToken ct) =>
    [
        await CheckFolderAsync("Einstellungen und Verlauf", () => GetWriteProblem(dataDirectory) is { } problem
            ? (CheckState.Error, $"Der Datenordner ist nicht beschreibbar: {problem}")
            : DescribeSpace(dataDirectory, DiskSpace.Reserve), ct)
    ];

    private async Task<SystemCheckItem> CheckFolderAsync(string name, Func<(CheckState State, string Message)> check, CancellationToken ct)
    {
        try
        {
            var (state, message) = await Task.Run(check, ct).WaitAsync(FolderTimeout, ct);
            return new SystemCheckItem(name, state, message);
        }
        catch (TimeoutException)
        {
            return new SystemCheckItem(name, CheckState.Error, "Der Ordner antwortet nicht. Ist das Netzlaufwerk verbunden?");
        }
    }

    private (CheckState, string) CheckRoot(FileRoot root)
    {
        if (!root.IsAvailable) return (CheckState.Error, "Der Ordner ist nicht erreichbar. Ist das Laufwerk verbunden?");
        if (root.ReadOnly) return (CheckState.Ok, "Schreibgeschützt freigegeben");

        if (GetWriteProblem(root.FullPath) is { } problem)
        {
            return (CheckState.Warning, $"Keine Schreibrechte, Dateien lassen sich nur ansehen: {problem}");
        }

        var recycleBin = Path.Combine(root.FullPath, RecycleBin.FolderName);
        if (Directory.Exists(recycleBin) && GetWriteProblem(recycleBin) is { } binProblem)
        {
            return (CheckState.Warning, $"Der Papierkorb ist nicht beschreibbar: {binProblem}");
        }

        return DescribeSpace(root.FullPath, LowSpace);
    }

    private (CheckState, string) DescribeSpace(string path, long minimum)
    {
        if (diskSpace.GetFreeBytes(path) is not { } free) return (CheckState.Ok, "Beschreibbar");

        return free < minimum
            ? (CheckState.Warning, $"Der Platz wird knapp: {FileSizeText.Format(free)} frei")
            : (CheckState.Ok, $"{FileSizeText.Format(free)} frei");
    }

    /// <summary>Nur ein echter Schreibversuch erfasst Rechte, schreibgeschützt eingehängte Laufwerke und Netzfreigaben gleichermaßen.</summary>
    private static string? GetWriteProblem(string folder)
    {
        try
        {
            var probe = Path.Combine(folder, $".mediataqqer-test-{Guid.NewGuid():N}");
            using var stream = new FileStream(probe, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1, FileOptions.DeleteOnClose);
            return null;
        }
        catch (UnauthorizedAccessException)
        {
            return "Zugriff verweigert";
        }
        catch (IOException ex)
        {
            // Der Text des Systems enthält den vollen Pfad, der nicht in die Oberfläche gehört
            return ex is DirectoryNotFoundException ? "Ordner fehlt" : "Schreiben fehlgeschlagen";
        }
    }

    private async Task<List<SystemCheckItem>> CheckTmdbAsync(CancellationToken ct)
    {
        const string name = "TMDb";
        var settings = await settingsService.GetSettingsAsync();
        if (string.IsNullOrWhiteSpace(settings.TmdbApiKey))
        {
            return [new SystemCheckItem(name, CheckState.Info, "Kein API-Key eingetragen. Die Suche nach Titeln und Folgen ist aus.")];
        }

        try
        {
            await tmdb.CheckApiKeyAsync(settings.TmdbApiKey, ct);
            return [new SystemCheckItem(name, CheckState.Ok, "Erreichbar, der API-Key gilt")];
        }
        catch (TmdbException ex)
        {
            return [new SystemCheckItem(name, CheckState.Warning, ex.Message)];
        }
    }

    /// <summary>Ohne Jellyfin geht alles andere auch, deshalb erscheint es nur, wenn es eingerichtet ist.</summary>
    private async Task<List<SystemCheckItem>> CheckJellyfinAsync(CancellationToken ct)
    {
        const string name = "Jellyfin";
        var settings = (await settingsService.GetSettingsAsync()).Jellyfin;
        if (!settings.IsConfigured) return [];

        try
        {
            var info = await jellyfin.GetInfoAsync(settings, ct);
            return [new SystemCheckItem(name, CheckState.Ok, $"Erreichbar, Version {info.Version}")];
        }
        catch (JellyfinException ex)
        {
            return [new SystemCheckItem(name, CheckState.Warning, ex.Message)];
        }
    }
}
