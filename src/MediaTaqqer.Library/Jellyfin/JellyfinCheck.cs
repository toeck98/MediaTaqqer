using MediaTaqqer.Core.Import;
using MediaTaqqer.Library.Catalog;
using MediaTaqqer.Library.Settings;

namespace MediaTaqqer.Library.Jellyfin;

public enum JellyfinFindingKind
{
    /// <summary>Jellyfin liest diesen Ordner der Bibliothek nicht ein.</summary>
    UnknownFolder,

    /// <summary>Jellyfin hält den Titel für einen anderen.</summary>
    WrongTitle,

    /// <summary>Jellyfin hat den Titel nicht bei TMDb gefunden.</summary>
    Unidentified,

    /// <summary>Jellyfin zeigt die Datei als andere oder gar nicht als Folge.</summary>
    WrongEpisode,

    /// <summary>Dateien der Bibliothek, die Jellyfin nicht kennt.</summary>
    Missing,

    /// <summary>Jellyfin zeigt Dateien, die es nicht mehr gibt.</summary>
    Stale
}

/// <summary>Eine Abweichung zwischen Bibliothek und Jellyfin.</summary>
/// <param name="Paths">Betroffene Dateien oder Ordner aus Sicht von MediaTaqqer.</param>
/// <param name="TitleId">Titel im Verzeichnis, falls es ihn dort gibt.</param>
/// <param name="ItemId">Eintrag in Jellyfin, falls es ihn dort gibt.</param>
public sealed record JellyfinFinding(JellyfinFindingKind Kind, string Title, string Message, IReadOnlyList<string> Paths, long? TitleId = null, string? ItemId = null)
{
    /// <summary>Hilft es, wenn Jellyfin die Pfade neu einliest?</summary>
    public bool CanReport => Kind is JellyfinFindingKind.Missing or JellyfinFindingKind.Stale;
}

/// <param name="TitleCount">So viele Titel wurden verglichen.</param>
public sealed record JellyfinReport(DateTimeOffset CreatedAt, int TitleCount, IReadOnlyList<JellyfinFinding> Findings);

/// <summary>Vergleicht die Bibliothek mit dem, was Jellyfin daraus gemacht hat. Ändert nichts.</summary>
public sealed class JellyfinCheck(SettingsService settingsService, JellyfinClient client, LibraryCatalog catalog)
{
    /// <summary>Letztes Ergebnis, bis zum Neustart.</summary>
    public JellyfinReport? Latest { get; private set; }

    /// <exception cref="JellyfinException">Jellyfin ist nicht erreichbar oder lehnt ab.</exception>
    public async Task<JellyfinReport> RunAsync(CancellationToken ct = default)
    {
        var settings = await settingsService.GetSettingsAsync();
        var folders = await client.GetFoldersAsync(settings.Jellyfin, ct);
        var items = await client.GetItemsAsync(settings.Jellyfin, ct);
        var mapper = new JellyfinPathMapper(settings.Jellyfin, settings.GetCategories());
        return Latest = await Task.Run(() =>
        {
            var entries = catalog.GetEntries();
            return new JellyfinReport(DateTimeOffset.Now, entries.Count, Compare(entries, folders, items, mapper, Path.Exists));
        }, ct);
    }

    internal static List<JellyfinFinding> Compare(
        IReadOnlyList<CatalogEntry> entries, IReadOnlyList<JellyfinFolder> folders, IReadOnlyList<JellyfinItem> items, JellyfinPathMapper mapper, Func<string, bool> exists)
    {
        var findings = new List<JellyfinFinding>();
        var locations = folders.SelectMany(f => f.Locations).ToList();
        var known = new List<string>();
        foreach (var (local, remote) in mapper.Folders)
        {
            var isKnown = locations.Any(l => JellyfinPathMapper.IsEqualOrBelow(remote, l) || JellyfinPathMapper.IsEqualOrBelow(l, remote));
            if (!exists(local)) continue; // Laufwerk nicht verbunden: Dann sähe alles in Jellyfin veraltet aus
            if (isKnown) known.Add(remote);
            else
            {
                findings.Add(new JellyfinFinding(
                    JellyfinFindingKind.UnknownFolder, Path.GetFileName(local),
                    $"Jellyfin hat keine Bibliothek mit dem Ordner „{remote}“. Stimmt die Pfadzuordnung in den Einstellungen?", [local]));
            }
        }

        var byPath = new Dictionary<string, JellyfinItem>();
        foreach (var item in items)
        {
            foreach (var path in item.Paths) byPath.TryAdd(JellyfinPathMapper.GetKey(path), item);
        }

        var byId = items.DistinctBy(i => i.Id).ToDictionary(i => i.Id);
        foreach (var entry in entries)
        {
            if (mapper.ToRemote(entry.Title.Path) is { } remote && known.Exists(k => JellyfinPathMapper.IsEqualOrBelow(remote, k)))
            {
                findings.AddRange(CompareTitle(entry, remote, mapper, byPath, byId));
            }
        }

        // Je Serie oder Film ein Eintrag, sonst füllt eine gelöschte Serie die ganze Liste
        var stale = items
            .Where(i => i.Type != JellyfinItemType.Series)
            .SelectMany(i => i.Paths.Select(p => (Item: i, Path: p)))
            .Where(x => known.Exists(k => JellyfinPathMapper.IsEqualOrBelow(x.Path, k)))
            .Select(x => (x.Item, Local: mapper.ToLocal(x.Path)!))
            .Where(x => !exists(x.Local))
            .GroupBy(x => x.Item.SeriesId ?? x.Item.Id);
        foreach (var group in stale)
        {
            var paths = group.Select(x => x.Local).ToList();
            var first = group.First().Item;
            findings.Add(new JellyfinFinding(
                JellyfinFindingKind.Stale, first.SeriesName ?? first.Name,
                paths.Count == 1 ? $"Jellyfin zeigt noch eine Datei, die es nicht mehr gibt: {Path.GetFileName(paths[0])}" : $"Jellyfin zeigt noch {paths.Count} Dateien, die es nicht mehr gibt.",
                paths, ItemId: group.Key));
        }

        return findings.OrderBy(f => f.Kind).ThenBy(f => f.Title, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    private static IEnumerable<JellyfinFinding> CompareTitle(
        CatalogEntry entry, string remote, JellyfinPathMapper mapper, Dictionary<string, JellyfinItem> byPath, Dictionary<string, JellyfinItem> byId)
    {
        var title = entry.Title;
        var files = entry.Files.Select(f => (File: f, Item: mapper.ToRemote(f.Path) is { } path ? byPath.GetValueOrDefault(JellyfinPathMapper.GetKey(path)) : null)).ToList();
        var missing = files.Where(f => f.Item == null).Select(f => f.File.Path).ToList();
        if (missing.Count > 0)
        {
            var message = missing.Count == files.Count ? "Jellyfin kennt den Titel noch nicht."
                : missing.Count == 1 ? $"Jellyfin kennt eine Datei nicht: {Path.GetFileName(missing[0])}"
                : $"Jellyfin kennt {missing.Count} von {files.Count} Dateien nicht.";
            yield return new JellyfinFinding(JellyfinFindingKind.Missing, title.DisplayName, message, missing, title.Id);
        }

        var found = files.Select(f => f.Item).OfType<JellyfinItem>().FirstOrDefault();
        var item = title.Kind == MediaKind.Movie ? found
            : byPath.GetValueOrDefault(JellyfinPathMapper.GetKey(remote)) ?? (found?.SeriesId is { } seriesId ? byId.GetValueOrDefault(seriesId) : null);
        if (item != null && title is { IsMatched: true, TmdbId: { } tmdbId } && item.TmdbId != tmdbId)
        {
            yield return item.TmdbId == null
                ? new JellyfinFinding(JellyfinFindingKind.Unidentified, title.DisplayName, "Jellyfin hat den Titel nicht erkannt und zeigt nur den Namen des Ordners.", [title.Path], title.Id, item.Id)
                : new JellyfinFinding(JellyfinFindingKind.WrongTitle, title.DisplayName, $"Jellyfin hält den Titel für „{item.Name}“ (TMDb {item.TmdbId} statt {tmdbId}).", [title.Path], title.Id, item.Id);
        }

        foreach (var (file, episode) in files)
        {
            if (episode is not { Type: JellyfinItemType.Episode } || file.Season == null || file.Episodes.Count == 0) continue;

            var expected = (file.Season, First: file.Episodes.Min(), Last: file.Episodes.Max());
            if (episode.Season == expected.Season && episode.Episode == expected.First && (episode.LastEpisode ?? episode.Episode) == expected.Last) continue;

            var actual = episode.Season == null || episode.Episode == null ? "keine Folge" : Format(episode.Season.Value, episode.Episode.Value, episode.LastEpisode ?? episode.Episode.Value);
            yield return new JellyfinFinding(
                JellyfinFindingKind.WrongEpisode, title.DisplayName,
                $"{file.FileName}: In Jellyfin {actual} statt {Format(expected.Season.Value, expected.First, expected.Last)}.", [file.Path], title.Id, episode.Id);
        }
    }

    private static string Format(int season, int first, int last) => $"S{season:00}E{first:00}{(last > first ? $"-E{last:00}" : string.Empty)}";
}
