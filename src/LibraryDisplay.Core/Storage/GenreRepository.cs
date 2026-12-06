using LibraryDisplay.Core.Domain;
using Microsoft.Data.Sqlite;

namespace LibraryDisplay.Core.Storage;

/// <summary>Genres (bookcase groups). "Other" always exists and cannot be deleted.</summary>
public sealed class GenreRepository(LibraryDatabase database)
{
    private const string SelectColumns = "SELECT id, name, sort_order, keywords, is_other, order_mode, bookcase_style FROM genres";

    /// <summary>All genres in display order.</summary>
    public IReadOnlyList<Genre> GetAll()
    {
        using var connection = database.OpenConnection();
        using var command = connection.CreateCommand();
        command.CommandText = SelectColumns + " ORDER BY sort_order, id";
        return ReadAll(command);
    }

    public Genre? Get(long id)
    {
        using var connection = database.OpenConnection();
        using var command = connection.CreateCommand();
        command.CommandText = SelectColumns + " WHERE id = $id";
        command.Parameters.AddWithValue("$id", id);
        return ReadAll(command).FirstOrDefault();
    }

    public Genre GetOther()
    {
        using var connection = database.OpenConnection();
        using var command = connection.CreateCommand();
        command.CommandText = SelectColumns + " WHERE is_other = 1";
        return ReadAll(command).FirstOrDefault()
            ?? throw new InvalidOperationException("The library has no Other genre.");
    }

    /// <summary>Adds a genre just before "Other"; returns it with its new id.</summary>
    public Genre Add(string name, IEnumerable<string> keywords)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        using var connection = database.OpenConnection();
        using var transaction = connection.BeginTransaction();

        var otherOrder = Convert.ToInt32(
            LibraryDatabase.ExecuteScalar(connection, "SELECT sort_order FROM genres WHERE is_other = 1", transaction),
            System.Globalization.CultureInfo.InvariantCulture);
        LibraryDatabase.ExecuteScalar(connection, "UPDATE genres SET sort_order = sort_order + 1 WHERE is_other = 1", transaction);

        using var insert = connection.CreateCommand();
        insert.Transaction = transaction;
        insert.CommandText = "INSERT INTO genres (name, sort_order, keywords, is_other) VALUES ($name, $order, $keywords, 0) RETURNING id";
        insert.Parameters.AddWithValue("$name", name.Trim());
        insert.Parameters.AddWithValue("$order", otherOrder);
        insert.Parameters.AddWithValue("$keywords", KeywordList.Join(keywords));
        var id = Convert.ToInt64(insert.ExecuteScalar(), System.Globalization.CultureInfo.InvariantCulture);
        transaction.Commit();

        return new Genre(id, name.Trim(), otherOrder, KeywordList.Split(KeywordList.Join(keywords)), IsOther: false);
    }

    /// <summary>Saves name, keywords and bookcase style (sort order and the Other flag are not changed here).</summary>
    public void Update(Genre genre)
    {
        ArgumentNullException.ThrowIfNull(genre);
        ArgumentException.ThrowIfNullOrWhiteSpace(genre.Name);
        using var connection = database.OpenConnection();
        using var command = connection.CreateCommand();
        command.CommandText = "UPDATE genres SET name = $name, keywords = $keywords, bookcase_style = $style WHERE id = $id";
        command.Parameters.AddWithValue("$id", genre.Id);
        command.Parameters.AddWithValue("$name", genre.Name.Trim());
        command.Parameters.AddWithValue("$keywords", KeywordList.Join(genre.Keywords));
        command.Parameters.AddWithValue("$style", genre.Style.ToDbValue());
        if (command.ExecuteNonQuery() != 1)
        {
            throw new KeyNotFoundException($"Genre {genre.Id} does not exist.");
        }
    }

    /// <summary>Sets the bookcase style for a genre (including "Other").</summary>
    public void SetStyle(long genreId, BookcaseStyle style)
    {
        using var connection = database.OpenConnection();
        using var command = connection.CreateCommand();
        command.CommandText = "UPDATE genres SET bookcase_style = $style WHERE id = $id";
        command.Parameters.AddWithValue("$id", genreId);
        command.Parameters.AddWithValue("$style", style.ToDbValue());
        if (command.ExecuteNonQuery() != 1)
        {
            throw new KeyNotFoundException($"Genre {genreId} does not exist.");
        }
    }

    /// <summary>Sets the display order to the given id sequence; ids not listed keep their relative order after them.</summary>
    public void Reorder(IReadOnlyList<long> orderedIds)
    {
        ArgumentNullException.ThrowIfNull(orderedIds);
        using var connection = database.OpenConnection();
        using var transaction = connection.BeginTransaction();

        var all = new List<long>();
        using (var select = connection.CreateCommand())
        {
            select.Transaction = transaction;
            select.CommandText = "SELECT id FROM genres ORDER BY sort_order, id";
            using var reader = select.ExecuteReader();
            while (reader.Read())
            {
                all.Add(reader.GetInt64(0));
            }
        }

        var final = orderedIds.Where(all.Contains).Distinct().Concat(all.Where(id => !orderedIds.Contains(id))).ToList();
        for (var i = 0; i < final.Count; i++)
        {
            using var update = connection.CreateCommand();
            update.Transaction = transaction;
            update.CommandText = "UPDATE genres SET sort_order = $order WHERE id = $id";
            update.Parameters.AddWithValue("$order", i);
            update.Parameters.AddWithValue("$id", final[i]);
            update.ExecuteNonQuery();
        }

        transaction.Commit();
    }

    /// <summary>Deletes a genre, moving its books to "Other" (spec §4.4). Returns the number of books moved.</summary>
    /// <exception cref="InvalidOperationException">The genre is "Other".</exception>
    public int Delete(long id)
    {
        using var connection = database.OpenConnection();
        using var transaction = connection.BeginTransaction();

        using var check = connection.CreateCommand();
        check.Transaction = transaction;
        check.CommandText = "SELECT is_other FROM genres WHERE id = $id";
        check.Parameters.AddWithValue("$id", id);
        var isOther = check.ExecuteScalar();
        if (isOther is null)
        {
            throw new KeyNotFoundException($"Genre {id} does not exist.");
        }

        if (Convert.ToInt64(isOther, System.Globalization.CultureInfo.InvariantCulture) == 1)
        {
            throw new InvalidOperationException("The Other genre cannot be deleted.");
        }

        using var move = connection.CreateCommand();
        move.Transaction = transaction;
        move.CommandText = "UPDATE books SET genre_id = (SELECT id FROM genres WHERE is_other = 1) WHERE genre_id = $id";
        move.Parameters.AddWithValue("$id", id);
        var moved = move.ExecuteNonQuery();

        using var delete = connection.CreateCommand();
        delete.Transaction = transaction;
        delete.CommandText = "DELETE FROM genres WHERE id = $id";
        delete.Parameters.AddWithValue("$id", id);
        delete.ExecuteNonQuery();

        transaction.Commit();
        return moved;
    }

    private static List<Genre> ReadAll(SqliteCommand command)
    {
        var result = new List<Genre>();
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            result.Add(new Genre(
                reader.GetInt64(0),
                reader.GetString(1),
                reader.GetInt32(2),
                KeywordList.Split(reader.GetString(3)),
                reader.GetInt64(4) == 1)
            {
                Order = GenreOrders.FromDbValue(reader.GetString(5)),
                Style = BookcaseStyles.FromDbValue(reader.GetString(6)),
            });
        }

        return result;
    }
}
