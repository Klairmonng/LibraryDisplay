using System.Globalization;
using LibraryDisplay.Core.Domain;
using LibraryDisplay.Core.Editing;
using LibraryDisplay.Core.Metadata;
using LibraryDisplay.Core.Search;

namespace LibraryDisplay.Core.Import;

/// <summary>
/// Auto-detects Goodreads, StoryGraph, Calibre, and Generic CSV schemas, parses rows safely (truncating over-long
/// titles and dropping bad page counts rather than aborting), and flags existing and intra-CSV duplicates.
/// </summary>
public static class CsvImportParser
{
    private static readonly HashSet<string> StatusShelfNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "read", "to-read", "currently-reading", "want-to-read", "want to read", "to be read", "tbr",
        "did-not-finish", "dnf", "owned", "wishlist", "за четене",
    };

    private static readonly HashSet<string> TbrValues = new(StringComparer.OrdinalIgnoreCase)
    {
        "to-read", "to be read", "tbr", "want-to-read", "want to read", "wishlist", "за четене",
    };

    private static readonly HashSet<string> CalibreEbookExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        "epub", "mobi", "azw", "azw3", "pdf", "kfx", "fb2", "djvu", "cbz", "cbr", "lit", "lrf", "rtf", "txt",
    };

    private static readonly HashSet<string> CalibreAudioExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        "mp3", "m4b", "m4a", "aac", "ogg", "flac", "wav", "audiobook",
    };

    private static readonly Dictionary<string, string> Iso6392To1 = new(StringComparer.OrdinalIgnoreCase)
    {
        ["eng"] = "en",
        ["bul"] = "bg",
        ["deu"] = "de",
        ["ger"] = "de",
        ["fra"] = "fr",
        ["fre"] = "fr",
        ["spa"] = "es",
        ["rus"] = "ru",
        ["ita"] = "it",
        ["por"] = "pt",
        ["jpn"] = "ja",
        ["zho"] = "zh",
        ["chi"] = "zh",
        ["pol"] = "pl",
        ["ces"] = "cs",
        ["cze"] = "cs",
        ["ukr"] = "uk",
        ["tur"] = "tr",
        ["ell"] = "el",
        ["gre"] = "el",
        ["nld"] = "nl",
        ["dut"] = "nl",
        ["swe"] = "sv",
        ["nor"] = "no",
        ["dan"] = "da",
        ["fin"] = "fi",
        ["ron"] = "ro",
        ["rum"] = "ro",
        ["hun"] = "hu",
        ["srp"] = "sr",
        ["hrv"] = "hr",
        ["kor"] = "ko",
        ["ara"] = "ar",
        ["heb"] = "he",
    };

    public static CsvSourceFormat DetectFormat(IReadOnlyList<string> headers)
    {
        ArgumentNullException.ThrowIfNull(headers);
        var set = new HashSet<string>(headers.Select(h => h.Trim()), StringComparer.OrdinalIgnoreCase);

        if (set.Contains("Exclusive Shelf") || (set.Contains("Bookshelves") && set.Contains("ISBN13") && set.Contains("Author")))
        {
            return CsvSourceFormat.Goodreads;
        }

        if (set.Contains("Read Status") || set.Contains("ISBN/UID"))
        {
            return CsvSourceFormat.StoryGraph;
        }

        if (set.Contains("identifiers") && (set.Contains("authors") || set.Contains("author_sort")))
        {
            return CsvSourceFormat.Calibre;
        }

        return CsvSourceFormat.Generic;
    }

    public static CsvImportPreview BuildPreview(
        string csvText,
        IReadOnlyList<Book> existingBooks,
        BookFormat defaultFormat = BookFormat.Paperback)
    {
        ArgumentNullException.ThrowIfNull(csvText);
        ArgumentNullException.ThrowIfNull(existingBooks);

        var records = CsvReader.Read(csvText);
        if (records.Count == 0)
        {
            return new CsvImportPreview(CsvSourceFormat.Generic, [], [], new HashSet<int>(), new HashSet<int>(), 0);
        }

        var headers = records[0].Fields;
        var format = DetectFormat(headers);
        var columns = BuildColumnIndex(headers);

        var rows = new List<CsvParsedRow>();
        var shelvesSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var shelvesOrdered = new List<string>();
        var invalidCount = 0;

        for (var i = 1; i < records.Count; i++)
        {
            var record = records[i];
            var parsed = ParseRow(format, record, columns);
            if (parsed is null)
            {
                invalidCount++;
                continue;
            }

            rows.Add(parsed);
            foreach (var shelf in parsed.Shelves)
            {
                if (shelvesSet.Add(shelf))
                {
                    shelvesOrdered.Add(shelf);
                }
            }
        }

        var (duplicates, intraDuplicates) = DetectDuplicates(rows, existingBooks, defaultFormat);
        return new CsvImportPreview(format, rows, shelvesOrdered, duplicates, intraDuplicates, invalidCount);
    }

    private static Dictionary<string, int> BuildColumnIndex(IReadOnlyList<string> headers)
    {
        var map = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < headers.Count; i++)
        {
            var key = headers[i].Trim();
            if (key.Length > 0 && !map.ContainsKey(key))
            {
                map[key] = i;
            }
        }

        return map;
    }

    private static CsvParsedRow? ParseRow(CsvSourceFormat format, CsvRecord record, Dictionary<string, int> columns) => format switch
    {
        CsvSourceFormat.Goodreads => ParseGoodreads(record, columns),
        CsvSourceFormat.StoryGraph => ParseStoryGraph(record, columns),
        CsvSourceFormat.Calibre => ParseCalibre(record, columns),
        _ => ParseGeneric(record, columns),
    };

    private static CsvParsedRow? ParseGoodreads(CsvRecord record, Dictionary<string, int> columns)
    {
        var warnings = new List<string>();
        var title = SanitizeTitle(Field(record, columns, "Title"), warnings);
        if (title is null)
        {
            return null;
        }

        var authorList = new List<string>();
        AddIfNotBlank(authorList, Field(record, columns, "Author"));
        foreach (var extra in SplitTokens(Field(record, columns, "Additional Authors"), ','))
        {
            authorList.Add(extra);
        }

        var authors = BookDraftRules.NormalizeAuthors(string.Join("; ", authorList));
        var (isbn13, isbn10) = ParseIsbnPair(
            StripExcelWrapper(Field(record, columns, "ISBN13")),
            StripExcelWrapper(Field(record, columns, "ISBN")),
            warnings);

        var bookFormat = FormatNormalizer.Normalize(Field(record, columns, "Binding"));
        var pageCount = ParsePageCount(Field(record, columns, "Number of Pages"), warnings);

        var exclusiveShelf = Field(record, columns, "Exclusive Shelf")?.Trim();
        var shelves = CollectDistinct([exclusiveShelf], SplitTokens(Field(record, columns, "Bookshelves"), ','));
        var status = IsTbrValue(exclusiveShelf) ? ReadingStatus.ToBeRead : ReadingStatus.Owned;
        var genreHint = BuildGenreHint(shelves);

        // Deliberately ignore "My Review" — owner reviews are not book summaries.
        return new CsvParsedRow(
            record.RowNumber,
            title,
            authors,
            isbn13,
            isbn10,
            bookFormat,
            pageCount,
            status,
            shelves,
            genreHint,
            string.Empty,
            null,
            JoinWarnings(warnings));
    }

    private static CsvParsedRow? ParseStoryGraph(CsvRecord record, Dictionary<string, int> columns)
    {
        var warnings = new List<string>();
        var title = SanitizeTitle(Field(record, columns, "Title"), warnings);
        if (title is null)
        {
            return null;
        }

        var authorsRaw = Field(record, columns, "Authors");
        var authors = NormalizeMultiAuthors(authorsRaw, ',', ';');
        var rawUid = Field(record, columns, "ISBN/UID")?.Trim();
        string? isbn13 = null;
        string? isbn10 = null;
        if (!string.IsNullOrWhiteSpace(rawUid) && IsbnParser.TryParse(rawUid, out var parsedIsbn))
        {
            isbn13 = parsedIsbn.Isbn13;
            isbn10 = parsedIsbn.Isbn10;
        }

        var bookFormat = FormatNormalizer.Normalize(Field(record, columns, "Format"));
        var pageCount = ParsePageCount(FirstField(record, columns, "Page Count", "Pages", "Number of Pages"), warnings);
        var readStatus = Field(record, columns, "Read Status")?.Trim();
        var tags = SplitTokens(Field(record, columns, "Tags"), ',');
        var moods = SplitTokens(Field(record, columns, "Moods"), ',');
        var shelves = CollectDistinct([readStatus], tags);
        var status = IsTbrValue(readStatus) || tags.Any(IsTbrValue) ? ReadingStatus.ToBeRead : ReadingStatus.Owned;
        var genreHint = BuildGenreHint(tags.Concat(moods));
        var language = ParseLanguage(Field(record, columns, "Language"));

        return new CsvParsedRow(
            record.RowNumber,
            title,
            authors,
            isbn13,
            isbn10,
            bookFormat,
            pageCount,
            status,
            shelves,
            genreHint,
            string.Empty,
            language,
            JoinWarnings(warnings));
    }

    private static CsvParsedRow? ParseCalibre(CsvRecord record, Dictionary<string, int> columns)
    {
        var warnings = new List<string>();
        var title = SanitizeTitle(Field(record, columns, "title"), warnings);
        if (title is null)
        {
            return null;
        }

        var authorsRaw = Field(record, columns, "authors");
        var authors = string.IsNullOrWhiteSpace(authorsRaw)
            ? string.Empty
            : BookDraftRules.NormalizeAuthors(authorsRaw.Replace(" & ", "; ", StringComparison.Ordinal));

        var (isbn13, isbn10) = ExtractCalibreIsbn(
            Field(record, columns, "identifiers"),
            Field(record, columns, "isbn"),
            warnings);

        var bookFormat = ParseCalibreFormat(Field(record, columns, "formats"));
        var pageCount = ParsePageCount(FirstField(record, columns, "pages", "page_count"), warnings);
        var tags = SplitTokens(Field(record, columns, "tags"), ',');
        var status = tags.Any(IsTbrValue) ? ReadingStatus.ToBeRead : ReadingStatus.Owned;
        var genreHint = BuildGenreHint(tags);
        var summary = SummaryShortener.Shorten(Field(record, columns, "comments"));
        var language = ParseLanguage(Field(record, columns, "languages"));

        return new CsvParsedRow(
            record.RowNumber,
            title,
            authors,
            isbn13,
            isbn10,
            bookFormat,
            pageCount,
            status,
            tags,
            genreHint,
            summary,
            language,
            JoinWarnings(warnings));
    }

    private static CsvParsedRow? ParseGeneric(CsvRecord record, Dictionary<string, int> columns)
    {
        var warnings = new List<string>();
        var title = SanitizeTitle(FirstField(record, columns, "title", "name", "book title", "заглавие"), warnings);
        if (title is null)
        {
            return null;
        }

        var authorsRaw = FirstField(record, columns, "authors", "author", "writer", "автори", "автор");
        var authors = BookDraftRules.NormalizeAuthors(authorsRaw);

        var (isbn13, isbn10) = ParseIsbnPair(
            StripExcelWrapper(FirstField(record, columns, "isbn13", "isbn-13", "isbn 13")),
            StripExcelWrapper(FirstField(record, columns, "isbn", "isbn10", "isbn-10", "isbn 10")),
            warnings);

        var bookFormat = FormatNormalizer.Normalize(FirstField(record, columns, "format", "binding", "edition format", "формат"));
        var pageCount = ParsePageCount(FirstField(record, columns, "pages", "page_count", "page count", "number of pages", "страници"), warnings);
        var statusRaw = FirstField(record, columns, "status", "reading_status", "reading status", "read status", "статус");
        var shelfRaw = FirstField(record, columns, "genre", "genres", "shelf", "shelves", "category", "categories", "tags", "жанр");
        var shelves = SplitTokens(shelfRaw, ',', ';');
        var status = IsTbrValue(statusRaw) || shelves.Any(IsTbrValue) ? ReadingStatus.ToBeRead : ReadingStatus.Owned;
        var genreHint = BuildGenreHint(shelves);
        var summary = SummaryShortener.Shorten(FirstField(record, columns, "summary", "description", "blurb", "резюме"));
        var language = ParseLanguage(FirstField(record, columns, "language", "lang", "languages", "език"));

        return new CsvParsedRow(
            record.RowNumber,
            title,
            authors,
            isbn13,
            isbn10,
            bookFormat,
            pageCount,
            status,
            shelves,
            genreHint,
            summary,
            language,
            JoinWarnings(warnings));
    }

    private static (HashSet<int> Existing, HashSet<int> IntraCsv) DetectDuplicates(
        IReadOnlyList<CsvParsedRow> rows,
        IReadOnlyList<Book> existingBooks,
        BookFormat defaultFormat)
    {
        var existingByIsbn = new HashSet<(string Isbn13, BookFormat Format)>();
        var existingByTitleAuthor = new HashSet<(string Title, string Authors)>();
        var existingNoIsbnByTitleAuthor = new HashSet<(string Title, string Authors)>();

        foreach (var book in existingBooks)
        {
            var foldedKey = (TextFolding.FoldWords(book.Title), TextFolding.FoldWords(book.Authors));
            existingByTitleAuthor.Add(foldedKey);
            if (!string.IsNullOrEmpty(book.Isbn13))
            {
                existingByIsbn.Add((book.Isbn13, book.Format));
            }
            else
            {
                existingNoIsbnByTitleAuthor.Add(foldedKey);
            }
        }

        var seenByIsbn = new HashSet<(string Isbn13, BookFormat Format)>();
        var seenByTitleAuthor = new HashSet<(string Title, string Authors)>();
        var seenNoIsbnByTitleAuthor = new HashSet<(string Title, string Authors)>();

        var existingDuplicates = new HashSet<int>();
        var intraDuplicates = new HashSet<int>();

        foreach (var row in rows)
        {
            var effectiveFormat = row.Format ?? defaultFormat;
            var titleAuthorKey = (TextFolding.FoldWords(row.Title), TextFolding.FoldWords(row.Authors));

            var isExistingDuplicate = row.Isbn13 is not null
                ? existingByIsbn.Contains((row.Isbn13, effectiveFormat)) || existingNoIsbnByTitleAuthor.Contains(titleAuthorKey)
                : existingByTitleAuthor.Contains(titleAuthorKey);

            if (isExistingDuplicate)
            {
                existingDuplicates.Add(row.RowNumber);
                continue;
            }

            var isIntraDuplicate = row.Isbn13 is not null
                ? seenByIsbn.Contains((row.Isbn13, effectiveFormat)) || seenNoIsbnByTitleAuthor.Contains(titleAuthorKey)
                : seenByTitleAuthor.Contains(titleAuthorKey);

            if (isIntraDuplicate)
            {
                intraDuplicates.Add(row.RowNumber);
                continue;
            }

            seenByTitleAuthor.Add(titleAuthorKey);
            if (row.Isbn13 is not null)
            {
                seenByIsbn.Add((row.Isbn13, effectiveFormat));
            }
            else
            {
                seenNoIsbnByTitleAuthor.Add(titleAuthorKey);
            }
        }

        return (existingDuplicates, intraDuplicates);
    }

    /// <summary>Strips Goodreads Excel formula wrappers such as <c>="9780547928227"</c> or <c>=""</c>.</summary>
    internal static string? StripExcelWrapper(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return null;
        }

        var trimmed = raw.Trim();
        if (trimmed.StartsWith('='))
        {
            trimmed = trimmed[1..].Trim();
        }

        trimmed = trimmed.Trim('"').Trim();
        return trimmed.Length == 0 ? null : trimmed;
    }

    private static (string? Isbn13, string? Isbn10) ParseIsbnPair(string? primary, string? secondary, List<string> warnings)
    {
        Isbn? parsedPrimary = null;
        Isbn? parsedSecondary = null;
        var hadBadInput = false;

        if (!string.IsNullOrWhiteSpace(primary))
        {
            if (IsbnParser.TryParse(primary, out var isbn))
            {
                parsedPrimary = isbn;
            }
            else
            {
                hadBadInput = true;
            }
        }

        if (!string.IsNullOrWhiteSpace(secondary))
        {
            if (IsbnParser.TryParse(secondary, out var isbn))
            {
                parsedSecondary = isbn;
            }
            else
            {
                hadBadInput = true;
            }
        }

        var chosen = parsedPrimary ?? parsedSecondary;
        if (chosen is null)
        {
            if (hadBadInput)
            {
                warnings.Add("Invalid ISBN ignored.");
            }

            return (null, null);
        }

        return (chosen.Isbn13, chosen.Isbn10 ?? parsedSecondary?.Isbn10);
    }

    private static (string? Isbn13, string? Isbn10) ExtractCalibreIsbn(string? identifiers, string? isbnColumn, List<string> warnings)
    {
        string? fromIdentifiers = null;
        if (!string.IsNullOrWhiteSpace(identifiers))
        {
            foreach (var token in SplitTokens(identifiers, ','))
            {
                var colon = token.IndexOf(':', StringComparison.Ordinal);
                if (colon <= 0)
                {
                    continue;
                }

                var key = token[..colon].Trim();
                var value = token[(colon + 1)..].Trim();
                if (key.Equals("isbn", StringComparison.OrdinalIgnoreCase)
                    || key.Equals("isbn13", StringComparison.OrdinalIgnoreCase)
                    || key.Equals("isbn10", StringComparison.OrdinalIgnoreCase))
                {
                    if (IsbnParser.TryParse(value, out _))
                    {
                        fromIdentifiers = value;
                        break;
                    }

                    fromIdentifiers ??= value;
                }
            }
        }

        return ParseIsbnPair(fromIdentifiers, StripExcelWrapper(isbnColumn), warnings);
    }

    private static BookFormat? ParseCalibreFormat(string? formatsRaw)
    {
        if (string.IsNullOrWhiteSpace(formatsRaw))
        {
            return null;
        }

        foreach (var token in SplitTokens(formatsRaw, ',', ';'))
        {
            if (CalibreEbookExtensions.Contains(token))
            {
                return BookFormat.Ebook;
            }

            if (CalibreAudioExtensions.Contains(token))
            {
                return BookFormat.Audiobook;
            }

            if (FormatNormalizer.Normalize(token) is { } normalized)
            {
                return normalized;
            }
        }

        return null;
    }

    private static string? SanitizeTitle(string? raw, List<string> warnings)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return null;
        }

        var trimmed = raw.Trim();
        if (trimmed.Length <= BookDraftRules.MaxTitleLength)
        {
            return trimmed;
        }

        warnings.Add($"Title truncated to {BookDraftRules.MaxTitleLength} characters.");
        return trimmed[..BookDraftRules.MaxTitleLength].TrimEnd();
    }

    private static int? ParsePageCount(string? raw, List<string> warnings)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return null;
        }

        if (!int.TryParse(raw.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var pages))
        {
            warnings.Add("Unreadable page count ignored.");
            return null;
        }

        if (pages is < 1 or > BookDraftRules.MaxPageCount)
        {
            warnings.Add("Page count out of range and ignored.");
            return null;
        }

        return pages;
    }

    private static string? ParseLanguage(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return null;
        }

        foreach (var token in SplitTokens(raw, ',', ';'))
        {
            if (BookDraftRules.IsLanguageCode(token))
            {
                return TextFolding.Fold(token);
            }

            if (Iso6392To1.TryGetValue(token, out var iso1))
            {
                return iso1;
            }
        }

        return null;
    }

    private static bool IsTbrValue(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        var trimmed = value.Trim();
        return TbrValues.Contains(trimmed) || TbrValues.Contains(TextFolding.FoldWords(trimmed));
    }

    private static string? BuildGenreHint(IEnumerable<string> tokens)
    {
        var hints = tokens
            .Select(t => t.Trim())
            .Where(t => t.Length > 0 && !StatusShelfNames.Contains(t) && !StatusShelfNames.Contains(TextFolding.FoldWords(t)))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        return hints.Count > 0 ? string.Join(", ", hints) : null;
    }

    private static string NormalizeMultiAuthors(string? raw, params char[] separators)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return string.Empty;
        }

        var parts = raw.Split(separators, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return BookDraftRules.NormalizeAuthors(string.Join("; ", parts));
    }

    private static string[] SplitTokens(string? raw, params char[] separators)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return [];
        }

        return raw.Split(separators, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    }

    private static List<string> CollectDistinct(IEnumerable<string?> first, IEnumerable<string> second)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var list = new List<string>();
        foreach (var item in first.Concat(second))
        {
            if (string.IsNullOrWhiteSpace(item))
            {
                continue;
            }

            var trimmed = item.Trim();
            if (seen.Add(trimmed))
            {
                list.Add(trimmed);
            }
        }

        return list;
    }

    private static string? Field(CsvRecord record, Dictionary<string, int> columns, string header) =>
        columns.TryGetValue(header, out var idx) && idx < record.Fields.Count ? record.Fields[idx] : null;

    private static string? FirstField(CsvRecord record, Dictionary<string, int> columns, params string[] headers)
    {
        foreach (var header in headers)
        {
            if (Field(record, columns, header) is { Length: > 0 } value)
            {
                return value;
            }
        }

        return null;
    }

    private static void AddIfNotBlank(List<string> list, string? value)
    {
        if (!string.IsNullOrWhiteSpace(value))
        {
            list.Add(value.Trim());
        }
    }

    private static string? JoinWarnings(List<string> warnings) =>
        warnings.Count == 0 ? null : string.Join(" ", warnings);
}
