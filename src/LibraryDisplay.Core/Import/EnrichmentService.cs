using LibraryDisplay.Core.Domain;
using LibraryDisplay.Core.Editing;
using LibraryDisplay.Core.Layout;
using LibraryDisplay.Core.Metadata;
using LibraryDisplay.Core.Search;
using LibraryDisplay.Core.Storage;
using Microsoft.Extensions.Logging;

namespace LibraryDisplay.Core.Import;

/// <summary>Snapshot reported during background enrichment of imported books.</summary>
public sealed record EnrichmentProgress(int Completed, int Total, int Enriched, int Failed, string CurrentTitle);

/// <summary>Converts raw downloaded image bytes into a stored JPEG and extracted spine colour (Godot image layer).</summary>
public delegate Task<EnrichedCover?> CoverImportHandler(byte[] rawBytes, CancellationToken ct);

/// <summary>Re-encoded cover JPEG and its dominant spine colour.</summary>
public sealed record EnrichedCover(byte[] Jpeg, Rgb SpineColor);

/// <summary>
/// Resumable background enrichment for books missing a cover image or summary: queries ISBN (falling back to
/// title + first author search), fetches work details when summary is missing, downloads and imports the cover,
/// and notifies the caller in batches.
/// </summary>
public sealed class EnrichmentService
{
    private static readonly Action<ILogger, long, string, Exception?> LogBookFailed =
        LoggerMessage.Define<long, string>(LogLevel.Warning, new EventId(1, nameof(EnrichPendingAsync)), "Enrichment failed for book {BookId} '{Title}'");

    private readonly BookRepository _books;
    private readonly LibraryEditor _editor;
    private readonly MetadataAggregator _catalogue;
    private readonly CoverDownloader _covers;
    private readonly ILogger? _log;

    public EnrichmentService(
        BookRepository books,
        LibraryEditor editor,
        MetadataAggregator catalogue,
        CoverDownloader covers,
        ILogger? log = null)
    {
        ArgumentNullException.ThrowIfNull(books);
        ArgumentNullException.ThrowIfNull(editor);
        ArgumentNullException.ThrowIfNull(catalogue);
        ArgumentNullException.ThrowIfNull(covers);
        _books = books;
        _editor = editor;
        _catalogue = catalogue;
        _covers = covers;
        _log = log;
    }

    public int CountPending() => _books.GetNeedingEnrichment().Count;

    public async Task<EnrichmentProgress> EnrichPendingAsync(
        CoverImportHandler importCover,
        IProgress<EnrichmentProgress>? progress = null,
        Func<Task>? onBatchChanged = null,
        int batchNotifySize = 10,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(importCover);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(batchNotifySize);

        var pending = _books.GetNeedingEnrichment();
        var total = pending.Count;
        if (total == 0)
        {
            var empty = new EnrichmentProgress(0, 0, 0, 0, string.Empty);
            progress?.Report(empty);
            return empty;
        }

        var completed = 0;
        var enriched = 0;
        var failed = 0;
        var sinceLastNotify = 0;

        try
        {
            foreach (var book in pending)
            {
                ct.ThrowIfCancellationRequested();

                var needsCover = string.IsNullOrEmpty(book.CoverFile);
                var needsSummary = !book.SummaryManual && string.IsNullOrEmpty(book.Summary);
                if (!needsCover && !needsSummary)
                {
                    completed++;
                    progress?.Report(new EnrichmentProgress(completed, total, enriched, failed, book.Title));
                    continue;
                }

                var didEnrich = false;
                try
                {
                    didEnrich = await EnrichOneAsync(book, needsCover, needsSummary, importCover, ct).ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested)
                {
                    throw;
                }
#pragma warning disable CA1031 // One failing book must never abort a bulk background enrichment run.
                catch (Exception ex)
#pragma warning restore CA1031
                {
                    if (_log is not null)
                    {
                        LogBookFailed(_log, book.Id, book.Title, ex);
                    }

                    didEnrich = false;
                }

                if (didEnrich)
                {
                    enriched++;
                    sinceLastNotify++;
                    if (sinceLastNotify >= batchNotifySize && onBatchChanged is not null)
                    {
                        await onBatchChanged().ConfigureAwait(false);
                        sinceLastNotify = 0;
                    }
                }
                else
                {
                    failed++;
                }

                completed++;
                progress?.Report(new EnrichmentProgress(completed, total, enriched, failed, book.Title));
            }
        }
        finally
        {
            if (sinceLastNotify > 0 && onBatchChanged is not null)
            {
                await onBatchChanged().ConfigureAwait(false);
            }
        }

        return new EnrichmentProgress(completed, total, enriched, failed, string.Empty);
    }

    private async Task<bool> EnrichOneAsync(
        Book book,
        bool needsCover,
        bool needsSummary,
        CoverImportHandler importCover,
        CancellationToken ct)
    {
        var (edition, work) = await LookupAsync(book, ct).ConfigureAwait(false);
        if (edition is null && work is null)
        {
            return false;
        }

        var rawDescription = edition?.Description;
        var workRef = edition?.WorkRef ?? work?.WorkRef;
        var workSource = edition?.Source ?? work?.Source;
        if (needsSummary && string.IsNullOrWhiteSpace(rawDescription) && workRef is not null && workSource is { } source)
        {
            var details = await _catalogue.ProviderFor(source).GetWorkDetailsAsync(workRef, ct).ConfigureAwait(false);
            if (details.IsOk)
            {
                rawDescription = details.Value?.Description;
            }
        }

        var newSummary = needsSummary ? SummaryShortener.Shorten(rawDescription) : string.Empty;
        var hasNewSummary = needsSummary && newSummary.Length > 0;

        EnrichedCover? importedCover = null;
        var coverUrl = edition?.CoverUrl ?? work?.CoverUrl ?? edition?.CoverThumbUrl ?? work?.CoverThumbUrl;
        if (needsCover && !string.IsNullOrWhiteSpace(coverUrl))
        {
            var downloaded = await _covers.DownloadAsync(coverUrl, ct).ConfigureAwait(false);
            if (downloaded.IsOk && downloaded.Value is { Length: > 0 } rawBytes)
            {
                importedCover = await importCover(rawBytes, ct).ConfigureAwait(false);
            }
        }

        var hasNewCover = importedCover is not null;
        var newLanguage = ResolveLanguage(book, edition, work);
        var newPageCount = book.PageCount is null && edition?.PageCount is > 0 and <= BookDraftRules.MaxPageCount
            ? edition.PageCount
            : null;
        var newDimensions = ResolveDimensions(book, edition, newPageCount);

        if (!hasNewCover && !hasNewSummary && newLanguage is null && newPageCount is null && newDimensions is null)
        {
            return false;
        }

        ct.ThrowIfCancellationRequested();
        var current = _books.Get(book.Id);
        if (current is null)
        {
            return false;
        }

        var applyCover = hasNewCover && string.IsNullOrEmpty(current.CoverFile);
        var applySummary = hasNewSummary && !current.SummaryManual && string.IsNullOrEmpty(current.Summary);
        var applyLanguage = newLanguage is not null && string.IsNullOrWhiteSpace(current.Language) ? newLanguage : null;
        var applyPageCount = newPageCount is not null && current.PageCount is null ? newPageCount : null;
        var applyDimensions = newDimensions is not null && (current.Dimensions.IsEmpty || applyPageCount is not null) ? newDimensions : null;
        if (!applyCover && !applySummary && applyLanguage is null && applyPageCount is null && applyDimensions is null)
        {
            return false;
        }

        var draft = BookDraftFactory.FromBook(current) with
        {
            Summary = applySummary ? newSummary : current.Summary,
            DescriptionRaw = applySummary ? rawDescription : current.DescriptionRaw,
            Language = applyLanguage ?? current.Language,
            PageCount = applyPageCount ?? current.PageCount,
            Dimensions = applyDimensions ?? current.Dimensions,
            SpineColor = applyCover && !current.SpineColorManual ? importedCover!.SpineColor : current.SpineColor,
        };

        _editor.Update(current.Id, draft, applyCover ? new CoverUpdate(importedCover!.Jpeg) : null);
        return true;
    }

    private async Task<(EditionInfo? Edition, WorkSummary? Work)> LookupAsync(Book book, CancellationToken ct)
    {
        var isbn13 = ResolveIsbn13(book);
        if (isbn13 is not null)
        {
            var isbnOutcome = await _catalogue.LookupIsbnAsync(isbn13, ct).ConfigureAwait(false);
            if (isbnOutcome.ExactEdition is { } exact)
            {
                return (exact, null);
            }
        }

        var query = BuildSearchQuery(book);
        if (string.IsNullOrWhiteSpace(query))
        {
            return (null, null);
        }

        var searchOutcome = await _catalogue.SearchAsync(query, ct).ConfigureAwait(false);
        if (searchOutcome.ExactEdition is { } foundEdition)
        {
            return (foundEdition, null);
        }

        return (null, MatchWork(book, searchOutcome.Works));
    }

    private static string? ResolveIsbn13(Book book)
    {
        if (!string.IsNullOrWhiteSpace(book.Isbn13))
        {
            return book.Isbn13;
        }

        return IsbnParser.TryParse(book.Isbn10, out var parsed) ? parsed.Isbn13 : null;
    }

    private static string BuildSearchQuery(Book book)
    {
        var firstAuthor = FirstAuthor(book.Authors);
        return string.IsNullOrEmpty(firstAuthor) ? book.Title.Trim() : $"{book.Title.Trim()} {firstAuthor}";
    }

    private static string FirstAuthor(string authors)
    {
        if (string.IsNullOrWhiteSpace(authors))
        {
            return string.Empty;
        }

        var semi = authors.IndexOf(';', StringComparison.Ordinal);
        return (semi >= 0 ? authors[..semi] : authors).Trim();
    }

    private static WorkSummary? MatchWork(Book book, IReadOnlyList<WorkSummary> works)
    {
        if (works.Count == 0)
        {
            return null;
        }

        var targetTitle = TextFolding.FoldWords(book.Title);
        if (targetTitle.Length == 0)
        {
            return null;
        }

        var targetAuthorLast = LastWord(FirstAuthor(book.Authors));
        WorkSummary? exactTitleFallback = null;
        WorkSummary? partialMatch = null;

        foreach (var work in works)
        {
            var candidateTitle = TextFolding.FoldWords(work.Title);
            if (candidateTitle.Length == 0)
            {
                continue;
            }

            var authorMatches = targetAuthorLast.Length == 0
                || work.Authors.Any(a => LastWord(a) == targetAuthorLast);

            if (candidateTitle == targetTitle)
            {
                if (authorMatches)
                {
                    return work;
                }

                exactTitleFallback ??= work;
                continue;
            }

            if (partialMatch is null
                && authorMatches
                && (candidateTitle.StartsWith(targetTitle, StringComparison.Ordinal) || targetTitle.StartsWith(candidateTitle, StringComparison.Ordinal)))
            {
                partialMatch = work;
            }
        }

        return exactTitleFallback ?? partialMatch;
    }

    private static string LastWord(string text)
    {
        var folded = TextFolding.FoldWords(text);
        if (folded.Length == 0)
        {
            return string.Empty;
        }

        var space = folded.LastIndexOf(' ');
        return space >= 0 ? folded[(space + 1)..] : folded;
    }

    private static string? ResolveLanguage(Book book, EditionInfo? edition, WorkSummary? work)
    {
        if (!string.IsNullOrWhiteSpace(book.Language))
        {
            return null;
        }

        var candidate = edition?.Language ?? (work?.Languages.Count == 1 ? work.Languages[0] : null);
        return !string.IsNullOrWhiteSpace(candidate) && BookDraftRules.IsLanguageCode(candidate)
            ? TextFolding.Fold(candidate)
            : null;
    }

    private static Dimensions? ResolveDimensions(Book book, EditionInfo? edition, int? newPageCount)
    {
        if (edition is not null && !edition.Dimensions.IsEmpty && IsValidDimensions(edition.Dimensions))
        {
            if (book.Dimensions.IsEmpty || newPageCount is not null)
            {
                return edition.Dimensions;
            }
        }

        return newPageCount is not null ? BookGeometry.Estimate(book.Format, newPageCount) : null;
    }

    private static bool IsValidDimensions(Dimensions dimensions) =>
        dimensions.HeightMm is null or (>= DimensionParser.MinHeightMm and <= DimensionParser.MaxHeightMm)
        && dimensions.WidthMm is null or (> 0 and <= DimensionParser.MaxHeightMm)
        && dimensions.ThicknessMm is null or (> 0 and <= DimensionParser.MaxHeightMm);
}
