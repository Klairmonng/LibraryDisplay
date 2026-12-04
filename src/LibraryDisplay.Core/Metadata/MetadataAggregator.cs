using LibraryDisplay.Core.Domain;
using LibraryDisplay.Core.Search;

namespace LibraryDisplay.Core.Metadata;

/// <summary>A source that failed while others answered (shown as a hint, not an error page).</summary>
public sealed record ProviderIssue(BookSource Source, LookupStatus Status, string Message);

/// <summary>What the Manager's search page shows.</summary>
public sealed record SearchOutcome(
    LookupStatus Status,
    IReadOnlyList<WorkSummary> Works,
    EditionInfo? ExactEdition,
    IReadOnlyList<ProviderIssue> Issues)
{
    public bool IsIsbnSearch => ExactEdition is not null;
}

/// <summary>
/// Queries Open Library (always) and Google Books (when keyed) in parallel and merges them (spec §4.2):
/// ISBN queries become exact edition lookups; works found by both sources are merged by shared ISBN-13 or by
/// folded title + first author. Cyrillic queries list Google first (its Bulgarian coverage is better).
/// </summary>
public sealed class MetadataAggregator
{
    private readonly IMetadataProvider _openLibrary;
    private readonly IMetadataProvider? _google;

    public MetadataAggregator(IMetadataProvider openLibrary, IMetadataProvider? google = null)
    {
        ArgumentNullException.ThrowIfNull(openLibrary);
        _openLibrary = openLibrary;
        _google = google;
    }

    public bool HasGoogle => _google is not null;

    public IMetadataProvider ProviderFor(BookSource source) => source switch
    {
        BookSource.OpenLibrary => _openLibrary,
        BookSource.GoogleBooks => _google ?? throw new InvalidOperationException("Google Books is not configured (no API key)."),
        _ => throw new ArgumentOutOfRangeException(nameof(source), source, "Manual books have no provider."),
    };

    public async Task<SearchOutcome> SearchAsync(string query, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(query);
        if (IsbnParser.TryParse(query, out var isbn))
        {
            return await LookupIsbnAsync(isbn.Isbn13, cancellationToken).ConfigureAwait(false);
        }

        var openLibraryTask = _openLibrary.SearchAsync(query, cancellationToken);
        var googleTask = _google?.SearchAsync(query, cancellationToken);
        var openLibrary = await openLibraryTask.ConfigureAwait(false);
        var google = googleTask is null ? null : await googleTask.ConfigureAwait(false);

        var issues = new List<ProviderIssue>();
        AddIssue(issues, BookSource.OpenLibrary, openLibrary);
        if (google is not null)
        {
            AddIssue(issues, BookSource.GoogleBooks, google);
        }

        if (!openLibrary.IsOk && google is not { IsOk: true })
        {
            return new SearchOutcome(openLibrary.Status, [], null, issues);
        }

        var googleFirst = Transliterator.ContainsCyrillic(query);
        var works = Merge(
            googleFirst ? google?.Value ?? [] : openLibrary.Value ?? [],
            googleFirst ? openLibrary.Value ?? [] : google?.Value ?? []);
        return new SearchOutcome(LookupStatus.Ok, works, null, issues);
    }

    public async Task<SearchOutcome> LookupIsbnAsync(string isbn13, CancellationToken cancellationToken = default)
    {
        var openLibraryTask = _openLibrary.LookupIsbnAsync(isbn13, cancellationToken);
        var googleTask = _google?.LookupIsbnAsync(isbn13, cancellationToken);
        var openLibrary = await openLibraryTask.ConfigureAwait(false);
        var google = googleTask is null ? null : await googleTask.ConfigureAwait(false);

        var issues = new List<ProviderIssue>();
        AddIssue(issues, BookSource.OpenLibrary, openLibrary);
        if (google is not null)
        {
            AddIssue(issues, BookSource.GoogleBooks, google);
        }

        var edition = (openLibrary.IsOk, google?.IsOk == true) switch
        {
            (true, true) => FillGaps(openLibrary.Value!, google!.Value!),
            (true, false) => openLibrary.Value,
            (false, true) => google!.Value,
            _ => null,
        };

        if (edition is null)
        {
            var status = openLibrary.Status == LookupStatus.NotFound && (google is null || google.Status == LookupStatus.NotFound)
                ? LookupStatus.NotFound
                : openLibrary.Status;
            return new SearchOutcome(status, [], null, issues);
        }

        return new SearchOutcome(LookupStatus.Ok, [], edition, issues);
    }

    /// <summary>Keeps <paramref name="first"/>'s order, folds matching works from <paramref name="second"/> into them.</summary>
    public static IReadOnlyList<WorkSummary> Merge(IReadOnlyList<WorkSummary> first, IReadOnlyList<WorkSummary> second)
    {
        ArgumentNullException.ThrowIfNull(first);
        ArgumentNullException.ThrowIfNull(second);
        var merged = first.ToList();
        foreach (var work in second)
        {
            var index = merged.FindIndex(existing => SameWork(existing, work));
            if (index < 0)
            {
                merged.Add(work);
                continue;
            }

            var existing = merged[index];
            merged[index] = existing with
            {
                Subtitle = existing.Subtitle ?? work.Subtitle,
                Authors = existing.Authors.Count > 0 ? existing.Authors : work.Authors,
                FirstPublishYear = MinYear(existing.FirstPublishYear, work.FirstPublishYear),
                Languages = existing.Languages.Union(work.Languages).ToList(),
                CoverUrl = existing.CoverUrl ?? work.CoverUrl,
                CoverThumbUrl = existing.CoverThumbUrl ?? work.CoverThumbUrl,
                Isbn13s = existing.Isbn13s.Union(work.Isbn13s).ToList(),
            };
        }

        return merged;
    }

    /// <summary>Same edition from two sources: keep the first, take missing fields from the second.</summary>
    public static EditionInfo FillGaps(EditionInfo primary, EditionInfo secondary)
    {
        ArgumentNullException.ThrowIfNull(primary);
        ArgumentNullException.ThrowIfNull(secondary);
        return primary with
        {
            Subtitle = primary.Subtitle ?? secondary.Subtitle,
            Authors = primary.Authors.Count > 0 ? primary.Authors : secondary.Authors,
            Language = primary.Language ?? secondary.Language,
            Isbn10 = primary.Isbn10 ?? secondary.Isbn10,
            PageCount = primary.PageCount ?? secondary.PageCount,
            Dimensions = primary.Dimensions.IsEmpty ? secondary.Dimensions : primary.Dimensions,
            CoverUrl = primary.CoverUrl ?? secondary.CoverUrl,
            CoverThumbUrl = primary.CoverThumbUrl ?? secondary.CoverThumbUrl,
            Publisher = primary.Publisher ?? secondary.Publisher,
            PublishDate = primary.PublishDate ?? secondary.PublishDate,
            Description = primary.Description ?? secondary.Description,
            Subjects = primary.Subjects.Union(secondary.Subjects, StringComparer.OrdinalIgnoreCase).ToList(),
        };
    }

    /// <summary>The message the Manager shows for a failed source (spec §7).</summary>
    public static string MessageFor(BookSource source, LookupStatus status) => (source, status) switch
    {
        (BookSource.GoogleBooks, LookupStatus.QuotaExceeded) => "Google Books quota reached — try later or add manually.",
        (BookSource.GoogleBooks, LookupStatus.Unauthorized) => "Google Books rejected the API key — check it in Settings.",
        (_, LookupStatus.Offline) => "Could not reach the catalogue. Are you online? You can still add the book manually.",
        (_, LookupStatus.Timeout) => "The catalogue did not answer in time. Try again or add the book manually.",
        (_, LookupStatus.QuotaExceeded) => "The catalogue is busy — try again in a minute or add the book manually.",
        _ => "The catalogue had a problem. Try again or add the book manually.",
    };

    private static void AddIssue<T>(List<ProviderIssue> issues, BookSource source, LookupResult<T> result)
    {
        if (!result.IsOk && result.Status != LookupStatus.NotFound)
        {
            issues.Add(new ProviderIssue(source, result.Status, MessageFor(source, result.Status)));
        }
    }

    private static bool SameWork(WorkSummary a, WorkSummary b)
    {
        if (a.Isbn13s.Intersect(b.Isbn13s).Any())
        {
            return true;
        }

        return a.Authors.Count > 0 && b.Authors.Count > 0
            && TextFolding.FoldWords(a.Title) == TextFolding.FoldWords(b.Title)
            && LastName(a.Authors[0]) == LastName(b.Authors[0]);

        static string LastName(string author) => TextFolding.FoldWords(author).Split(' ')[^1];
    }

    private static int? MinYear(int? a, int? b) => (a, b) switch
    {
        (null, _) => b,
        (_, null) => a,
        _ => Math.Min(a.Value, b.Value),
    };
}
