using System.Globalization;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace LibraryDisplay.Core.Storage;

/// <summary>The database file failed its integrity check or is not a database (spec §7: offer a backup restore).</summary>
public sealed class LibraryDatabaseCorruptException : Exception
{
    public LibraryDatabaseCorruptException()
    {
    }

    public LibraryDatabaseCorruptException(string message)
        : base(message)
    {
    }

    public LibraryDatabaseCorruptException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}

/// <summary>
/// The SQLite library file: WAL mode, foreign keys on, busy timeout 3 s, schema migrated on open (spec §5).
/// Each operation opens its own short-lived (pooled) connection, so the Display and Manager processes can share it.
/// </summary>
public sealed partial class LibraryDatabase
{
    public const int BusyTimeoutMs = 3000;
    private const int SqliteCorrupt = 11;
    private const int SqliteNotADatabase = 26;

    private readonly string _connectionString;

    private LibraryDatabase(string path)
    {
        FilePath = Path.GetFullPath(path);
        _connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = FilePath,
            Mode = SqliteOpenMode.ReadWriteCreate,
            ForeignKeys = true,
            DefaultTimeout = 5,
        }.ToString();
    }

    public string FilePath { get; }

    /// <summary>Opens (creating if needed), checks integrity and migrates to the latest schema.</summary>
    /// <exception cref="LibraryDatabaseCorruptException">The file is damaged; nothing was changed.</exception>
    public static LibraryDatabase Open(string path, ILogger? logger = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        logger ??= NullLogger.Instance;
        var directory = Path.GetDirectoryName(Path.GetFullPath(path));
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var database = new LibraryDatabase(path);
        try
        {
            using var connection = database.OpenConnection();
            database.CheckIntegrity(connection);
            ExecuteScalar(connection, "PRAGMA journal_mode = WAL");
            database.Migrate(connection, logger);
        }
        catch (SqliteException ex) when (ex.SqliteErrorCode is SqliteCorrupt or SqliteNotADatabase)
        {
            SqliteConnection.ClearAllPools();
            throw new LibraryDatabaseCorruptException($"The library database is damaged: {ex.Message}", ex);
        }

        return database;
    }

    /// <summary>An open connection with per-connection pragmas applied. Dispose it promptly.</summary>
    public SqliteConnection OpenConnection()
    {
        var connection = new SqliteConnection(_connectionString);
        connection.Open();
        ExecuteScalar(connection, "PRAGMA busy_timeout = " + BusyTimeoutMs.ToString(CultureInfo.InvariantCulture));
        return connection;
    }

    public int SchemaVersion
    {
        get
        {
            using var connection = OpenConnection();
            return Convert.ToInt32(ExecuteScalar(connection, "PRAGMA user_version"), CultureInfo.InvariantCulture);
        }
    }

    /// <summary>Increases on every insert/update/delete of books or genres (used by backups).</summary>
    public long ChangeCount
    {
        get
        {
            using var connection = OpenConnection();
            return ReadChangeCount(connection);
        }
    }

    internal static long ReadChangeCount(SqliteConnection connection) =>
        Convert.ToInt64(ExecuteScalar(connection, "SELECT value FROM meta WHERE key = 'change_count'") ?? 0L, CultureInfo.InvariantCulture);

    internal static object? ExecuteScalar(SqliteConnection connection, string sql, SqliteTransaction? transaction = null)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = sql;
        return command.ExecuteScalar();
    }

    private void CheckIntegrity(SqliteConnection connection)
    {
        var result = ExecuteScalar(connection, "PRAGMA quick_check") as string;
        if (!string.Equals(result, "ok", StringComparison.OrdinalIgnoreCase))
        {
            SqliteConnection.ClearAllPools();
            throw new LibraryDatabaseCorruptException($"Integrity check failed for {FilePath}: {result}");
        }
    }

    private void Migrate(SqliteConnection connection, ILogger logger)
    {
        var current = Convert.ToInt32(ExecuteScalar(connection, "PRAGMA user_version"), CultureInfo.InvariantCulture);
        if (current > Migrations.LatestVersion)
        {
            throw new InvalidOperationException(
                $"The library was created by a newer version of the app (schema {current}, this app knows {Migrations.LatestVersion}).");
        }

        foreach (var migration in Migrations.All.Where(m => m.Version > current))
        {
            using var transaction = connection.BeginTransaction();
            migration.Apply(connection, transaction);
            ExecuteScalar(connection, "PRAGMA user_version = " + migration.Version.ToString(CultureInfo.InvariantCulture), transaction);
            transaction.Commit();
            LogMigrated(logger, migration.Version, migration.Name, FilePath);
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Database migrated to v{Version} ({Name}): {Path}")]
    private static partial void LogMigrated(ILogger logger, int version, string name, string path);
}
