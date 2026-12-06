using System.Globalization;
using LibraryDisplay.Core.Domain;
using Microsoft.Data.Sqlite;

namespace LibraryDisplay.Core.Storage;

/// <summary>CRUD for <c>books</c>. Parameterised SQL only.</summary>
public sealed class BookRepository(LibraryDatabase database)
{
    private const string Columns =
        "id, title, subtitle, authors, language, format, isbn13, isbn10, source, source_ref, page_count, " +
        "height_mm, width_mm, thickness_mm, cover_file, spine_color, spine_color_manual, genre_id, summary, " +
        "summary_manual, description_raw, added_at, reading_status";

    private const string InsertSql = """
        INSERT INTO books (title, subtitle, authors, language, format, isbn13, isbn10, source, source_ref, page_count,
          height_mm, width_mm, thickness_mm, cover_file, spine_color, spine_color_manual, genre_id, summary,
          summary_manual, description_raw, added_at, reading_status)
        VALUES ($title, $subtitle, $authors, $language, $format, $isbn13, $isbn10, $source, $source_ref, $page_count,
          $height_mm, $width_mm, $thickness_mm, $cover_file, $spine_color, $spine_color_manual, $genre_id, $summary,
          $summary_manual, $description_raw, $added_at, $reading_status)
        RETURNING id
        """;

    public IReadOnlyList<Book> GetAll()
    {
        using var connection = database.OpenConnection();
        using var command = connection.CreateCommand();
        command.CommandText = $"SELECT {Columns} FROM books ORDER BY id";
        return ReadAll(command);
    }

    public Book? Get(long id)
    {
        using var connection = database.OpenConnection();
        using var command = connection.CreateCommand();
        command.CommandText = $"SELECT {Columns} FROM books WHERE id = $id";
        command.Parameters.AddWithValue("$id", id);
        return ReadAll(command).FirstOrDefault();
    }

    /// <summary>Books with the same ISBN-13 and format (duplicate check, spec §4.1).</summary>
    public IReadOnlyList<Book> FindByIsbn13AndFormat(string isbn13, BookFormat format)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(isbn13);
        using var connection = database.OpenConnection();
        using var command = connection.CreateCommand();
        command.CommandText = $"SELECT {Columns} FROM books WHERE isbn13 = $isbn AND format = $format ORDER BY id";
        command.Parameters.AddWithValue("$isbn", isbn13);
        command.Parameters.AddWithValue("$format", format.ToDbValue());
        return ReadAll(command);
    }

    /// <summary>Inserts the book (its <see cref="Book.Id"/> is ignored) and returns the new id.</summary>
    public long Insert(Book book)
    {
        ArgumentNullException.ThrowIfNull(book);
        using var connection = database.OpenConnection();
        using var command = connection.CreateCommand();
        command.CommandText = InsertSql;
        Bind(command, book);
        return Convert.ToInt64(command.ExecuteScalar(), CultureInfo.InvariantCulture);
    }

    /// <summary>Inserts all <paramref name="books"/> in one SQLite transaction and returns their new ids in order.</summary>
    public IReadOnlyList<long> InsertMany(IReadOnlyList<Book> books)
    {
        ArgumentNullException.ThrowIfNull(books);
        if (books.Count == 0)
        {
            return [];
        }

        using var connection = database.OpenConnection();
        using var transaction = connection.BeginTransaction();
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = InsertSql;
        var parameters = PrepareInsertParameters(command);
        command.Prepare();

        var ids = new List<long>(books.Count);
        foreach (var book in books)
        {
            ArgumentNullException.ThrowIfNull(book);
            SetParameters(parameters, book);
            ids.Add(Convert.ToInt64(command.ExecuteScalar(), CultureInfo.InvariantCulture));
        }

        transaction.Commit();
        return ids;
    }

    public void Update(Book book)
    {
        ArgumentNullException.ThrowIfNull(book);
        using var connection = database.OpenConnection();
        using var command = connection.CreateCommand();
        command.CommandText = """
            UPDATE books SET title = $title, subtitle = $subtitle, authors = $authors, language = $language,
              format = $format, isbn13 = $isbn13, isbn10 = $isbn10, source = $source, source_ref = $source_ref,
              page_count = $page_count, height_mm = $height_mm, width_mm = $width_mm, thickness_mm = $thickness_mm,
              cover_file = $cover_file, spine_color = $spine_color, spine_color_manual = $spine_color_manual,
              genre_id = $genre_id, summary = $summary, summary_manual = $summary_manual,
              description_raw = $description_raw, added_at = $added_at, reading_status = $reading_status
            WHERE id = $id
            """;
        Bind(command, book);
        command.Parameters.AddWithValue("$id", book.Id);
        if (command.ExecuteNonQuery() != 1)
        {
            throw new KeyNotFoundException($"Book {book.Id} does not exist.");
        }
    }

    /// <summary>Sets only the cover file name (after the cover image is saved as covers\{id}.jpg).</summary>
    public void SetCoverFile(long id, string? coverFile)
    {
        using var connection = database.OpenConnection();
        using var command = connection.CreateCommand();
        command.CommandText = "UPDATE books SET cover_file = $cover WHERE id = $id";
        command.Parameters.AddWithValue("$id", id);
        command.Parameters.AddWithValue("$cover", (object?)coverFile ?? DBNull.Value);
        command.ExecuteNonQuery();
    }

    /// <summary>Moves a book between Owned and To Be Read while preserving its genre.</summary>
    public void SetReadingStatus(long id, ReadingStatus status)
    {
        using var connection = database.OpenConnection();
        using var command = connection.CreateCommand();
        command.CommandText = "UPDATE books SET reading_status = $status WHERE id = $id";
        command.Parameters.AddWithValue("$id", id);
        command.Parameters.AddWithValue("$status", status.ToDbValue());
        if (command.ExecuteNonQuery() != 1)
        {
            throw new KeyNotFoundException($"Book {id} does not exist.");
        }
    }

    /// <summary>Books missing a cover image or summary (for resumable background enrichment), ordered by id.</summary>
    public IReadOnlyList<Book> GetNeedingEnrichment()
    {
        using var connection = database.OpenConnection();
        using var command = connection.CreateCommand();
        command.CommandText = $"SELECT {Columns} FROM books WHERE cover_file IS NULL OR cover_file = '' OR (summary = '' AND summary_manual = 0) ORDER BY id";
        return ReadAll(command);
    }

    /// <summary>Returns false when the book did not exist.</summary>
    public bool Delete(long id)
    {
        using var connection = database.OpenConnection();
        using var command = connection.CreateCommand();
        command.CommandText = "DELETE FROM books WHERE id = $id";
        command.Parameters.AddWithValue("$id", id);
        return command.ExecuteNonQuery() == 1;
    }

    private static void Bind(SqliteCommand command, Book book)
    {
        var p = PrepareInsertParameters(command);
        SetParameters(p, book);
    }

    private static InsertParameters PrepareInsertParameters(SqliteCommand command)
    {
        var p = command.Parameters;
        return new InsertParameters(
            p.Add("$title", SqliteType.Text),
            p.Add("$subtitle", SqliteType.Text),
            p.Add("$authors", SqliteType.Text),
            p.Add("$language", SqliteType.Text),
            p.Add("$format", SqliteType.Text),
            p.Add("$isbn13", SqliteType.Text),
            p.Add("$isbn10", SqliteType.Text),
            p.Add("$source", SqliteType.Text),
            p.Add("$source_ref", SqliteType.Text),
            p.Add("$page_count", SqliteType.Integer),
            p.Add("$height_mm", SqliteType.Real),
            p.Add("$width_mm", SqliteType.Real),
            p.Add("$thickness_mm", SqliteType.Real),
            p.Add("$cover_file", SqliteType.Text),
            p.Add("$spine_color", SqliteType.Text),
            p.Add("$spine_color_manual", SqliteType.Integer),
            p.Add("$genre_id", SqliteType.Integer),
            p.Add("$summary", SqliteType.Text),
            p.Add("$summary_manual", SqliteType.Integer),
            p.Add("$description_raw", SqliteType.Text),
            p.Add("$added_at", SqliteType.Text),
            p.Add("$reading_status", SqliteType.Text));
    }

    private static void SetParameters(InsertParameters p, Book book)
    {
        p.Title.Value = book.Title;
        p.Subtitle.Value = Nullable(book.Subtitle);
        p.Authors.Value = book.Authors;
        p.Language.Value = Nullable(book.Language);
        p.Format.Value = book.Format.ToDbValue();
        p.Isbn13.Value = Nullable(book.Isbn13);
        p.Isbn10.Value = Nullable(book.Isbn10);
        p.Source.Value = book.Source.ToDbValue();
        p.SourceRef.Value = Nullable(book.SourceRef);
        p.PageCount.Value = (object?)book.PageCount ?? DBNull.Value;
        p.HeightMm.Value = (object?)book.Dimensions.HeightMm ?? DBNull.Value;
        p.WidthMm.Value = (object?)book.Dimensions.WidthMm ?? DBNull.Value;
        p.ThicknessMm.Value = (object?)book.Dimensions.ThicknessMm ?? DBNull.Value;
        p.CoverFile.Value = Nullable(book.CoverFile);
        p.SpineColor.Value = book.SpineColor.ToHex();
        p.SpineColorManual.Value = book.SpineColorManual ? 1 : 0;
        p.GenreId.Value = book.GenreId;
        p.Summary.Value = book.Summary;
        p.SummaryManual.Value = book.SummaryManual ? 1 : 0;
        p.DescriptionRaw.Value = Nullable(book.DescriptionRaw);
        p.AddedAt.Value = book.AddedAt.UtcDateTime.ToString("O", CultureInfo.InvariantCulture);
        p.ReadingStatus.Value = book.ReadingStatus.ToDbValue();

        static object Nullable(string? value) => value is null ? DBNull.Value : value;
    }

    private sealed record InsertParameters(
        SqliteParameter Title,
        SqliteParameter Subtitle,
        SqliteParameter Authors,
        SqliteParameter Language,
        SqliteParameter Format,
        SqliteParameter Isbn13,
        SqliteParameter Isbn10,
        SqliteParameter Source,
        SqliteParameter SourceRef,
        SqliteParameter PageCount,
        SqliteParameter HeightMm,
        SqliteParameter WidthMm,
        SqliteParameter ThicknessMm,
        SqliteParameter CoverFile,
        SqliteParameter SpineColor,
        SqliteParameter SpineColorManual,
        SqliteParameter GenreId,
        SqliteParameter Summary,
        SqliteParameter SummaryManual,
        SqliteParameter DescriptionRaw,
        SqliteParameter AddedAt,
        SqliteParameter ReadingStatus);

    private static List<Book> ReadAll(SqliteCommand command)
    {
        var books = new List<Book>();
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            books.Add(new Book
            {
                Id = reader.GetInt64(0),
                Title = reader.GetString(1),
                Subtitle = StringOrNull(reader, 2),
                Authors = reader.GetString(3),
                Language = StringOrNull(reader, 4),
                Format = BookFormats.FromDbValue(reader.GetString(5)),
                Isbn13 = StringOrNull(reader, 6),
                Isbn10 = StringOrNull(reader, 7),
                Source = BookSources.FromDbValue(reader.GetString(8)),
                SourceRef = StringOrNull(reader, 9),
                PageCount = reader.IsDBNull(10) ? null : reader.GetInt32(10),
                Dimensions = new Dimensions(DoubleOrNull(reader, 11), DoubleOrNull(reader, 12), DoubleOrNull(reader, 13)),
                CoverFile = StringOrNull(reader, 14),
                SpineColor = Rgb.TryParseHex(reader.GetString(15), out var color) ? color : Rgb.NeutralGrey,
                SpineColorManual = reader.GetInt64(16) == 1,
                GenreId = reader.GetInt64(17),
                Summary = reader.GetString(18),
                SummaryManual = reader.GetInt64(19) == 1,
                DescriptionRaw = StringOrNull(reader, 20),
                AddedAt = DateTimeOffset.Parse(reader.GetString(21), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal),
                ReadingStatus = ReadingStatuses.FromDbValue(reader.GetString(22)),
            });
        }

        return books;

        static string? StringOrNull(SqliteDataReader r, int i) => r.IsDBNull(i) ? null : r.GetString(i);
        static double? DoubleOrNull(SqliteDataReader r, int i) => r.IsDBNull(i) ? null : r.GetDouble(i);
    }
}
