using LibraryDisplay.Core.Domain;
using LibraryDisplay.Core.Layout;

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
        var query = new SearchableText(text);
        if (query.IsEmpty || maxResults <= 0)
        {
            return [];
        }

        var genreList = genres.ToList();
        var genresById = genreList.ToDictionary(g => g.Id);
        genresById.TryGetValue(VirtualGenres.ToBeReadGenreId, out var tbrGenre);
        var results = new List<(SearchResult Result, string SortTitle)>();

        foreach (var genre in genreList)
        {
            if (MatchesGenre(genre, query))
            {
                results.Add((new SearchResult(SearchMatch.GenreName, genre, null), TextFolding.FoldWords(genre.Name)));
            }
        }

        foreach (var book in books)
        {
            genresById.TryGetValue(book.GenreId, out var realGenre);
            var displayGenre = book.ReadingStatus == ReadingStatus.ToBeRead
                ? tbrGenre ?? realGenre
                : realGenre;
            if (displayGenre is null)
            {
                continue;
            }

            var match = MatchBook(book, query, displayGenre, realGenre);
            if (match is { } m)
            {
                results.Add((new SearchResult(m, displayGenre, book), TextFolding.FoldWords(book.Title)));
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

    private static bool MatchesGenre(Genre genre, SearchableText query)
    {
        if (new SearchableText(genre.Name).Contains(query))
        {
            return true;
        }

        return genre.Id == VirtualGenres.ToBeReadGenreId
            && genre.Keywords.Any(k => new SearchableText(k).Contains(query));
    }

    private static SearchMatch? MatchBook(Book book, SearchableText query, Genre displayGenre, Genre? realGenre)
    {
        var title = new SearchableText(book.Title);
        if (title.StartsWith(query))
        {
            return SearchMatch.TitleStart;
        }

        if (title.WordStartsWith(query))
        {
            return SearchMatch.TitleWordStart;
        }

        var authors = new SearchableText(book.Authors);
        if (authors.WordStartsWith(query))
        {
            return SearchMatch.AuthorWordStart;
        }

        if (title.Contains(query) || authors.Contains(query) || new SearchableText(book.Subtitle).Contains(query))
        {
            return SearchMatch.Substring;
        }

        if (book.ReadingStatus == ReadingStatus.ToBeRead)
        {
            if (MatchesGenre(displayGenre, query)
                || (realGenre is not null && new SearchableText(realGenre.Name).Contains(query))
                || VirtualGenres.ToBeRead.Keywords.Any(k => new SearchableText(k).Contains(query)))
            {
                return SearchMatch.Substring;
            }
        }

        return null;
    }
}
