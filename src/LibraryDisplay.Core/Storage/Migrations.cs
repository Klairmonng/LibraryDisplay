using Microsoft.Data.Sqlite;

namespace LibraryDisplay.Core.Storage;

/// <summary>One schema step; applied inside a transaction, then <c>PRAGMA user_version</c> = <see cref="Version"/>.</summary>
public sealed record Migration(int Version, string Name, Action<SqliteConnection, SqliteTransaction> Apply);

/// <summary>Ordered schema migrations (spec §5). Never edit a shipped migration; add a new one.</summary>
public static class Migrations
{
    public static IReadOnlyList<Migration> All { get; } =
    [
        new(1, "initial schema + default genres", ApplyV1),
        new(2, "manual shelf order", ApplyV2),
        new(3, "bookcase style per genre", ApplyV3),
        new(4, "reading status", ApplyV4),
    ];

    public static int LatestVersion => All[^1].Version;

    private static void ApplyV1(SqliteConnection connection, SqliteTransaction transaction)
    {
        Execute(connection, transaction, """
            CREATE TABLE genres (
              id          INTEGER PRIMARY KEY,
              name        TEXT    NOT NULL UNIQUE,
              sort_order  INTEGER NOT NULL,
              keywords    TEXT    NOT NULL DEFAULT '',
              is_other    INTEGER NOT NULL DEFAULT 0
            );

            CREATE TABLE books (
              id                  INTEGER PRIMARY KEY,
              title               TEXT    NOT NULL,
              subtitle            TEXT,
              authors             TEXT    NOT NULL DEFAULT '',
              language            TEXT,
              format              TEXT    NOT NULL CHECK (format IN ('hardcover','paperback','mass_market','ebook','audiobook')),
              isbn13              TEXT,
              isbn10              TEXT,
              source              TEXT    NOT NULL CHECK (source IN ('openlibrary','googlebooks','manual')),
              source_ref          TEXT,
              page_count          INTEGER,
              height_mm           REAL,
              width_mm            REAL,
              thickness_mm        REAL,
              cover_file          TEXT,
              spine_color         TEXT    NOT NULL,
              spine_color_manual  INTEGER NOT NULL DEFAULT 0,
              genre_id            INTEGER NOT NULL REFERENCES genres(id),
              summary             TEXT    NOT NULL DEFAULT '',
              summary_manual      INTEGER NOT NULL DEFAULT 0,
              description_raw     TEXT,
              added_at            TEXT    NOT NULL
            );
            CREATE INDEX ix_books_genre  ON books(genre_id);
            CREATE INDEX ix_books_isbn13 ON books(isbn13);

            -- change_count lets BackupService skip a backup when nothing changed since the last one.
            CREATE TABLE meta (key TEXT PRIMARY KEY, value INTEGER NOT NULL);
            INSERT INTO meta (key, value) VALUES ('change_count', 0);
            CREATE TRIGGER tr_books_ins  AFTER INSERT ON books  BEGIN UPDATE meta SET value = value + 1 WHERE key = 'change_count'; END;
            CREATE TRIGGER tr_books_upd  AFTER UPDATE ON books  BEGIN UPDATE meta SET value = value + 1 WHERE key = 'change_count'; END;
            CREATE TRIGGER tr_books_del  AFTER DELETE ON books  BEGIN UPDATE meta SET value = value + 1 WHERE key = 'change_count'; END;
            CREATE TRIGGER tr_genres_ins AFTER INSERT ON genres BEGIN UPDATE meta SET value = value + 1 WHERE key = 'change_count'; END;
            CREATE TRIGGER tr_genres_upd AFTER UPDATE ON genres BEGIN UPDATE meta SET value = value + 1 WHERE key = 'change_count'; END;
            CREATE TRIGGER tr_genres_del AFTER DELETE ON genres BEGIN UPDATE meta SET value = value + 1 WHERE key = 'change_count'; END;
            -- The "Other" genre can never be deleted (spec §4.4).
            CREATE TRIGGER tr_genres_keep_other BEFORE DELETE ON genres WHEN OLD.is_other = 1
              BEGIN SELECT RAISE(ABORT, 'The Other genre cannot be deleted'); END;
            """);

        var order = 0;
        foreach (var (name, keywords) in DefaultGenres.All)
        {
            using var insert = connection.CreateCommand();
            insert.Transaction = transaction;
            insert.CommandText = "INSERT INTO genres (name, sort_order, keywords, is_other) VALUES ($name, $order, $keywords, $other)";
            insert.Parameters.AddWithValue("$name", name);
            insert.Parameters.AddWithValue("$order", order++);
            insert.Parameters.AddWithValue("$keywords", KeywordList.Join(keywords));
            insert.Parameters.AddWithValue("$other", name == DefaultGenres.OtherName ? 1 : 0);
            insert.ExecuteNonQuery();
        }
    }

    /// <summary>Spec §12.3: per-genre order mode and the owner's shelf positions (rows vanish with their book).</summary>
    private static void ApplyV2(SqliteConnection connection, SqliteTransaction transaction)
    {
        Execute(connection, transaction, """
            ALTER TABLE genres ADD COLUMN order_mode TEXT NOT NULL DEFAULT 'rainbow' CHECK (order_mode IN ('rainbow','manual'));

            CREATE TABLE shelf_positions (
              book_id  INTEGER PRIMARY KEY REFERENCES books(id) ON DELETE CASCADE,
              slot     INTEGER NOT NULL CHECK (slot >= 0),
              position INTEGER NOT NULL CHECK (position >= 0)
            );
            CREATE TRIGGER tr_shelf_ins AFTER INSERT ON shelf_positions BEGIN UPDATE meta SET value = value + 1 WHERE key = 'change_count'; END;
            CREATE TRIGGER tr_shelf_upd AFTER UPDATE ON shelf_positions BEGIN UPDATE meta SET value = value + 1 WHERE key = 'change_count'; END;
            CREATE TRIGGER tr_shelf_del AFTER DELETE ON shelf_positions BEGIN UPDATE meta SET value = value + 1 WHERE key = 'change_count'; END;
            """);
    }

    private static void ApplyV3(SqliteConnection connection, SqliteTransaction transaction)
    {
        Execute(connection, transaction, """
            ALTER TABLE genres ADD COLUMN bookcase_style TEXT NOT NULL DEFAULT 'auto' CHECK (bookcase_style IN ('auto','classic_oak','dark_study','gothic','scifi','modern'));
            """);
    }

    private static void ApplyV4(SqliteConnection connection, SqliteTransaction transaction)
    {
        Execute(connection, transaction, """
            ALTER TABLE books ADD COLUMN reading_status TEXT NOT NULL DEFAULT 'owned' CHECK (reading_status IN ('owned', 'tbr'));
            CREATE INDEX ix_books_reading_status ON books(reading_status);
            """);
    }

    private static void Execute(SqliteConnection connection, SqliteTransaction transaction, string sql)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }
}

/// <summary>Keywords are stored comma-separated; commas inside a keyword are not allowed.</summary>
public static class KeywordList
{
    public static string Join(IEnumerable<string> keywords) =>
        string.Join(", ", keywords.Select(k => k.Replace(",", " ", StringComparison.Ordinal).Trim()).Where(k => k.Length > 0));

    public static IReadOnlyList<string> Split(string? stored) =>
        string.IsNullOrWhiteSpace(stored)
            ? []
            : stored.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
}
