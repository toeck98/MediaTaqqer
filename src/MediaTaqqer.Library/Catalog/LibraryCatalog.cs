using System.Globalization;
using System.Text.Json;
using MediaTaqqer.Core.Import;
using MediaTaqqer.Core.Media;
using MediaTaqqer.Library.Data;
using Microsoft.Data.Sqlite;

namespace MediaTaqqer.Library.Catalog;

/// <summary>
/// Verzeichnis der Bibliothek in der Datenbank. Die Dateien auf der Platte bleiben die Wahrheit: Das Verzeichnis lässt sich
/// jederzeit löschen und neu aufbauen. Nur Zuordnungen von Hand stehen getrennt davon und überleben das.
/// </summary>
public sealed class LibraryCatalog(AppDatabase database)
{
    internal static readonly IReadOnlyList<SchemaMigration> Migrations =
    [
        new("catalog", 1, """
            CREATE TABLE catalog_titles (
              id INTEGER PRIMARY KEY AUTOINCREMENT,
              kind TEXT NOT NULL,
              path TEXT NOT NULL UNIQUE,
              title TEXT NOT NULL,
              original_title TEXT NOT NULL,
              year INTEGER,
              original_language TEXT,
              tmdb_id INTEGER,
              imdb_id TEXT,
              tvdb_id INTEGER,
              poster_url TEXT,
              match_state TEXT NOT NULL,
              note TEXT,
              refreshed_utc TEXT
            );
            CREATE TABLE catalog_files (
              path TEXT PRIMARY KEY,
              title_id INTEGER NOT NULL REFERENCES catalog_titles (id) ON DELETE CASCADE,
              size INTEGER NOT NULL,
              modified_ticks INTEGER NOT NULL,
              season INTEGER,
              episodes TEXT NOT NULL,
              disc INTEGER,
              details TEXT,
              subtitles TEXT NOT NULL
            );
            CREATE INDEX ix_catalog_files_title ON catalog_files (title_id);
            CREATE TABLE catalog_episodes (
              title_id INTEGER NOT NULL REFERENCES catalog_titles (id) ON DELETE CASCADE,
              season INTEGER NOT NULL,
              number INTEGER NOT NULL,
              title TEXT NOT NULL,
              air_date TEXT,
              PRIMARY KEY (title_id, season, number)
            ) WITHOUT ROWID;
            CREATE TABLE catalog_manual_matches (path TEXT PRIMARY KEY, tmdb_id INTEGER NOT NULL);
            """),
        new("catalog", 2, "CREATE TABLE catalog_title_profiles (kind TEXT NOT NULL, tmdb_id INTEGER NOT NULL, profile TEXT NOT NULL, PRIMARY KEY (kind, tmdb_id));"),
        // Bleibt leer, wenn der Titel gerade nicht im Verzeichnis steht. Die Spalte darf leer sein, damit auch v2.5.0 noch schreiben kann
        new("catalog", 3, """
            ALTER TABLE catalog_manual_matches ADD COLUMN kind TEXT;
            UPDATE catalog_manual_matches SET kind = (SELECT t.kind FROM catalog_titles t WHERE t.path = catalog_manual_matches.path);
            """),
        // Bleibt bei vorhandenen Titeln leer, dann gelten sie als in der globalen Sprache geladen
        new("catalog", 4, "ALTER TABLE catalog_titles ADD COLUMN language TEXT;")
    ];

    private readonly Lazy<AppDatabase> _database = new(() =>
    {
        database.EnsureSchema(Migrations);
        return database;
    });

    /// <summary>Schreiben darf immer nur einer, sonst wartet SQLite auf sich selbst.</summary>
    private readonly Lock _writeLock = new();

    /// <summary>Etwas am Verzeichnis hat sich geändert. Kommt aus einem Hintergrund-Thread.</summary>
    public event Action? OnChanged;

    public void NotifyChanged() => OnChanged?.Invoke();

    public List<CatalogTitle> GetTitles()
    {
        using var connection = _database.Value.OpenConnection();
        return connection.Query($"{SelectTitles} ORDER BY title COLLATE NOCASE, year", ReadTitle);
    }

    /// <summary>Alle Titel mit Dateien und Folgen.</summary>
    public List<CatalogEntry> GetEntries()
    {
        using var connection = _database.Value.OpenConnection();
        using var transaction = connection.BeginTransaction(deferred: true); // alle drei Abfragen sehen denselben Stand
        var titles = connection.Query($"{SelectTitles} ORDER BY title COLLATE NOCASE, year", ReadTitle);
        var files = connection.Query($"{SelectFiles} ORDER BY path", ReadFile).ToLookup(f => f.TitleId, f => f.File);
        var episodes = connection.Query($"{SelectEpisodes} ORDER BY season, number", ReadEpisode).ToLookup(e => e.TitleId, e => e.Episode);
        return titles.Select(t => new CatalogEntry(t, files[t.Id].ToList(), episodes[t.Id].ToList())).ToList();
    }

    /// <summary>Alle Einträge zu einem Titel. Mehr als einer heißt, dass er doppelt vorhanden ist.</summary>
    public List<CatalogTitle> FindTitles(MediaKind kind, int tmdbId)
    {
        using var connection = _database.Value.OpenConnection();
        return connection.Query($"{SelectTitles} WHERE kind = $kind AND tmdb_id = $tmdb ORDER BY path", ReadTitle, ("$kind", kind.ToString()), ("$tmdb", tmdbId))
            .Where(t => t.IsMatched)
            .ToList();
    }

    public CatalogEntry? GetEntry(long titleId)
    {
        using var connection = _database.Value.OpenConnection();
        using var transaction = connection.BeginTransaction(deferred: true);
        return connection.Query($"{SelectTitles} WHERE id = $id", ReadTitle, ("$id", titleId)).FirstOrDefault() is { } title
            ? new CatalogEntry(
                title,
                connection.Query($"{SelectFiles} WHERE title_id = $id ORDER BY path", ReadFile, ("$id", titleId)).Select(f => f.File).ToList(),
                connection.Query($"{SelectEpisodes} WHERE title_id = $id ORDER BY season, number", ReadEpisode, ("$id", titleId)).Select(e => e.Episode).ToList())
            : null;
    }

    /// <summary>Speichert einen Titel mit seinen Dateien vollständig, was fehlt, verschwindet.</summary>
    /// <param name="episodes"><c>null</c> lässt die bekannten Folgen stehen.</param>
    public long Save(CatalogTitle title, IReadOnlyList<CatalogFile> files, IReadOnlyList<CatalogEpisode>? episodes)
    {
        lock (_writeLock)
        {
            using var connection = _database.Value.OpenConnection();
            using var transaction = connection.BeginTransaction();
            var id = connection.Scalar<long>(
                """
                INSERT INTO catalog_titles (kind, path, title, original_title, year, original_language, tmdb_id, imdb_id, tvdb_id, poster_url, match_state, note, refreshed_utc, language)
                VALUES ($kind, $path, $title, $original, $year, $language, $tmdb, $imdb, $tvdb, $poster, $state, $note, $refreshed, $titleLanguage)
                ON CONFLICT (path) DO UPDATE SET
                  kind = excluded.kind, title = excluded.title, original_title = excluded.original_title, year = excluded.year,
                  original_language = excluded.original_language, tmdb_id = excluded.tmdb_id, imdb_id = excluded.imdb_id, tvdb_id = excluded.tvdb_id,
                  poster_url = excluded.poster_url, match_state = excluded.match_state, note = excluded.note, refreshed_utc = excluded.refreshed_utc,
                  language = excluded.language
                RETURNING id
                """,
                ("$kind", title.Kind.ToString()), ("$path", title.Path), ("$title", title.Title), ("$original", title.OriginalTitle), ("$year", title.Year),
                ("$language", title.OriginalLanguage), ("$tmdb", title.TmdbId), ("$imdb", title.ImdbId), ("$tvdb", title.TvdbId), ("$poster", title.PosterUrl),
                ("$state", title.MatchState.ToString()), ("$note", title.Note), ("$refreshed", title.RefreshedAt?.ToString("o", CultureInfo.InvariantCulture)),
                ("$titleLanguage", title.Language));

            connection.Execute("DELETE FROM catalog_files WHERE title_id = $id", ("$id", id));
            foreach (var file in files)
            {
                connection.Execute(
                    """
                    INSERT OR REPLACE INTO catalog_files (path, title_id, size, modified_ticks, season, episodes, disc, details, subtitles)
                    VALUES ($path, $id, $size, $modified, $season, $episodes, $disc, $details, $subtitles)
                    """,
                    ("$path", file.Path), ("$id", id), ("$size", file.SizeBytes), ("$modified", file.ModifiedUtc.Ticks), ("$season", file.Season),
                    ("$episodes", string.Join(',', file.Episodes)), ("$disc", file.DiscNumber),
                    ("$details", file.Details == null ? null : JsonSerializer.Serialize(file.Details)), ("$subtitles", JsonSerializer.Serialize(file.Subtitles)));
            }

            if (episodes != null)
            {
                connection.Execute("DELETE FROM catalog_episodes WHERE title_id = $id", ("$id", id));
                foreach (var episode in episodes)
                {
                    connection.Execute(
                        "INSERT OR REPLACE INTO catalog_episodes (title_id, season, number, title, air_date) VALUES ($id, $season, $number, $title, $date)",
                        ("$id", id), ("$season", episode.Season), ("$number", episode.Number), ("$title", episode.Title),
                        ("$date", episode.AirDate?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)));
                }
            }

            transaction.Commit();
            return id;
        }
    }

    /// <summary>Der Ordner des Titels heißt jetzt anders. Eine Zuordnung von Hand gilt weiter, auch falls das Umbenennen zurückgenommen wird.</summary>
    public void ChangePath(CatalogTitle title, string newPath)
    {
        lock (_writeLock)
        {
            using var connection = _database.Value.OpenConnection();
            connection.Execute(
                """
                INSERT INTO catalog_manual_matches (path, tmdb_id, kind) SELECT $new, tmdb_id, kind FROM catalog_manual_matches WHERE path = $old
                ON CONFLICT (path) DO UPDATE SET tmdb_id = excluded.tmdb_id, kind = excluded.kind
                """,
                ("$new", newPath), ("$old", title.Path));
            connection.Execute("UPDATE OR REPLACE catalog_titles SET path = $new WHERE path = $old", ("$new", newPath), ("$old", title.Path));
        }
    }

    public void Remove(IEnumerable<long> titleIds)
    {
        lock (_writeLock)
        {
            using var connection = _database.Value.OpenConnection();
            using var transaction = connection.BeginTransaction();
            foreach (var id in titleIds) connection.Execute("DELETE FROM catalog_titles WHERE id = $id", ("$id", id));
            transaction.Commit();
        }
    }

    /// <summary>Vergisst das Verzeichnis. Zuordnungen von Hand bleiben.</summary>
    public void Clear()
    {
        lock (_writeLock)
        {
            using var connection = _database.Value.OpenConnection();
            connection.Execute("DELETE FROM catalog_titles");
        }

        NotifyChanged();
    }

    /// <summary>
    /// Zuordnung, die jemand für diesen Ordner von Hand festgelegt hat. TMDb zählt Serien und Filme getrennt, deshalb gilt sie nur
    /// für ihre Art. Ältere ohne Art gelten immer.
    /// </summary>
    public int? FindManualMatch(string path, MediaKind kind)
    {
        using var connection = _database.Value.OpenConnection();
        return (int?)connection.Scalar<long?>(
            "SELECT tmdb_id FROM catalog_manual_matches WHERE path = $path AND (kind IS NULL OR kind = $kind)", ("$path", path), ("$kind", kind.ToString()));
    }

    public void RememberManualMatch(string path, MediaKind kind, int tmdbId)
    {
        lock (_writeLock)
        {
            using var connection = _database.Value.OpenConnection();
            connection.Execute(
                """
                INSERT INTO catalog_manual_matches (path, tmdb_id, kind) VALUES ($path, $tmdb, $kind)
                ON CONFLICT (path) DO UPDATE SET tmdb_id = excluded.tmdb_id, kind = excluded.kind
                """,
                ("$path", path), ("$tmdb", tmdbId), ("$kind", kind.ToString()));
        }
    }

    /// <summary>Abweichende Profile einzelner Titel. Sie hängen an der ID und überleben Umbenennen und Neuaufbau.</summary>
    public Dictionary<(MediaKind Kind, int TmdbId), string> GetTitleProfiles()
    {
        using var connection = _database.Value.OpenConnection();
        return connection.Query("SELECT kind, tmdb_id, profile FROM catalog_title_profiles", r => (Key: (Enum.Parse<MediaKind>(r.GetString(0)), r.GetInt32(1)), Profile: r.GetString(2)))
            .ToDictionary(p => p.Key, p => p.Profile);
    }

    /// <param name="profile"><c>null</c> stellt die Vorgabe wieder her.</param>
    public void SetTitleProfile(MediaKind kind, int tmdbId, string? profile)
    {
        lock (_writeLock)
        {
            using var connection = _database.Value.OpenConnection();
            connection.Execute(
                profile == null
                    ? "DELETE FROM catalog_title_profiles WHERE kind = $kind AND tmdb_id = $tmdb"
                    : "INSERT INTO catalog_title_profiles (kind, tmdb_id, profile) VALUES ($kind, $tmdb, $profile) ON CONFLICT (kind, tmdb_id) DO UPDATE SET profile = excluded.profile",
                ("$kind", kind.ToString()), ("$tmdb", tmdbId), ("$profile", profile));
        }

        NotifyChanged();
    }

    private const string SelectTitles =
        "SELECT id, kind, path, title, original_title, year, original_language, tmdb_id, imdb_id, tvdb_id, poster_url, match_state, note, refreshed_utc, language FROM catalog_titles";

    private const string SelectFiles = "SELECT title_id, path, size, modified_ticks, season, episodes, disc, details, subtitles FROM catalog_files";
    private const string SelectEpisodes = "SELECT title_id, season, number, title, air_date FROM catalog_episodes";

    private static CatalogTitle ReadTitle(SqliteDataReader r) => new()
    {
        Id = r.GetInt64(0),
        Kind = Enum.Parse<MediaKind>(r.GetString(1)),
        Path = r.GetString(2),
        Title = r.GetString(3),
        OriginalTitle = r.GetString(4),
        Year = GetNumber(r, 5),
        OriginalLanguage = GetText(r, 6),
        TmdbId = GetNumber(r, 7),
        ImdbId = GetText(r, 8),
        TvdbId = GetNumber(r, 9),
        PosterUrl = GetText(r, 10),
        MatchState = Enum.Parse<TitleMatchState>(r.GetString(11)),
        Note = GetText(r, 12),
        RefreshedAt = GetText(r, 13) is { } refreshed ? DateTimeOffset.Parse(refreshed, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind) : null,
        Language = GetText(r, 14)
    };

    private static (long TitleId, CatalogFile File) ReadFile(SqliteDataReader r) => (r.GetInt64(0), new CatalogFile
    {
        Path = r.GetString(1),
        SizeBytes = r.GetInt64(2),
        ModifiedUtc = new DateTime(r.GetInt64(3), DateTimeKind.Utc),
        Season = GetNumber(r, 4),
        Episodes = r.GetString(5).Split(',', StringSplitOptions.RemoveEmptyEntries).Select(n => int.Parse(n, CultureInfo.InvariantCulture)).ToList(),
        DiscNumber = GetNumber(r, 6),
        Details = GetText(r, 7) is { } details ? JsonSerializer.Deserialize<MediaDetails>(details) : null,
        Subtitles = JsonSerializer.Deserialize<List<string>>(r.GetString(8)) ?? []
    });

    private static (long TitleId, CatalogEpisode Episode) ReadEpisode(SqliteDataReader r) => (r.GetInt64(0), new CatalogEpisode(
        r.GetInt32(1), r.GetInt32(2), r.GetString(3),
        GetText(r, 4) is { } date ? DateTime.ParseExact(date, "yyyy-MM-dd", CultureInfo.InvariantCulture) : null));

    private static string? GetText(SqliteDataReader r, int column) => r.IsDBNull(column) ? null : r.GetString(column);
    private static int? GetNumber(SqliteDataReader r, int column) => r.IsDBNull(column) ? null : r.GetInt32(column);
}
