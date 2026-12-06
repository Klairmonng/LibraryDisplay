using System.Globalization;
using LibraryDisplay.Core.Domain;
using LibraryDisplay.Core.Layout;

namespace LibraryDisplay.Core.Storage;

/// <summary>The owner's shelf arrangement per genre (spec §12.3), plus the genre's order mode.</summary>
public sealed class ShelfOrderRepository(LibraryDatabase database)
{
    /// <summary>Every stored slot (books of rainbow genres may still have stale rows; layout ignores them).</summary>
    public IReadOnlyDictionary<long, ShelfSlot> GetAll()
    {
        using var connection = database.OpenConnection();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT book_id, slot, position FROM shelf_positions";
        using var reader = command.ExecuteReader();
        var result = new Dictionary<long, ShelfSlot>();
        while (reader.Read())
        {
            result[reader.GetInt64(0)] = new ShelfSlot(reader.GetInt32(1), reader.GetInt32(2));
        }

        return result;
    }

    /// <summary>Replaces the genre's arrangement and switches it to manual order, in one transaction.</summary>
    public void SaveGenre(long genreId, IReadOnlyDictionary<long, ShelfSlot> arrangement)
    {
        ArgumentNullException.ThrowIfNull(arrangement);
        using var connection = database.OpenConnection();
        using var transaction = connection.BeginTransaction();
        DeleteGenreRows(connection, transaction, genreId);

        using (var insert = connection.CreateCommand())
        {
            insert.Transaction = transaction;
            insert.CommandText = """
                INSERT INTO shelf_positions (book_id, slot, position)
                SELECT $book, $slot, $position WHERE EXISTS (SELECT 1 FROM books WHERE id = $book AND genre_id = $genre)
                """;
            var book = insert.Parameters.Add("$book", Microsoft.Data.Sqlite.SqliteType.Integer);
            var slot = insert.Parameters.Add("$slot", Microsoft.Data.Sqlite.SqliteType.Integer);
            var position = insert.Parameters.Add("$position", Microsoft.Data.Sqlite.SqliteType.Integer);
            insert.Parameters.AddWithValue("$genre", genreId);
            foreach (var (bookId, shelfSlot) in arrangement)
            {
                book.Value = bookId;
                slot.Value = shelfSlot.Slot;
                position.Value = shelfSlot.Position;
                insert.ExecuteNonQuery();
            }
        }

        SetMode(connection, transaction, genreId, GenreOrder.Manual);
        transaction.Commit();
    }

    /// <summary>Forgets one book's slot (it moved to another genre: there it goes to the end of the arrangement).</summary>
    public void RemoveBook(long bookId)
    {
        using var connection = database.OpenConnection();
        using var command = connection.CreateCommand();
        command.CommandText = "DELETE FROM shelf_positions WHERE book_id = $book";
        command.Parameters.AddWithValue("$book", bookId);
        command.ExecuteNonQuery();
    }

    /// <summary>Back to colour order: the genre's rows are removed and the mode is rainbow.</summary>
    public void ResetGenre(long genreId)
    {
        using var connection = database.OpenConnection();
        using var transaction = connection.BeginTransaction();
        DeleteGenreRows(connection, transaction, genreId);
        SetMode(connection, transaction, genreId, GenreOrder.Rainbow);
        transaction.Commit();
    }

    private static void DeleteGenreRows(Microsoft.Data.Sqlite.SqliteConnection connection, Microsoft.Data.Sqlite.SqliteTransaction transaction, long genreId)
    {
        using var delete = connection.CreateCommand();
        delete.Transaction = transaction;
        delete.CommandText = "DELETE FROM shelf_positions WHERE book_id IN (SELECT id FROM books WHERE genre_id = $genre)";
        delete.Parameters.AddWithValue("$genre", genreId);
        delete.ExecuteNonQuery();
    }

    private static void SetMode(Microsoft.Data.Sqlite.SqliteConnection connection, Microsoft.Data.Sqlite.SqliteTransaction transaction, long genreId, GenreOrder order)
    {
        using var update = connection.CreateCommand();
        update.Transaction = transaction;
        update.CommandText = "UPDATE genres SET order_mode = $mode WHERE id = $id";
        update.Parameters.AddWithValue("$mode", order.ToDbValue());
        update.Parameters.AddWithValue("$id", genreId);
        if (update.ExecuteNonQuery() != 1)
        {
            throw new InvalidOperationException(string.Create(CultureInfo.InvariantCulture, $"Genre {genreId} does not exist."));
        }
    }
}
