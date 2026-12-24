using MediaTaqqer.Core.Import;
using MediaTaqqer.Core.Parsing;

namespace MediaTaqqer.Library.Catalog;

/// <summary>Mehrere Dateien mit demselben Inhalt.</summary>
/// <param name="Season">Bei Filmen <c>null</c>.</param>
public sealed record Duplicate(int? Season, int? Episode, IReadOnlyList<CatalogFile> Files);

/// <summary>Auswertungen des Verzeichnisses. Lesen weder Dateien noch Netz.</summary>
public static class LibraryReports
{
    /// <summary>Folgen, die schon ausgestrahlt sind, aber fehlen. Specials zählen nicht, sie fehlen fast immer.</summary>
    public static List<CatalogEpisode> GetMissingEpisodes(CatalogEntry entry, DateTime today)
    {
        if (entry.Title.Kind != MediaKind.Show || !entry.Title.IsMatched) return [];

        var present = GetPresentEpisodes(entry);
        return entry.Episodes
            .Where(e => e.Season > 0 && e.AirDate <= today.Date && !present.Contains((e.Season, e.Number)))
            .ToList();
    }

    public static HashSet<(int Season, int Number)> GetPresentEpisodes(CatalogEntry entry) =>
        entry.Files.Where(f => f.Season != null).SelectMany(f => f.Episodes.Select(e => (f.Season!.Value, e))).ToHashSet();

    public static List<Duplicate> GetDuplicates(CatalogEntry entry)
    {
        if (entry.Title.Kind == MediaKind.Movie)
        {
            // CD1 und CD2 ergänzen sich, zwei gleiche Teile nicht
            return entry.Files.GroupBy(f => f.DiscNumber).Where(g => g.Count() > 1).Select(g => new Duplicate(null, null, g.ToList())).ToList();
        }

        return entry.Files
            .Where(f => f.Season != null)
            .SelectMany(f => f.Episodes.Select(e => (f.Season, Episode: e, File: f)))
            .GroupBy(x => (x.Season, x.Episode), x => x.File)
            .Where(g => g.Count() > 1)
            .OrderBy(g => g.Key)
            .Select(g => new Duplicate(g.Key.Season, g.Key.Episode, g.ToList()))
            .ToList();
    }

    /// <summary>Dateien einer Serie, bei denen unklar ist, welche Folge sie enthalten, oder deren Folge TMDb nicht kennt.</summary>
    public static List<CatalogFile> GetUnknownFiles(CatalogEntry entry)
    {
        if (entry.Title.Kind != MediaKind.Show) return [];

        var known = entry.Episodes.Select(e => (e.Season, e.Number)).ToHashSet();
        return entry.Files
            .Where(f => f.Season == null || f.Episodes.Count == 0 || (entry.Title.IsMatched && f.Episodes.Any(e => !known.Contains((f.Season.Value, e)))))
            .ToList();
    }

    /// <summary>Trägt der Ordner eine ID, erkennt Jellyfin den Titel ohne Raten.</summary>
    public static bool HasIdInName(CatalogTitle title) => ReleaseNameParser.Parse(Path.GetFileName(title.Path)).HasId;
}
