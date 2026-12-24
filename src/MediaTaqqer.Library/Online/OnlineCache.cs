using MediaTaqqer.Library.Data;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace MediaTaqqer.Library.Online;

/// <summary>
/// Merkt sich Antworten von Online-Quellen in <c>cache.db</c>. Die Datei darf jederzeit gelöscht werden, und kein Fehler
/// darin hält eine Anfrage auf: Im Zweifel wird einfach neu geladen.
/// </summary>
public sealed class OnlineCache : IDisposable
{
    public const string FileName = "cache.db";

    private const int CorruptFile = 11;
    private const int NotADatabase = 26;

    private static readonly SchemaMigration[] Schema =
    [
        new("responses", 1,
            """
            CREATE TABLE responses (key TEXT PRIMARY KEY, body TEXT NOT NULL, expires_at INTEGER NOT NULL) WITHOUT ROWID;
            CREATE INDEX responses_expires_at ON responses (expires_at);
            """)
    ];

    private readonly string _filePath;
    private readonly AppDatabase _database;
    private readonly ILogger<OnlineCache> _logger;
    private readonly TimeProvider _timeProvider;
    private readonly Lazy<bool> _isReady;

    public OnlineCache(string filePath, ILogger<OnlineCache>? logger = null, TimeProvider? timeProvider = null)
    {
        _filePath = filePath;
        _database = new AppDatabase(filePath);
        _logger = logger ?? NullLogger<OnlineCache>.Instance;
        _timeProvider = timeProvider ?? TimeProvider.System;
        _isReady = new Lazy<bool>(Open);
    }

    private long Now => _timeProvider.GetUtcNow().ToUnixTimeSeconds();

    public string? Get(string key) => Try(connection =>
        connection.Scalar<string>("SELECT body FROM responses WHERE key = $key AND expires_at > $now", ("$key", key), ("$now", Now)));

    public void Set(string key, string body, TimeSpan lifetime) => Try(connection => connection.Execute(
        """
        INSERT INTO responses (key, body, expires_at) VALUES ($key, $body, $expires)
        ON CONFLICT (key) DO UPDATE SET body = excluded.body, expires_at = excluded.expires_at
        """,
        ("$key", key), ("$body", body), ("$expires", Now + (long)lifetime.TotalSeconds)));

    /// <summary>Vergisst alles, die nächste Anfrage lädt neu.</summary>
    public void Clear() => Try(connection => connection.Execute("DELETE FROM responses"));

    private T? Try<T>(Func<SqliteConnection, T> action)
    {
        if (!_isReady.Value) return default;

        try
        {
            using var connection = _database.OpenConnection();
            return action(connection);
        }
        catch (SqliteException ex)
        {
            _logger.LogWarning(ex, "Zwischenspeicher nicht nutzbar, es wird neu geladen");
            return default;
        }
    }

    private bool Open()
    {
        try
        {
            try
            {
                Prepare();
            }
            catch (SqliteException ex) when (ex.SqliteErrorCode is CorruptFile or NotADatabase)
            {
                _logger.LogWarning(ex, "Der Zwischenspeicher ist beschädigt und wird neu angelegt");
                _database.Dispose();
                foreach (var suffix in new[] { "", "-wal", "-shm" }) File.Delete(_filePath + suffix);
                Prepare();
            }

            return true;
        }
        catch (Exception ex) when (ex is SqliteException or IOException or UnauthorizedAccessException)
        {
            _logger.LogWarning(ex, "Der Zwischenspeicher lässt sich nicht öffnen, Online-Quellen werden jedes Mal neu abgefragt");
            return false;
        }
    }

    private void Prepare()
    {
        _database.EnsureSchema(Schema);
        using var connection = _database.OpenConnection();
        connection.Execute("DELETE FROM responses WHERE expires_at <= $now", ("$now", Now));
    }

    public void Dispose() => _database.Dispose();
}
