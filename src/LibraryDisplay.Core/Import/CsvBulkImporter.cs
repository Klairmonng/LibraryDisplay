using LibraryDisplay.Core.Domain;
using LibraryDisplay.Core.Editing;
using LibraryDisplay.Core.Layout;
using LibraryDisplay.Core.Metadata;
using LibraryDisplay.Core.Search;
using LibraryDisplay.Core.Storage;

namespace LibraryDisplay.Core.Import;

/// <summary>
/// Commits a <see cref="CsvImportPreview"/> into the SQLite database in a single transaction, mapping genres via
/// <see cref="GenreSuggester"/>, estimating book geometry, and applying shelf/duplicate/TBR options.
/// </summary>
public static class CsvBulkImporter
{
    public static CsvImportResult Import(
        CsvImportPreview preview,
        CsvImportOptions options,
        IReadOnlyList<Genre> genres,
        BookRepository books,
        TimeProvider? time = null)
    {
        ArgumentNullException.ThrowIfNull(preview);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(genres);
        ArgumentNullException.ThrowIfNull(books);

        var other = genres.FirstOrDefault(g => g.IsOther)
            ?? throw new ArgumentException("The genre list has no Other genre.", nameof(genres));
        var fallbackGenreId = options.DefaultGenreId is { } chosen && genres.Any(g => g.Id == chosen)
            ? chosen
            : other.Id;

        HashSet<string>? selectedShelves = options.SelectedShelves is not null
            ? new HashSet<string>(
                options.SelectedShelves.Select(TextFolding.Fold).Where(s => s.Length > 0),
                StringComparer.Ordinal)
            : null;

        var now = (time ?? TimeProvider.System).GetUtcNow();
        var sourceRef = $"csv:{preview.Format.WireName()}";
        var toInsert = new List<Book>(preview.Rows.Count);
        var skippedDuplicates = 0;
        var skippedFiltered = 0;
        var skippedInvalid = preview.InvalidRowCount;

        foreach (var row in preview.Rows)
        {
            if (string.IsNullOrWhiteSpace(row.Title))
            {
                skippedInvalid++;
                continue;
            }

            if (selectedShelves is not null && !row.Shelves.Any(s => selectedShelves.Contains(TextFolding.Fold(s))))
            {
                skippedFiltered++;
                continue;
            }

            if (options.SkipDuplicates && (preview.DuplicateRowNumbers.Contains(row.RowNumber) || preview.IntraCsvDuplicateRowNumbers.Contains(row.RowNumber)))
            {
                skippedDuplicates++;
                continue;
            }

            var format = row.Format ?? options.DefaultFormat;
            var genreId = ResolveGenreId(row, genres, other.Id, fallbackGenreId);
            var status = options.ImportTbrAsToBeRead ? row.ReadingStatus : ReadingStatus.Owned;

            toInsert.Add(new Book
            {
                Title = row.Title.Trim(),
                Authors = row.Authors,
                Language = row.Language,
                Format = format,
                Isbn13 = row.Isbn13,
                Isbn10 = row.Isbn10,
                Source = BookSource.Manual,
                SourceRef = sourceRef,
                PageCount = row.PageCount,
                Dimensions = BookGeometry.Estimate(format, row.PageCount),
                SpineColor = BookDraftRules.FallbackSpineColor(row.Title),
                GenreId = genreId,
                Summary = row.Summary,
                ReadingStatus = status,
                AddedAt = now,
            });
        }

        var ids = books.InsertMany(toInsert);
        return new CsvImportResult(ids.Count, skippedDuplicates, skippedFiltered, skippedInvalid, ids);
    }

    private static long ResolveGenreId(CsvParsedRow row, IReadOnlyList<Genre> genres, long otherId, long fallbackGenreId)
    {
        var subjects = new List<string>();
        if (!string.IsNullOrWhiteSpace(row.GenreHint))
        {
            subjects.AddRange(row.GenreHint.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
        }

        subjects.AddRange(row.Shelves);
        subjects.Add(row.Title);

        var suggested = GenreSuggester.Suggest(subjects, genres);
        return suggested.Id == otherId ? fallbackGenreId : suggested.Id;
    }
}
