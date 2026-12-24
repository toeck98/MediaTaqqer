using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace MediaTaqqer.Library.Data;

/// <summary>Ein Schritt des Datenbankschemas. Veröffentlichte Schritte werden nie geändert, nur neue angehängt.</summary>
/// <param name="Component">Baustein, dem die Tabellen gehören, z. B. „history“.</param>
/// <param name="Version">1, 2, 3 …</param>
public sealed record SchemaMigration(string Component, int Version, string Sql);

/// <summary>
/// Zugriff auf <c>mediataqqer.db</c> (SQLite, WAL). Jeder Baustein bringt sein eigenes, versioniertes Schema mit. Aufbau
/// nach dem Vorbild von ComicBäqqer (AppDatabase). SQLite arbeitet synchron, deshalb gibt es bewusst keine async-Methoden.
/// </summary>
public sealed class AppDatabase : IDisposable
{
    public const string FileName = "mediataqqer.db";

    private readonly string _filePath;
    private readonly string _connectionString;
    private readonly ILogger<AppDatabase> _logger;
    private readonly Lock _schemaLock = new();

    public AppDatabase(string filePath, ILogger<AppDatabase>? logger = null)
    {
        _filePath = filePath;
        _logger = logger ?? NullLogger<AppDatabase>.Instance;
        _connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = filePath,
            Mode = SqliteOpenMode.ReadWriteCreate,
            Pooling = true,
            DefaultTimeout = 5,
            ForeignKeys = true
        }.ToString();
    }

    /// <summary>Öffnet eine Verbindung aus dem Pool. Bitte zügig wieder freigeben.</summary>
    public SqliteConnection OpenConnection()
    {
        var connection = new SqliteConnection(_connectionString);
        try
        {
            connection.Open();
            // NORMAL genügt mit WAL: Ein Programmabsturz verliert nichts, nur ein Stromausfall die letzten Augenblicke
            connection.Execute("PRAGMA synchronous = NORMAL");
            return connection;
        }
        catch
        {
            connection.Dispose();
            throw;
        }
    }

    /// <summary>Bringt die Tabellen eines Bausteins auf den neuesten Stand. Mehrfacher Aufruf schadet nicht.</summary>
    public void EnsureSchema(IReadOnlyList<SchemaMigration> migrations)
    {
        lock (_schemaLock)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(_filePath))!);
            using var connection = OpenConnection();
            connection.Execute("PRAGMA journal_mode = WAL");
            connection.Execute("CREATE TABLE IF NOT EXISTS schema_versions (component TEXT PRIMARY KEY, version INTEGER NOT NULL)");

            foreach (var migration in migrations.OrderBy(m => m.Version))
            {
                using var transaction = connection.BeginTransaction();
                var current = connection.Scalar<long?>(
                    "SELECT version FROM schema_versions WHERE component = $component", ("$component", migration.Component)) ?? 0;
                if (migration.Version <= current) continue;

                connection.Execute(migration.Sql);
                connection.Execute(
                    """
                    INSERT INTO schema_versions (component, version) VALUES ($component, $version)
                    ON CONFLICT (component) DO UPDATE SET version = excluded.version
                    """,
                    ("$component", migration.Component), ("$version", migration.Version));
                transaction.Commit();
                _logger.LogInformation("Datenbankschema {Component} auf Version {Version} gebracht", migration.Component, migration.Version);
            }
        }
    }

    /// <summary>Schreibt den Stand dieses Augenblicks in eine neue Datei. Andere dürfen dabei weiter lesen und schreiben.</summary>
    /// <returns><c>false</c>, wenn es noch keine Datenbank gibt.</returns>
    public bool CopyTo(string targetPath)
    {
        if (!File.Exists(_filePath)) return false;
        using var connection = OpenConnection();
        connection.Execute("VACUUM INTO $target", ("$target", targetPath));
        return true;
    }

    /// <summary>Lässt sich die Datei öffnen, und ist ihr Inhalt in sich stimmig?</summary>
    public static bool IsIntact(string filePath)
    {
        try
        {
            using var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = filePath, Mode = SqliteOpenMode.ReadOnly, Pooling = false }.ToString());
            connection.Open();
            return connection.Scalar<string>("PRAGMA integrity_check") == "ok";
        }
        catch (SqliteException)
        {
            return false;
        }
    }

    /// <summary>Ersetzt die Datenbank. Nur beim Start erlaubt, solange niemand sie benutzt.</summary>
    public void ReplaceWith(string sourcePath)
    {
        Dispose();
        // Die Begleitdateien gehören zum alten Stand und würden den neuen verfälschen
        File.Delete(_filePath + "-wal");
        File.Delete(_filePath + "-shm");
        File.Move(sourcePath, _filePath, overwrite: true);
    }

    /// <summary>Schließt die Verbindungen im Pool, sonst bliebe die Datei unter Windows gesperrt.</summary>
    public void Dispose()
    {
        using var connection = new SqliteConnection(_connectionString);
        SqliteConnection.ClearPool(connection);
    }
}
