using System.Diagnostics.CodeAnalysis;
using LibraryDisplay.Core.Domain;

namespace LibraryDisplay.Core.Metadata;

/// <summary>Outcome of a provider call. Expected failures are statuses, not exceptions (staff-engineer standards).</summary>
public enum LookupStatus
{
    Ok,
    NotFound,
    Offline,
    Timeout,

    /// <summary>HTTP 429 / quota exhausted (Google Books: 403 with a quota reason too).</summary>
    QuotaExceeded,

    /// <summary>Bad or missing API key.</summary>
    Unauthorized,
    Error,
}

[SuppressMessage("Design", "CA1000:Do not declare static members on generic types", Justification = "Ok/Fail factories read best at call sites.")]
public sealed record LookupResult<T>(LookupStatus Status, T? Value, string? Message = null)
{
    public bool IsOk => Status == LookupStatus.Ok;

    public static LookupResult<T> Ok(T value) => new(LookupStatus.Ok, value);

    public static LookupResult<T> Fail(LookupStatus status, string? message = null) => new(status, default, message);

    public LookupResult<TOther> As<TOther>(Func<T, TOther> map)
    {
        ArgumentNullException.ThrowIfNull(map);
        return IsOk && Value is not null ? LookupResult<TOther>.Ok(map(Value)) : LookupResult<TOther>.Fail(Status, Message);
    }
}

/// <summary>A work (all editions of one book) in search results.</summary>
public sealed record WorkSummary
{
    public required BookSource Source { get; init; }

    /// <summary>Open Library work key ("OL27482W") or Google volume id.</summary>
    public required string WorkRef { get; init; }

    public required string Title { get; init; }
    public string? Subtitle { get; init; }
    public IReadOnlyList<string> Authors { get; init; } = [];
    public int? FirstPublishYear { get; init; }

    /// <summary>ISO 639-1 codes where known ("bg", "en").</summary>
    public IReadOnlyList<string> Languages { get; init; } = [];

    public string? CoverUrl { get; init; }
    public string? CoverThumbUrl { get; init; }
    public int EditionCount { get; init; }

    /// <summary>ISBN-13s known for the work (used to merge sources).</summary>
    public IReadOnlyList<string> Isbn13s { get; init; } = [];
}

/// <summary>One edition (a specific printing / format).</summary>
public sealed record EditionInfo
{
    public required BookSource Source { get; init; }

    /// <summary>Open Library edition key ("OL33891995M") or Google volume id.</summary>
    public required string EditionRef { get; init; }

    public string? WorkRef { get; init; }
    public required string Title { get; init; }
    public string? Subtitle { get; init; }
    public IReadOnlyList<string> Authors { get; init; } = [];
    public string? Language { get; init; }

    /// <summary>The provider's raw format text.</summary>
    public string? PhysicalFormat { get; init; }

    /// <summary><see cref="FormatNormalizer"/> applied to <see cref="PhysicalFormat"/>; null = unknown.</summary>
    public BookFormat? Format { get; init; }

    public string? Isbn13 { get; init; }
    public string? Isbn10 { get; init; }
    public int? PageCount { get; init; }
    public Dimensions Dimensions { get; init; }
    public string? CoverUrl { get; init; }
    public string? CoverThumbUrl { get; init; }
    public string? Publisher { get; init; }
    public string? PublishDate { get; init; }

    /// <summary>Raw description (may contain HTML) when the edition has its own.</summary>
    public string? Description { get; init; }

    public IReadOnlyList<string> Subjects { get; init; } = [];
}

/// <summary>Work-level text used for summary and genre suggestion.</summary>
public sealed record WorkDetails(string? Description, IReadOnlyList<string> Subjects);

/// <summary>A metadata source (ADR-004). Implementations never throw for network/HTTP failures.</summary>
public interface IMetadataProvider
{
    BookSource Source { get; }

    Task<LookupResult<IReadOnlyList<WorkSummary>>> SearchAsync(string query, CancellationToken cancellationToken = default);

    Task<LookupResult<IReadOnlyList<EditionInfo>>> GetEditionsAsync(string workRef, CancellationToken cancellationToken = default);

    Task<LookupResult<WorkDetails>> GetWorkDetailsAsync(string workRef, CancellationToken cancellationToken = default);

    /// <summary>Exact edition by ISBN-13.</summary>
    Task<LookupResult<EditionInfo>> LookupIsbnAsync(string isbn13, CancellationToken cancellationToken = default);
}
