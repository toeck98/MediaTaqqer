using System.Globalization;
using MediaTaqqer.Core.Import;
using MediaTaqqer.Core.Matching;
using MediaTaqqer.Core.Parsing;
using MediaTaqqer.Library.Data;

namespace MediaTaqqer.Library.Import;

/// <summary>
/// Merkt sich, welcher Titel zu einem gelesenen Namen gehört. Wer einmal bestätigt hat, dass „the.office.us“ die Serie mit der
/// ID 2316 ist, wird bei der nächsten Folge nicht wieder gefragt.
/// </summary>
public sealed class ImportDecisions(AppDatabase database)
{
    private static readonly IReadOnlyList<SchemaMigration> Migrations =
    [
        new("import", 1, """
            CREATE TABLE import_decisions (
              kind TEXT NOT NULL,
              name_key TEXT NOT NULL,
              year INTEGER NOT NULL,
              tmdb_id INTEGER NOT NULL,
              decided_utc TEXT NOT NULL,
              PRIMARY KEY (kind, name_key, year)
            );
            """)
    ];

    private readonly Lazy<AppDatabase> _database = new(() =>
    {
        database.EnsureSchema(Migrations);
        return database;
    });

    public int? Find(MediaKind kind, ReleaseName name)
    {
        var key = TitleComparer.GetKey(name.Title);
        if (key.Length == 0) return null;

        using var connection = _database.Value.OpenConnection();
        return (int?)connection.Scalar<long?>(
            "SELECT tmdb_id FROM import_decisions WHERE kind = $kind AND name_key = $key AND year = $year",
            ("$kind", kind.ToString()), ("$key", key), ("$year", name.Year ?? 0));
    }

    public void Remember(MediaKind kind, ReleaseName name, int tmdbId)
    {
        var key = TitleComparer.GetKey(name.Title);
        if (key.Length == 0) return;

        using var connection = _database.Value.OpenConnection();
        connection.Execute(
            """
            INSERT INTO import_decisions (kind, name_key, year, tmdb_id, decided_utc) VALUES ($kind, $key, $year, $id, $now)
            ON CONFLICT (kind, name_key, year) DO UPDATE SET tmdb_id = excluded.tmdb_id, decided_utc = excluded.decided_utc
            """,
            ("$kind", kind.ToString()), ("$key", key), ("$year", name.Year ?? 0), ("$id", tmdbId),
            ("$now", DateTimeOffset.UtcNow.ToString("o", CultureInfo.InvariantCulture)));
    }
}
