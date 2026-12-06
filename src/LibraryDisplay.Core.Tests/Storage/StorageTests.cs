using LibraryDisplay.Core.Domain;
using LibraryDisplay.Core.Storage;
using Microsoft.Data.Sqlite;

namespace LibraryDisplay.Core.Tests.Storage;

/// <summary>Fixed, manually advanced clock.</summary>
internal sealed class FakeClock(DateTimeOffset start) : TimeProvider
{
    private DateTimeOffset _now = start;

    public override DateTimeOffset GetUtcNow() => _now;

    public void Advance(TimeSpan by) => _now += by;
}

public abstract class DatabaseTestBase : IDisposable
{
    protected DatabaseTestBase()
    {
        Temp = new TempDirectory();
        Database = LibraryDatabase.Open(Temp.File("library.db"));
        Books = new BookRepository(Database);
        Genres = new GenreRepository(Database);
    }

    protected TempDirectory Temp { get; }
    protected LibraryDatabase Database { get; }
    protected BookRepository Books { get; }
    protected GenreRepository Genres { get; }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        Temp.Dispose();
        GC.SuppressFinalize(this);
    }

    protected Book NewBook(string title = "Под игото", long? genreId = null) => new()
    {
        Title = title,
        Authors = "Иван Вазов",
        Language = "bg",
        Format = BookFormat.Paperback,
        Isbn13 = "9789540905069",
        Source = BookSource.Manual,
        PageCount = 456,
        Dimensions = new Dimensions(200, 130, null),
        SpineColor = Rgb.ParseHex("#7A1F1F"),
        GenreId = genreId ?? Genres.GetAll().First(g => g.Name == "Classics").Id,
        Summary = "Роман за живота в Бяла черква преди Априлското въстание.",
        AddedAt = new DateTimeOffset(2026, 12, 4, 10, 30, 0, TimeSpan.Zero),
    };
}

public sealed class LibraryDatabaseTests : DatabaseTestBase
{
    [Fact]
    public void Open_NewFile_MigratesToLatestWithWalAndForeignKeys()
    {
        Assert.Equal(Migrations.LatestVersion, Database.SchemaVersion);

        using var connection = Database.OpenConnection();
        Assert.Equal("wal", LibraryDatabase.ExecuteScalar(connection, "PRAGMA journal_mode"));
        Assert.Equal(1L, LibraryDatabase.ExecuteScalar(connection, "PRAGMA foreign_keys"));
        Assert.Equal((long)LibraryDatabase.BusyTimeoutMs, LibraryDatabase.ExecuteScalar(connection, "PRAGMA busy_timeout"));
    }

    [Fact]
    public void Open_Twice_DoesNotReapplyMigrations()
    {
        var before = Genres.GetAll().Count;

        var again = LibraryDatabase.Open(Database.FilePath);

        Assert.Equal(before, new GenreRepository(again).GetAll().Count);
    }

    [Fact]
    public void Open_NewFile_SeedsDefaultGenresWithOtherLast()
    {
        var genres = Genres.GetAll();

        Assert.Equal(DefaultGenres.All.Count, genres.Count);
        Assert.Equal("Fantasy", genres[0].Name);
        Assert.Contains("фентъзи", genres[0].Keywords);
        Assert.Single(genres, g => g.IsOther);
        Assert.True(genres[^1].IsOther);
        Assert.Contains("научна фантастика", genres.Single(g => g.Name == "Science Fiction").Keywords);
    }

    [Fact]
    public void Open_GarbageFile_ThrowsCorrupt()
    {
        var path = Temp.File("garbage.db");
        File.WriteAllBytes(path, Enumerable.Repeat((byte)0x5A, 8192).ToArray());

        Assert.Throws<LibraryDatabaseCorruptException>(() => LibraryDatabase.Open(path));
        Assert.True(File.Exists(path));
    }

    [Fact]
    public void Open_NewerSchema_Throws()
    {
        var path = Temp.File("future.db");
        using (var c = new SqliteConnection($"Data Source={path};Pooling=False"))
        {
            c.Open();
            LibraryDatabase.ExecuteScalar(c, "PRAGMA user_version = 99");
        }

        Assert.Throws<InvalidOperationException>(() => LibraryDatabase.Open(path));
    }

    [Fact]
    public void ChangeCount_AfterWrite_Increases()
    {
        var before = Database.ChangeCount;

        Books.Insert(NewBook());

        Assert.Equal(before + 1, Database.ChangeCount);
    }

    [Fact]
    public void Open_V2Database_MigratesToV3PreservingDataAndDefaultingBookcaseStyle()
    {
        var path = Temp.File("v2.db");
        using (var connection = new SqliteConnection($"Data Source={path};Pooling=False"))
        {
            connection.Open();
            foreach (var migration in Migrations.All.Where(m => m.Version <= 2))
            {
                using var tx = connection.BeginTransaction();
                migration.Apply(connection, tx);
                LibraryDatabase.ExecuteScalar(connection, $"PRAGMA user_version = {migration.Version}", tx);
                tx.Commit();
            }

            LibraryDatabase.ExecuteScalar(connection,
                "INSERT INTO genres (name, sort_order, keywords, is_other, order_mode) VALUES ('Българска фантастика', 99, 'фантастика', 0, 'manual')");
        }

        var migrated = LibraryDatabase.Open(path);

        Assert.Equal(Migrations.LatestVersion, migrated.SchemaVersion);
        var genres = new GenreRepository(migrated).GetAll();
        Assert.All(genres, g => Assert.Equal(BookcaseStyle.Auto, g.Style));
        var custom = Assert.Single(genres, g => g.Name == "Българска фантастика");
        Assert.Equal(GenreOrder.Manual, custom.Order);
        Assert.Equal(BookcaseStyle.Auto, custom.Style);
    }

    [Fact]
    public void Open_V3Database_MigratesToV4PreservingDataAndDefaultingReadingStatus()
    {
        var path = Temp.File("v3.db");
        using (var connection = new SqliteConnection($"Data Source={path};Pooling=False"))
        {
            connection.Open();
            foreach (var migration in Migrations.All.Where(m => m.Version <= 3))
            {
                using var tx = connection.BeginTransaction();
                migration.Apply(connection, tx);
                LibraryDatabase.ExecuteScalar(connection, $"PRAGMA user_version = {migration.Version}", tx);
                tx.Commit();
            }

            LibraryDatabase.ExecuteScalar(connection,
                """
                INSERT INTO books (title, authors, format, source, spine_color, genre_id, added_at)
                VALUES ('Под игото', 'Иван Вазов', 'paperback', 'manual', '#7A1F1F', 1, '2026-12-04T10:30:00Z')
                """);
        }

        var migrated = LibraryDatabase.Open(path);

        Assert.Equal(4, migrated.SchemaVersion);
        var book = Assert.Single(new BookRepository(migrated).GetAll());
        Assert.Equal("Под игото", book.Title);
        Assert.Equal(ReadingStatus.Owned, book.ReadingStatus);
    }
}

public sealed class BookRepositoryTests : DatabaseTestBase
{
    [Fact]
    public void InsertThenGet_CyrillicBook_RoundTripsEveryField()
    {
        var book = NewBook() with
        {
            Subtitle = "Роман из живота на българите в предвечерието на освобождението",
            Isbn10 = "9540905064",
            SourceRef = "OL123M",
            CoverFile = "1.jpg",
            SpineColorManual = true,
            SummaryManual = true,
            DescriptionRaw = "<p>Пълно описание</p>",
            Dimensions = new Dimensions(200.5, 130, 31.2),
        };

        var id = Books.Insert(book);
        var loaded = Books.Get(id);

        Assert.NotNull(loaded);
        Assert.Equal(book with { Id = id }, loaded);
    }

    [Fact]
    public void Insert_UnknownGenre_FailsForeignKey()
    {
        var ex = Assert.Throws<SqliteException>(() => Books.Insert(NewBook(genreId: 9999)));

        Assert.Equal(19, ex.SqliteErrorCode); // SQLITE_CONSTRAINT
    }

    [Fact]
    public void Update_ChangedFields_Persist()
    {
        var id = Books.Insert(NewBook());
        var changed = Books.Get(id)! with { Title = "Тютюн", Format = BookFormat.Hardcover, PageCount = null };

        Books.Update(changed);

        Assert.Equal(changed, Books.Get(id));
    }

    [Fact]
    public void Update_MissingBook_Throws()
    {
        Assert.Throws<KeyNotFoundException>(() => Books.Update(NewBook() with { Id = 424242 }));
    }

    [Fact]
    public void Delete_ExistingAndMissing_ReportsCorrectly()
    {
        var id = Books.Insert(NewBook());

        Assert.True(Books.Delete(id));
        Assert.False(Books.Delete(id));
        Assert.Null(Books.Get(id));
    }

    [Fact]
    public void FindByIsbn13AndFormat_MatchesOnlySameFormat()
    {
        Books.Insert(NewBook());
        Books.Insert(NewBook() with { Format = BookFormat.Hardcover });

        var found = Books.FindByIsbn13AndFormat("9789540905069", BookFormat.Paperback);

        Assert.Single(found);
        Assert.Equal(BookFormat.Paperback, found[0].Format);
    }

    [Fact]
    public void SetCoverFile_SetsAndClears()
    {
        var id = Books.Insert(NewBook());

        Books.SetCoverFile(id, $"{id}.jpg");
        Assert.Equal($"{id}.jpg", Books.Get(id)!.CoverFile);

        Books.SetCoverFile(id, null);
        Assert.Null(Books.Get(id)!.CoverFile);
    }

    [Fact]
    public void Insert_SqlLikeTitle_IsStoredLiterally()
    {
        const string title = "Robert'); DROP TABLE books;--";

        var id = Books.Insert(NewBook(title));

        Assert.Equal(title, Books.Get(id)!.Title);
        Assert.Single(Books.GetAll());
    }

    [Fact]
    public void InsertThenGet_ToBeReadBook_RoundTripsReadingStatus()
    {
        var book = NewBook("Тютюн") with { ReadingStatus = ReadingStatus.ToBeRead };

        var id = Books.Insert(book);
        var loaded = Books.Get(id);

        Assert.NotNull(loaded);
        Assert.Equal(ReadingStatus.ToBeRead, loaded.ReadingStatus);
    }

    [Fact]
    public void InsertMany_MultipleBooks_InsertsInOrderWithStatuses()
    {
        var batch = new[]
        {
            NewBook("Под игото") with { ReadingStatus = ReadingStatus.Owned },
            NewBook("Железният светилник") with { ReadingStatus = ReadingStatus.ToBeRead },
            NewBook("Dune") with { Authors = "Frank Herbert", Language = "en", ReadingStatus = ReadingStatus.ToBeRead },
        };

        var ids = Books.InsertMany(batch);

        Assert.Equal(3, ids.Count);
        Assert.Equal("Под игото", Books.Get(ids[0])!.Title);
        Assert.Equal(ReadingStatus.Owned, Books.Get(ids[0])!.ReadingStatus);
        Assert.Equal("Железният светилник", Books.Get(ids[1])!.Title);
        Assert.Equal(ReadingStatus.ToBeRead, Books.Get(ids[1])!.ReadingStatus);
        Assert.Equal("Dune", Books.Get(ids[2])!.Title);
    }

    [Fact]
    public void InsertMany_EmptyList_ReturnsEmpty()
    {
        Assert.Empty(Books.InsertMany([]));
    }

    [Fact]
    public void InsertMany_FailureMidBatch_RollsBackEntireTransaction()
    {
        var batch = new[]
        {
            NewBook("Под игото"),
            NewBook("Лоша книга", genreId: 99999),
        };

        Assert.Throws<SqliteException>(() => Books.InsertMany(batch));
        Assert.Empty(Books.GetAll());
    }

    [Fact]
    public void SetReadingStatus_ExistingAndMissing_UpdatesOrThrows()
    {
        var id = Books.Insert(NewBook());
        var originalGenre = Books.Get(id)!.GenreId;

        Books.SetReadingStatus(id, ReadingStatus.ToBeRead);
        var updated = Books.Get(id)!;
        Assert.Equal(ReadingStatus.ToBeRead, updated.ReadingStatus);
        Assert.Equal(originalGenre, updated.GenreId);

        Books.SetReadingStatus(id, ReadingStatus.Owned);
        Assert.Equal(ReadingStatus.Owned, Books.Get(id)!.ReadingStatus);

        Assert.Throws<KeyNotFoundException>(() => Books.SetReadingStatus(999999, ReadingStatus.ToBeRead));
    }

    [Fact]
    public void GetNeedingEnrichment_FiltersAndOrdersById()
    {
        var complete = Books.Insert(NewBook("Пълна") with { CoverFile = "1.jpg", Summary = "Има резюме." });
        var noCover = Books.Insert(NewBook("Без корица") with { CoverFile = null, Summary = "Има резюме." });
        var emptyCover = Books.Insert(NewBook("Празна корица") with { CoverFile = "", Summary = "Има резюме." });
        var noSummary = Books.Insert(NewBook("Без резюме") with { CoverFile = "4.jpg", Summary = "" });

        var pending = Books.GetNeedingEnrichment();

        Assert.Equal([noCover, emptyCover, noSummary], pending.Select(b => b.Id));
        Assert.DoesNotContain(pending, b => b.Id == complete);
    }
}

public sealed class GenreRepositoryTests : DatabaseTestBase
{
    [Fact]
    public void Add_NewGenre_GoesJustBeforeOther()
    {
        var added = Genres.Add("Български автори", ["българска литература", " ", "bulgarian"]);

        var all = Genres.GetAll();
        Assert.Equal(added.Id, all[^2].Id);
        Assert.True(all[^1].IsOther);
        Assert.Equal(["българска литература", "bulgarian"], all[^2].Keywords);
    }

    [Fact]
    public void Add_DuplicateName_Fails()
    {
        Assert.Throws<SqliteException>(() => Genres.Add("Fantasy", []));
    }

    [Fact]
    public void Update_RenameAndKeywords_Persist()
    {
        var fantasy = Genres.GetAll()[0];

        Genres.Update(fantasy with { Name = "Фентъзи", Keywords = ["fantasy", "приказно, вълшебно"] });

        var loaded = Genres.Get(fantasy.Id)!;
        Assert.Equal("Фентъзи", loaded.Name);
        Assert.Equal(["fantasy", "приказно  вълшебно"], loaded.Keywords);
    }

    [Fact]
    public void Update_BookcaseStyle_Persists()
    {
        var fantasy = Genres.GetAll()[0];

        Genres.Update(fantasy with { Style = BookcaseStyle.Gothic });

        Assert.Equal(BookcaseStyle.Gothic, Genres.Get(fantasy.Id)!.Style);
    }

    [Fact]
    public void SetStyle_PersistsForRegularAndOtherGenresAndThrowsForMissing()
    {
        var fantasy = Genres.GetAll()[0];
        var other = Genres.GetOther();
        var beforeChanges = Database.ChangeCount;

        Genres.SetStyle(fantasy.Id, BookcaseStyle.SciFi);
        Genres.SetStyle(other.Id, BookcaseStyle.DarkStudy);

        Assert.Equal(BookcaseStyle.SciFi, Genres.Get(fantasy.Id)!.Style);
        Assert.Equal(BookcaseStyle.DarkStudy, Genres.GetOther().Style);
        Assert.True(Database.ChangeCount >= beforeChanges + 2);
        Assert.Throws<KeyNotFoundException>(() => Genres.SetStyle(999999, BookcaseStyle.Modern));
    }

    [Fact]
    public void Delete_GenreWithBooks_MovesBooksToOther()
    {
        var horror = Genres.GetAll().Single(g => g.Name == "Horror");
        var id = Books.Insert(NewBook(genreId: horror.Id));

        var moved = Genres.Delete(horror.Id);

        Assert.Equal(1, moved);
        Assert.Null(Genres.Get(horror.Id));
        Assert.Equal(Genres.GetOther().Id, Books.Get(id)!.GenreId);
    }

    [Fact]
    public void Delete_Other_IsRefused()
    {
        Assert.Throws<InvalidOperationException>(() => Genres.Delete(Genres.GetOther().Id));
    }

    [Fact]
    public void Delete_OtherViaRawSql_IsBlockedByTrigger()
    {
        using var connection = Database.OpenConnection();

        Assert.Throws<SqliteException>(() => LibraryDatabase.ExecuteScalar(connection, "DELETE FROM genres WHERE is_other = 1"));
    }

    [Fact]
    public void Reorder_PartialList_PutsListedFirstAndKeepsRest()
    {
        var all = Genres.GetAll();
        var poetry = all.Single(g => g.Name == "Poetry").Id;
        var horror = all.Single(g => g.Name == "Horror").Id;

        Genres.Reorder([poetry, horror]);

        var reordered = Genres.GetAll();
        Assert.Equal(poetry, reordered[0].Id);
        Assert.Equal(horror, reordered[1].Id);
        Assert.Equal("Fantasy", reordered[2].Name);
        Assert.Equal(all.Count, reordered.Count);
    }
}

public sealed class BackupServiceTests : DatabaseTestBase
{
    private readonly FakeClock _clock = new(new DateTimeOffset(2026, 12, 4, 9, 0, 0, TimeSpan.Zero));

    private BackupService NewService(int keep = BackupService.DefaultKeep) =>
        new(Temp.File("backups"), _clock, keep);

    [Fact]
    public void BackupIfChanged_FirstRun_CreatesReadableBackup()
    {
        Books.Insert(NewBook());
        var service = NewService();

        var path = service.BackupIfChanged(Database);

        Assert.NotNull(path);
        Assert.Matches(@"library-\d{8}-\d{6}\.db$", path);
        var restored = LibraryDatabase.Open(path);
        Assert.Equal("Под игото", new BookRepository(restored).GetAll().Single().Title);
    }

    [Fact]
    public void BackupIfChanged_NoChanges_Skips()
    {
        var service = NewService();
        service.BackupIfChanged(Database);
        _clock.Advance(TimeSpan.FromMinutes(1));

        Assert.Null(service.BackupIfChanged(Database));
        Assert.Single(service.ListBackups());
    }

    [Fact]
    public void BackupIfChanged_ManyChanges_KeepsNewestFive()
    {
        var service = NewService();
        var created = new List<string>();
        for (var i = 0; i < 7; i++)
        {
            Books.Insert(NewBook($"Книга {i}"));
            created.Add(service.BackupIfChanged(Database)!);
            _clock.Advance(TimeSpan.FromHours(1));
        }

        var kept = service.ListBackups();
        Assert.Equal(5, kept.Count);
        Assert.Equal(created[^1], kept[0]);
        Assert.DoesNotContain(created[0], kept);
        Assert.DoesNotContain(created[1], kept);
    }

    [Fact]
    public void BackupIfChanged_SameSecond_DoesNotOverwrite()
    {
        var service = NewService();
        var first = service.BackupIfChanged(Database);
        Books.Insert(NewBook());

        var second = service.BackupIfChanged(Database);

        Assert.NotEqual(first, second);
        Assert.Equal(second, service.ListBackups()[0]);
    }

    [Fact]
    public void RestoreNewest_DamagedLibrary_RenamesBadFileAndRestores()
    {
        Books.Insert(NewBook());
        var service = NewService();
        service.BackupIfChanged(Database);
        SqliteConnection.ClearAllPools();
        var dbPath = Database.FilePath;
        File.WriteAllBytes(dbPath, Enumerable.Repeat((byte)0x33, 4096).ToArray());
        Assert.Throws<LibraryDatabaseCorruptException>(() => LibraryDatabase.Open(dbPath));

        var used = service.RestoreNewest(dbPath);

        Assert.NotNull(used);
        Assert.Single(Directory.GetFiles(Temp.Path, "library.db.damaged-*"), f => !f.EndsWith("-wal", StringComparison.Ordinal) && !f.EndsWith("-shm", StringComparison.Ordinal));
        var reopened = LibraryDatabase.Open(dbPath);
        Assert.Single(new BookRepository(reopened).GetAll());
    }

    [Fact]
    public void RestoreNewest_NoBackups_ReturnsNullAndTouchesNothing()
    {
        Assert.Null(NewService().RestoreNewest(Database.FilePath));
        Assert.True(File.Exists(Database.FilePath));
    }
}
