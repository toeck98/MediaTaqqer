using MediaTaqqer.Core.FileSystem;
using MediaTaqqer.Core.Media;
using MediaTaqqer.Core.Results;
using MediaTaqqer.Library.Compliance;
using MediaTaqqer.Library.History;
using MediaTaqqer.Library.MediaTools;
using MediaTaqqer.Library.Settings;

namespace MediaTaqqer.Library.Catalog;

/// <summary>Prüft und ändert die Spuren vorhandener Titel. Geprüft wird anhand des Verzeichnisses, ohne Dateien zu öffnen.</summary>
public sealed class LibraryTracks(
    LibraryCatalog catalog,
    LibraryScanner scanner,
    MkvComplianceService compliance,
    MkvToolService mkvTool,
    SettingsService settings,
    OperationHistory history)
{
    public async Task<ProfileSet> GetProfilesAsync(CancellationToken ct = default) =>
        new((await compliance.GetProfilesAsync(ct: ct)).Profiles, (await settings.GetSettingsAsync()).GetCategories(), catalog.GetTitleProfiles());

    /// <summary>Verstöße aller lesbaren Dateien eines Titels. Dateien ohne Verstoß sind dabei.</summary>
    public List<FileComplianceResult> Check(CatalogEntry entry, ProfileSet profiles)
    {
        var rules = profiles.Get(entry.Title).Rules;
        return entry.Files.Where(f => f.Details != null).Select(f => Check(f, rules, entry.Title.OriginalLanguage)).ToList();
    }

    private FileComplianceResult Check(CatalogFile file, List<ComplianceRule> rules, string? originalLanguage)
    {
        var baseName = Path.GetFileNameWithoutExtension(file.Path);
        var info = new MkvFileInfo { FilePath = file.Path, Duration = file.Details!.Duration ?? default, Tracks = [.. file.Details.Tracks] };
        var result = compliance.CheckFile(info, rules, file.Subtitles.Select(s => ExternalSubtitleParser.Parse(baseName, s)).ToList(), originalLanguage);

        // mkvpropedit ändert nur Matroska, bei MP4 und AVI bleibt es beim Hinweis
        if (!IsMatroska(file.Path)) foreach (var violation in result.Violations) (violation.IsAutoFixable, violation.FixEdits) = (false, []);
        return result;
    }

    public static bool IsMatroska(string path) => Path.GetExtension(path).Equals(".mkv", StringComparison.OrdinalIgnoreCase);

    /// <summary>Behebt, was sich über Spureigenschaften beheben lässt, und liest die Titel danach neu ein.</summary>
    public async Task<BatchResult> FixAsync(IReadOnlyCollection<long> titleIds, IProgress<int>? progress = null, CancellationToken ct = default)
    {
        var profiles = await GetProfilesAsync(ct);
        var entries = titleIds.Select(catalog.GetEntry).OfType<CatalogEntry>().ToList();
        var files = entries.SelectMany(e => Check(e, profiles)).Where(r => r.Violations.Any(v => v.IsAutoFixable)).ToList();
        if (files.Count == 0) return new BatchResult();

        BatchResult result;
        using (var recording = history.Begin($"Spuren korrigieren: {Describe(entries)}"))
        {
            result = await compliance.AutoFixAsync(files, progress, ct, recording);
        }

        await RescanAsync(entries);
        return result;
    }

    /// <summary>Spuren ohne Sprachangabe, zusammengefasst nach ihrer Position, denn die ist innerhalb einer Staffel meist gleich.</summary>
    public static List<UnnamedTracks> FindUnnamed(IEnumerable<CatalogFile> files) => files
        .Where(f => f.Details != null && IsMatroska(f.Path))
        .SelectMany(f => new[] { TrackType.Audio, TrackType.Subtitles }.SelectMany(type => f.Details!.Tracks
            .Where(t => t.Type == type)
            .Select((track, index) => (File: f, Track: track, Position: index + 1))))
        .Where(x => LanguageCodes.AreSame(x.Track.Language, LanguageCodes.Undefined))
        .GroupBy(x => (x.File.Season, x.Track.Type, x.Position))
        .OrderBy(g => g.Key.Season).ThenBy(g => g.Key.Type).ThenBy(g => g.Key.Position)
        .Select(g => new UnnamedTracks(g.Key.Season, g.Key.Type, g.Key.Position, g.Select(x => (x.File.Path, x.Track)).ToList()))
        .ToList();

    /// <summary>Trägt für die gewählten Spuren eine Sprache ein.</summary>
    public async Task<BatchResult> SetLanguagesAsync(
        CatalogEntry entry, IReadOnlyCollection<(UnnamedTracks Tracks, string Language)> choices, IProgress<int>? progress = null, CancellationToken ct = default)
    {
        var files = choices
            .SelectMany(c => c.Tracks.Items.Select(i => (i.Path, Edit: new TrackEdit { TrackId = i.Track.Id, TrackUid = i.Track.Uid, Property = "language", Value = c.Language })))
            .GroupBy(x => x.Path, x => x.Edit)
            .ToList();
        var result = new BatchResult();
        using (var recording = history.Begin($"Sprache setzen: {entry.Title.DisplayName}"))
        {
            for (var i = 0; i < files.Count; i++)
            {
                if (ct.IsCancellationRequested)
                {
                    result.WasCancelled = true;
                    break;
                }

                try
                {
                    // Eine begonnene Datei wird fertig geschrieben, ein Abbruch mittendrin könnte sie beschädigen
                    await mkvTool.ApplyBatchEditsAsync(files[i].Key, files[i], CancellationToken.None, recording);
                    result.SuccessCount++;
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or ExternalToolException)
                {
                    result.Errors.Add((files[i].Key, ex.Message));
                }

                progress?.Report((i + 1) * 100 / files.Count);
            }
        }

        await RescanAsync([entry]);
        return result;
    }

    private Task RescanAsync(IEnumerable<CatalogEntry> entries) => scanner.ScanTitlesAsync(entries.Select(e => (e.Title.Kind, e.Title.Path)).ToList());

    internal static string Describe(IReadOnlyList<CatalogEntry> entries) =>
        entries.Count <= 2 ? string.Join(", ", entries.Select(e => e.Title.DisplayName)) : $"{entries[0].Title.DisplayName} und {entries.Count - 1} weitere";
}

/// <param name="Position">Zählt je Art ab 1.</param>
public sealed record UnnamedTracks(int? Season, TrackType Type, int Position, IReadOnlyList<(string Path, MkvTrack Track)> Items);
