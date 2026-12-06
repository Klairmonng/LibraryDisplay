using LibraryDisplay.Core.Domain;
using LibraryDisplay.Core.Search;

namespace LibraryDisplay.Core.Editing;

/// <summary>What the Manager's library list is narrowed to (spec §4.5). Null = any.</summary>
public sealed record LibraryFilterOptions(
    string? Text = null,
    long? GenreId = null,
    BookFormat? Format = null,
    ReadingStatus? Status = null);

/// <summary>
/// Filters the Manager's book list: genre, format and text over title, subtitle, authors and ISBN — the same
/// case/diacritics-insensitive, Latin ↔ Cyrillic matching as the Display's search. Sorted by title.
/// </summary>
public static class LibraryFilter
{
    public static IReadOnlyList<Book> Apply(IEnumerable<Book> books, LibraryFilterOptions filter)
    {
        ArgumentNullException.ThrowIfNull(books);
        ArgumentNullException.ThrowIfNull(filter);
        var query = new SearchableText(filter.Text);
        var digits = new string((filter.Text ?? string.Empty).Where(char.IsAsciiDigit).ToArray());

        return books
            .Where(b => filter.GenreId is null || b.GenreId == filter.GenreId)
            .Where(b => filter.Format is null || b.Format == filter.Format)
            .Where(b => filter.Status is null || b.ReadingStatus == filter.Status)
            .Where(b => query.IsEmpty || Matches(b, query, digits))
            .OrderBy(b => TextFolding.FoldWords(b.Title), StringComparer.Ordinal)
            .ThenBy(b => b.Id)
            .ToList();
    }

    private static bool Matches(Book book, SearchableText query, string digits)
    {
        if (new SearchableText(book.Title).Contains(query) ||
            new SearchableText(book.Subtitle).Contains(query) ||
            new SearchableText(book.Authors).Contains(query))
        {
            return true;
        }

        return digits.Length >= 4 &&
            ((book.Isbn13?.Contains(digits, StringComparison.Ordinal) ?? false) ||
             (book.Isbn10?.Contains(digits, StringComparison.Ordinal) ?? false));
    }
}
