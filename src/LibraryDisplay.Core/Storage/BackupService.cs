using System.Globalization;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace LibraryDisplay.Core.Storage;

/// <summary>
/// SQLite online backups to <c>backups\library-YYYYMMDD-HHMMSS.db</c>, newest 5 kept (spec §5),
/// and restore of the newest backup when the library is damaged (spec §7).
/// </summary>
public sealed partial class BackupService
{
    public const int DefaultKeep = 5;
    private const string Prefix = "library-";
    private const string TimestampFormat = "yyyyMMdd-HHmmss";

    private readonly string _backupDirectory;
    private readonly TimeProvider _clock;
    private readonly int _keep;
    private readonly ILogger _logger;

    public BackupService(string backupDirectory, TimeProvider? clock = null, int keep = DefaultKeep, ILogger<BackupService>? logger = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(backupDirectory);
        ArgumentOutOfRangeException.ThrowIfLessThan(keep, 1);
        _backupDirectory = backupDirectory;
        _clock = clock ?? TimeProvider.System;
        _keep = keep;
        _logger = (ILogger?)logger ?? NullLogger.Instance;
    }

    /// <summary>Backup files, newest first.</summary>
    public IReadOnlyList<string> ListBackups()
    {
        if (!Directory.Exists(_backupDirectory))
        {
            return [];
        }

        return Directory.EnumerateFiles(_backupDirectory, Prefix + "*.db")
            .Where(f => ParseTimestamp(f) is not null)
            .OrderByDescending(f => Path.GetFileNameWithoutExtension(f), StringComparer.Ordinal)
            .ToList();
    }

    /// <summary>
    /// Backs up <paramref name="database"/> unless the newest backup already holds the same change count.
    /// Returns the new backup path, or null when nothing changed. Old backups beyond the keep count are deleted.
    /// </summary>
    public string? BackupIfChanged(LibraryDatabase database)
    {
        ArgumentNullException.ThrowIfNull(database);
        Directory.CreateDirectory(_backupDirectory);

        var current = database.ChangeCount;
        var backups = ListBackups();
        var newest = backups.Count > 0 ? backups[0] : null;
        if (newest is not null && TryReadChangeCount(newest) == current)
        {
            return null;
        }

        var target = NextBackupPath();
        using (var source = database.OpenConnection())
        using (var destination = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = target, Pooling = false }.ToString()))
        {
            destination.Open();
            source.BackupDatabase(destination);
        }

        LogBackedUp(_logger, target, current);
        Prune();
        return target;
    }

    /// <summary>
    /// Replaces a damaged library with the newest backup. The damaged file (and its -wal/-shm) is renamed to
    /// <c>library.db.damaged-YYYYMMDD-HHMMSS</c>, never deleted. Returns the backup used, or null if there is none.
    /// </summary>
    public string? RestoreNewest(string databasePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(databasePath);
        var backups = ListBackups();
        var newest = backups.Count > 0 ? backups[0] : null;
        if (newest is null)
        {
            return null;
        }

        SqliteConnection.ClearAllPools();
        var suffix = ".damaged-" + _clock.GetUtcNow().ToString(TimestampFormat, CultureInfo.InvariantCulture);
        foreach (var extra in new[] { string.Empty, "-wal", "-shm" })
        {
            var file = databasePath + extra;
            if (File.Exists(file))
            {
                File.Move(file, databasePath + suffix + extra, overwrite: true);
            }
        }

        File.Copy(newest, databasePath);
        LogRestored(_logger, newest, databasePath + suffix);
        return newest;
    }

    private string NextBackupPath()
    {
        var stamp = _clock.GetUtcNow().ToLocalTime().ToString(TimestampFormat, CultureInfo.InvariantCulture);
        var path = Path.Combine(_backupDirectory, Prefix + stamp + ".db");
        var n = 1;
        while (File.Exists(path))
        {
            // Same second: library-YYYYMMDD-HHMMSS-1.db still sorts after the plain name.
            path = Path.Combine(_backupDirectory, $"{Prefix}{stamp}-{n++}.db");
        }

        return path;
    }

    private void Prune()
    {
        foreach (var old in ListBackups().Skip(_keep))
        {
            try
            {
                File.Delete(old);
            }
            catch (IOException ex)
            {
                LogPruneFailed(_logger, old, ex.Message);
            }
        }
    }

    private static long? TryReadChangeCount(string backupPath)
    {
        try
        {
            using var connection = new SqliteConnection(new SqliteConnectionStringBuilder
            {
                DataSource = backupPath,
                Mode = SqliteOpenMode.ReadOnly,
                Pooling = false,
            }.ToString());
            connection.Open();
            return LibraryDatabase.ReadChangeCount(connection);
        }
        catch (SqliteException)
        {
            return null;
        }
    }

    private static string? ParseTimestamp(string path)
    {
        var name = Path.GetFileNameWithoutExtension(path);
        if (!name.StartsWith(Prefix, StringComparison.Ordinal) || name.Length < Prefix.Length + TimestampFormat.Length)
        {
            return null;
        }

        var stamp = name.Substring(Prefix.Length, TimestampFormat.Length);
        return DateTime.TryParseExact(stamp, TimestampFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out _) ? stamp : null;
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Library backed up to {Path} (change {ChangeCount})")]
    private static partial void LogBackedUp(ILogger logger, string path, long changeCount);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Library restored from {Backup}; damaged file kept as {DamagedPath}")]
    private static partial void LogRestored(ILogger logger, string backup, string damagedPath);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Could not delete old backup {Path}: {Error}")]
    private static partial void LogPruneFailed(ILogger logger, string path, string error);
}
