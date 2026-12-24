using MediaTaqqer.Core.FileSystem;
using MediaTaqqer.Core.Media;
using MediaTaqqer.Core.Results;
using MediaTaqqer.Library.History;
using MediaTaqqer.Library.MediaTools;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace MediaTaqqer.Library.Catalog;

/// <summary>
/// Schreibt MKV-Dateien neu, um Spuren zu entfernen, zu sortieren oder Untertitel einzubetten. Die neue Datei entsteht neben
/// der alten und wird geprüft. Erst danach kommt das Original in den Papierkorb.
/// </summary>
public sealed class LibraryRemuxer(
    LibraryCatalog catalog,
    LibraryScanner scanner,
    LibraryTracks tracks,
    MkvToolService mkvTool,
    FileOperations fileOperations,
    RecycleBin recycleBin,
    DiskSpace diskSpace,
    OperationHistory history,
    ILogger<LibraryRemuxer>? logger = null)
{
    /// <summary>So weit darf die Laufzeit abweichen.</summary>
    private const double DurationTolerance = 0.005;

    private readonly ILogger _logger = logger ?? NullLogger<LibraryRemuxer>.Instance;

    /// <summary>Pläne für alle Dateien der Titel, bei denen sich etwas ändert.</summary>
    public async Task<List<(CatalogEntry Entry, RemuxPlan Plan)>> PlanAsync(IReadOnlyCollection<long> titleIds, RemuxOptions options, CancellationToken ct = default)
    {
        var profiles = await tracks.GetProfilesAsync(ct);
        return await Task.Run(() => titleIds
            .Select(catalog.GetEntry)
            .OfType<CatalogEntry>()
            .Where(e => e.Title.IsMatched && e.Title.OriginalLanguage != null) // Ohne Originalsprache ist nicht klar, was entbehrlich ist
            .SelectMany(e => e.Files.Where(f => f.Details != null && LibraryTracks.IsMatroska(f.Path)).Select(f => (Entry: e, Plan: Plan(e, f, profiles, options))))
            .Where(p => p.Plan.HasChanges)
            .ToList(), ct);
    }

    private static RemuxPlan Plan(CatalogEntry entry, CatalogFile file, ProfileSet profiles, RemuxOptions options)
    {
        var folder = Path.GetDirectoryName(file.Path)!;

        // Deutsch und die Originalsprache bleiben immer, davor steht die Sprache des Profils
        var languages = new[] { profiles.GetAudioLanguage(entry.Title), "de", entry.Title.OriginalLanguage! }.Select(LanguageCodes.Normalize).Distinct().ToList();
        var otherNames = entry.Files.Where(f => f.Path != file.Path && Path.GetDirectoryName(f.Path) == folder).Select(f => Path.GetFileNameWithoutExtension(f.Path)).ToList();
        var subtitles = file.Subtitles
            .Where(s => !otherNames.Any(o => o.Length > Path.GetFileNameWithoutExtension(file.Path).Length && SidecarMatcher.BelongsTo(o, s)))
            .Select(s => Path.Combine(folder, s));
        return RemuxPlanner.Create(file.Path, file.Details!.Tracks, languages, subtitles, options);
    }

    /// <summary>Führt die Pläne nacheinander aus. Jede Datei gelingt ganz, oder das Original bleibt.</summary>
    /// <param name="progress">Prozent, nach Bytes gerechnet.</param>
    public async Task<BatchResult> ExecuteAsync(IReadOnlyList<(CatalogEntry Entry, RemuxPlan Plan)> plans, IProgress<int>? progress = null, CancellationToken ct = default)
    {
        var result = new BatchResult();
        if (plans.Count == 0) return result;

        var entries = plans.Select(p => p.Entry).DistinctBy(e => e.Title.Id).ToList();
        var sizes = plans.Select(p => p.Entry.Files.First(f => f.Path == p.Plan.FilePath).SizeBytes).ToList();
        var total = Math.Max(1, sizes.Sum());
        long done = 0;
        using (var recording = history.Begin($"Spuren bereinigen: {LibraryTracks.Describe(entries)}"))
        {
            for (var i = 0; i < plans.Count; i++)
            {
                if (ct.IsCancellationRequested)
                {
                    result.WasCancelled = true;
                    break;
                }

                var before = done;
                try
                {
                    await RemuxAsync(plans[i].Plan, sizes[i], recording, bytes => progress?.Report((int)((before + Math.Min(bytes, sizes[i])) * 100 / total)), ct);
                    result.SuccessCount++;
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested)
                {
                    result.WasCancelled = true;
                    break;
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or ExternalToolException or System.Text.Json.JsonException)
                {
                    _logger.LogWarning(ex, "{File} ließ sich nicht neu schreiben", Path.GetFileName(plans[i].Plan.FilePath));
                    result.Errors.Add((plans[i].Plan.FilePath, ex.Message));
                }

                done += sizes[i];
                progress?.Report((int)(done * 100 / total));
            }
        }

        await scanner.ScanTitlesAsync(entries.Select(e => (e.Title.Kind, e.Title.Path)).ToList(), CancellationToken.None);
        return result;
    }

    private async Task RemuxAsync(RemuxPlan plan, long expectedBytes, OperationRecording recording, Action<long> report, CancellationToken ct)
    {
        var source = plan.FilePath;
        var file = new FileInfo(source);
        if (!file.Exists || file.Length != expectedBytes || plan.Embed.Any(s => !File.Exists(s.Path))) throw new IOException("Die Dateien haben sich seit dem Einlesen geändert. Bitte neu einlesen.");

        var before = await mkvTool.GetFileInfoAsync(source, ct);
        if (!before.Tracks.Select(Identify).SequenceEqual(plan.Source.Select(Identify))) throw new IOException("Die Spuren haben sich seit dem Einlesen geändert. Bitte neu einlesen.");
        if (before.Duration <= TimeSpan.Zero) throw new IOException("Die Laufzeit ist unbekannt, das Ergebnis ließe sich nicht prüfen.");

        var part = GetFreePartPath(source);
        if (diskSpace.GetProblem([new PlannedTransfer(source, part, expectedBytes)], alwaysCopies: true) is { } problem) throw new IOException(problem);

        // Beim Zurücknehmen kommt die neue Datei in den Papierkorb und das Original zurück
        var changeId = recording.Begin(new FileChange(ChangeKind.CopyFile, source, part));
        try
        {
            await WriteAsync(plan, part, report, ct);
            EnsureMatches(plan, before, await mkvTool.GetFileInfoAsync(part, ct));
            KeepAttributes(file, part);
        }
        catch
        {
            DeletePart(part);
            recording.Discard(changeId);
            throw;
        }

        recording.Complete(changeId);
        try
        {
            await Task.Run(() => Swap(plan, part, recording), CancellationToken.None);
        }
        catch
        {
            DeletePart(part);
            if (!File.Exists(part)) recording.Discard(changeId);
            throw;
        }
    }

    private static (int, TrackType, string) Identify(MkvTrack track) => (track.Id, track.Type, LanguageCodes.Normalize(track.Language));

    /// <summary>mkvmerge meldet seinen Fortschritt erst am Ende, die wachsende Datei verrät ihn vorher.</summary>
    private async Task WriteAsync(RemuxPlan plan, string part, Action<long> report, CancellationToken ct)
    {
        var writing = mkvTool.RemuxAsync(plan, part, ct);
        while (await Task.WhenAny(writing, Task.Delay(TimeSpan.FromSeconds(1), CancellationToken.None)) != writing)
        {
            var current = new FileInfo(part);
            if (current.Exists) report(current.Length);
        }

        await writing;
    }

    /// <exception cref="IOException">Das Ergebnis entspricht nicht dem Plan.</exception>
    internal static void EnsureMatches(RemuxPlan plan, MkvFileInfo before, MkvFileInfo after)
    {
        var ratio = after.Duration / before.Duration;
        if (Math.Abs(ratio - 1) > DurationTolerance) throw new IOException($"Die neue Datei ist {after.Duration:hh\\:mm\\:ss} lang statt {before.Duration:hh\\:mm\\:ss}. Das Original bleibt.");

        var expected = plan.Keep.Select(t => (t.Type, LanguageCodes.Normalize(t.Language), (string?)t.CodecFriendly))
            .Concat(plan.Embed.Select(s => (TrackType.Subtitles, LanguageCodes.Normalize(s.Language), (string?)null)))
            .ToList();
        var actual = after.Tracks.Select(t => (t.Type, LanguageCodes.Normalize(t.Language), t.CodecFriendly)).ToList();
        var isSame = expected.Count == actual.Count
                     && expected.Zip(actual).All(p => p.First.Item1 == p.Second.Item1 && p.First.Item2 == p.Second.Item2 && (p.First.Item3 == null || p.First.Item3 == p.Second.Item3));
        if (!isSame) throw new IOException("Die Spuren der neuen Datei entsprechen nicht dem Plan. Das Original bleibt.");
    }

    /// <summary>Tauscht die geprüfte Datei gegen das Original. Scheitert ein Schritt, liegt danach alles wieder am alten Platz.</summary>
    private void Swap(RemuxPlan plan, string part, OperationRecording recording)
    {
        var undo = new Stack<(long ChangeId, string Binned, string Original)>();
        try
        {
            foreach (var path in plan.Embed.Select(s => s.Path).Prepend(plan.FilePath))
            {
                var id = 0L;
                var binned = recycleBin.Discard(path, new CapturingJournal(recording, i => id = i));
                undo.Push((id, binned, path));
            }

            fileOperations.MoveFile(part, plan.FilePath, recording);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            while (undo.TryPop(out var step))
            {
                // Misslingt auch das, steht der Schritt noch im Verlauf und lässt sich dort zurücknehmen
                fileOperations.MoveFile(step.Binned, step.Original);
                recording.Discard(step.ChangeId);
            }

            throw;
        }
    }

    private static string GetFreePartPath(string source)
    {
        var part = source + FileTransfer.PartSuffix;
        for (var i = 2; File.Exists(part); i++) part = $"{source}{FileTransfer.PartSuffix}{i}";
        return part;
    }

    /// <summary>Die Datei ist inhaltlich dieselbe: Medienserver sollen sie weiter lesen dürfen und nicht für neu halten.</summary>
    private static void KeepAttributes(FileInfo source, string part)
    {
        try
        {
            if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(part, source.UnixFileMode);
            File.SetLastWriteTimeUtc(part, source.LastWriteTimeUtc);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Manche Netzlaufwerke erlauben das nicht
        }
    }

    private void DeletePart(string part)
    {
        try
        {
            File.Delete(part);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.LogWarning(ex, "Die unfertige Datei {File} ließ sich nicht entfernen", part);
        }
    }
}
