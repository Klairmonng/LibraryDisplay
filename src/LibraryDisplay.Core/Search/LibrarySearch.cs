using LibraryDisplay.Core.Domain;

namespace LibraryDisplay.Core.Search;

public enum SearchMatch
{
    TitleStart = 0,
    TitleWordStart = 1,
    AuthorWordStart = 2,
    GenreName = 3,
    Substring = 4,
}

/// <summary>A hit: a book (with its genre) or a genre on its own.</summary>
public sealed record SearchResult(SearchMatch Match, Genre Genre, Book? Book)
{
    public bool IsGenre => Book is null;
}

/// <summary>
/// Pop-up search over titles, subtitles, authors and genre names (spec §3.8): case/diacritics-insensitive,
/// Latin ↔ Cyrillic via transliteration, ranked title start &gt; title word start &gt; author word start &gt;
/// genre name &gt; substring; ties by title.
/// </summary>
public static class LibrarySearch
{
    public const int DefaultMaxResults = 8;

    public static IReadOnlyList<SearchResult> Query(string? text, IEnumerable<Book> books, IEnumerable<Genre> genres, int maxResults = DefaultMaxResults)
    {
        ArgumentNullException.ThrowIfNull(books);
        ArgumentNullException.ThrowIfNull(genres);
        var query = new Searchable(text);
        if (query.IsEmpty || maxResults <= 0)
        {
            return [];
        }

        var genreList = genres.ToList();
        var genresById = genreList.ToDictionary(g => g.Id);
        var results = new List<(SearchResult Result, string SortTitle)>();

        foreach (var genre in genreList)
        {
            if (new Searchable(genre.Name).Contains(query))
            {
                results.Add((new SearchResult(SearchMatch.GenreName, genre, null), TextFolding.FoldWords(genre.Name)));
            }
        }

        foreach (var book in books)
        {
            if (!genresById.TryGetValue(book.GenreId, out var genre))
            {
                continue;
            }

            var match = MatchBook(book, query);
            if (match is { } m)
            {
                results.Add((new SearchResult(m, genre, book), TextFolding.FoldWords(book.Title)));
            }
        }

        return results
            .OrderBy(r => r.Result.Match)
            .ThenBy(r => r.SortTitle, StringComparer.Ordinal)
            .ThenBy(r => r.Result.Book?.Id ?? 0)
            .Take(maxResults)
            .Select(r => r.Result)
            .ToList();
    }

    private static SearchMatch? MatchBook(Book book, Searchable query)
    {
        var title = new Searchable(book.Title);
        if (title.StartsWith(query))
        {
            return SearchMatch.TitleStart;
        }

        if (title.WordStartsWith(query))
        {
            return SearchMatch.TitleWordStart;
        }

        var authors = new Searchable(book.Authors);
        if (authors.WordStartsWith(query))
        {
            return SearchMatch.AuthorWordStart;
        }

        if (title.Contains(query) || authors.Contains(query) || new Searchable(book.Subtitle).Contains(query))
        {
            return SearchMatch.Substring;
        }

        return null;
    }

    /// <summary>Text in two comparable forms: folded words, and the same transliterated to Latin.</summary>
    private readonly struct Searchable
    {
        private readonly string _folded;
        private readonly string _latin;

        public Searchable(string? text)
        {
            _folded = TextFolding.FoldWords(text);
            _latin = Transliterator.ToLatin(_folded);
        }

        public bool IsEmpty => _folded.Length == 0;

        public bool StartsWith(Searchable q) =>
            _folded.StartsWith(q._folded, StringComparison.Ordinal) || _latin.StartsWith(q._latin, StringComparison.Ordinal);

        public bool WordStartsWith(Searchable q) =>
            (" " + _folded).Contains(" " + q._folded, StringComparison.Ordinal) ||
            (" " + _latin).Contains(" " + q._latin, StringComparison.Ordinal);

        public bool Contains(Searchable q) =>
            _folded.Contains(q._folded, StringComparison.Ordinal) || _latin.Contains(q._latin, StringComparison.Ordinal);
    }
}
