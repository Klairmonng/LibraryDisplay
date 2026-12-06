using LibraryDisplay.Core.Domain;

namespace LibraryDisplay.Core.Import;

/// <summary>Detected CSV export schema.</summary>
public enum CsvSourceFormat
{
    Goodreads,
    StoryGraph,
    Calibre,
    Generic,
}

public static class CsvSourceFormats
{
    public static string WireName(this CsvSourceFormat format) => format switch
    {
        CsvSourceFormat.Goodreads => "goodreads",
        CsvSourceFormat.StoryGraph => "storygraph",
        CsvSourceFormat.Calibre => "calibre",
        CsvSourceFormat.Generic => "generic",
        _ => throw new ArgumentOutOfRangeException(nameof(format), format, null),
    };

    public static string DisplayName(this CsvSourceFormat format) => format switch
    {
        CsvSourceFormat.Goodreads => "Goodreads",
        CsvSourceFormat.StoryGraph => "StoryGraph",
        CsvSourceFormat.Calibre => "Calibre",
        CsvSourceFormat.Generic => "Generic CSV",
        _ => throw new ArgumentOutOfRangeException(nameof(format), format, null),
    };
}

/// <summary>One parsed CSV data row, ready for preview and bulk import.</summary>
public sealed record CsvParsedRow(
    int RowNumber,
    string Title,
    string Authors,
    string? Isbn13,
    string? Isbn10,
    BookFormat? Format,
    int? PageCount,
    ReadingStatus ReadingStatus,
    IReadOnlyList<string> Shelves,
    string? GenreHint,
    string Summary,
    string? Language,
    string? Warning = null);

/// <summary>Instant preview computed before importing: format, rows, shelves, duplicates and invalid count.</summary>
public sealed record CsvImportPreview(
    CsvSourceFormat Format,
    IReadOnlyList<CsvParsedRow> Rows,
    IReadOnlyList<string> AvailableShelves,
    IReadOnlySet<int> DuplicateRowNumbers,
    IReadOnlySet<int> IntraCsvDuplicateRowNumbers,
    int InvalidRowCount);

/// <summary>User-chosen options for a bulk CSV import.</summary>
public sealed record CsvImportOptions
{
    /// <summary>Shelves/tags to include (null or empty = import all rows).</summary>
    public IReadOnlyCollection<string>? SelectedShelves { get; init; }

    public bool SkipDuplicates { get; init; } = true;
    public bool ImportTbrAsToBeRead { get; init; } = true;

    /// <summary>Fallback genre when no shelf/tag matches (null = "Other").</summary>
    public long? DefaultGenreId { get; init; }

    public BookFormat DefaultFormat { get; init; } = BookFormat.Paperback;
}

/// <summary>Summary of a completed bulk CSV import.</summary>
public sealed record CsvImportResult(
    int ImportedCount,
    int SkippedDuplicates,
    int SkippedFiltered,
    int SkippedInvalid,
    IReadOnlyList<long> ImportedBookIds);
