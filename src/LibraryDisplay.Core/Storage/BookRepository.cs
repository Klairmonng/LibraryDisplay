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
        "summary_manual, description_raw, added_at";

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
        command.CommandText = """
            INSERT INTO books (title, subtitle, authors, language, format, isbn13, isbn10, source, source_ref, page_count,
              height_mm, width_mm, thickness_mm, cover_file, spine_color, spine_color_manual, genre_id, summary,
              summary_manual, description_raw, added_at)
            VALUES ($title, $subtitle, $authors, $language, $format, $isbn13, $isbn10, $source, $source_ref, $page_count,
              $height_mm, $width_mm, $thickness_mm, $cover_file, $spine_color, $spine_color_manual, $genre_id, $summary,
              $summary_manual, $description_raw, $added_at)
            RETURNING id
            """;
        Bind(command, book);
        return Convert.ToInt64(command.ExecuteScalar(), CultureInfo.InvariantCulture);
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
              description_raw = $description_raw, added_at = $added_at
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
        var p = command.Parameters;
        p.AddWithValue("$title", book.Title);
        p.AddWithValue("$subtitle", Nullable(book.Subtitle));
        p.AddWithValue("$authors", book.Authors);
        p.AddWithValue("$language", Nullable(book.Language));
        p.AddWithValue("$format", book.Format.ToDbValue());
        p.AddWithValue("$isbn13", Nullable(book.Isbn13));
        p.AddWithValue("$isbn10", Nullable(book.Isbn10));
        p.AddWithValue("$source", book.Source.ToDbValue());
        p.AddWithValue("$source_ref", Nullable(book.SourceRef));
        p.AddWithValue("$page_count", (object?)book.PageCount ?? DBNull.Value);
        p.AddWithValue("$height_mm", (object?)book.Dimensions.HeightMm ?? DBNull.Value);
        p.AddWithValue("$width_mm", (object?)book.Dimensions.WidthMm ?? DBNull.Value);
        p.AddWithValue("$thickness_mm", (object?)book.Dimensions.ThicknessMm ?? DBNull.Value);
        p.AddWithValue("$cover_file", Nullable(book.CoverFile));
        p.AddWithValue("$spine_color", book.SpineColor.ToHex());
        p.AddWithValue("$spine_color_manual", book.SpineColorManual ? 1 : 0);
        p.AddWithValue("$genre_id", book.GenreId);
        p.AddWithValue("$summary", book.Summary);
        p.AddWithValue("$summary_manual", book.SummaryManual ? 1 : 0);
        p.AddWithValue("$description_raw", Nullable(book.DescriptionRaw));
        p.AddWithValue("$added_at", book.AddedAt.UtcDateTime.ToString("O", CultureInfo.InvariantCulture));

        static object Nullable(string? value) => value is null ? DBNull.Value : value;
    }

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
            });
        }

        return books;

        static string? StringOrNull(SqliteDataReader r, int i) => r.IsDBNull(i) ? null : r.GetString(i);
        static double? DoubleOrNull(SqliteDataReader r, int i) => r.IsDBNull(i) ? null : r.GetDouble(i);
    }
}
