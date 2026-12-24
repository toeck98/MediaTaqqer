using MediaTaqqer.Core.Import;
using MediaTaqqer.Core.Media;

namespace MediaTaqqer.Library.Catalog;

/// <summary>Ein Titel mit den Kennzahlen für Übersicht und Filter.</summary>
public sealed record TitleSummary
{
    public required CatalogTitle Title { get; init; }
    public int FileCount { get; init; }
    public long SizeBytes { get; init; }
    public int PresentEpisodes { get; init; }
    public int MissingEpisodes { get; init; }
    public int Duplicates { get; init; }
    public int UnknownFiles { get; init; }

    /// <summary>Andere Einträge mit demselben Titel, z. B. derselbe Film unter anderem Namen.</summary>
    public IReadOnlyList<CatalogTitle> SameTitle { get; init; } = [];
    public bool HasId { get; init; }

    /// <summary>Niedrigste Auflösung unter den Dateien, denn die fällt beim Ansehen auf.</summary>
    public int? Resolution { get; init; }

    /// <summary>Tonsprachen, die in jeder Datei vorkommen.</summary>
    public IReadOnlyList<string> AudioLanguages { get; init; } = [];

    public static List<TitleSummary> CreateAll(IReadOnlyList<CatalogEntry> entries, DateTime today)
    {
        var same = entries.Select(e => e.Title).Where(t => t.IsMatched).ToLookup(t => (t.Kind, t.TmdbId));
        return entries
            .Select(e => Create(e, today) with { SameTitle = e.Title.IsMatched ? same[(e.Title.Kind, e.Title.TmdbId)].Where(t => t.Id != e.Title.Id).ToList() : [] })
            .ToList();
    }

    private static TitleSummary Create(CatalogEntry entry, DateTime today)
    {
        var details = entry.Files.Select(f => f.Details).OfType<MediaDetails>().ToList();
        var languages = details.Select(d => d.Tracks.Where(t => t.Type == TrackType.Audio).Select(t => LanguageCodes.Normalize(t.Language)).ToHashSet()).ToList();
        return new TitleSummary
        {
            Title = entry.Title,
            FileCount = entry.Files.Count,
            SizeBytes = entry.Files.Sum(f => f.SizeBytes),
            PresentEpisodes = LibraryReports.GetPresentEpisodes(entry).Count(e => e.Season > 0),
            MissingEpisodes = LibraryReports.GetMissingEpisodes(entry, today).Count,
            Duplicates = LibraryReports.GetDuplicates(entry).Count,
            UnknownFiles = LibraryReports.GetUnknownFiles(entry).Count,
            HasId = LibraryReports.HasIdInName(entry.Title),
            Resolution = details.Min(d => d.Resolution),
            AudioLanguages = languages.Count == 0 ? [] : languages.Aggregate((a, b) => a.Intersect(b).ToHashSet()).Order(StringComparer.Ordinal).ToList()
        };
    }
}
