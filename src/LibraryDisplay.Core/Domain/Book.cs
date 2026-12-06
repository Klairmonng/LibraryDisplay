namespace LibraryDisplay.Core.Domain;

/// <summary>A book the owner has, as stored in <c>books</c> (spec §5). Sizes are millimetres.</summary>
public sealed record Book
{
    public long Id { get; init; }
    public required string Title { get; init; }
    public string? Subtitle { get; init; }

    /// <summary>Display string, authors separated by "; ".</summary>
    public string Authors { get; init; } = string.Empty;

    /// <summary>ISO 639-1 code such as "bg" or "en", or null when unknown.</summary>
    public string? Language { get; init; }

    public required BookFormat Format { get; init; }
    public string? Isbn13 { get; init; }
    public string? Isbn10 { get; init; }
    public required BookSource Source { get; init; }
    public string? SourceRef { get; init; }
    public int? PageCount { get; init; }
    public Dimensions Dimensions { get; init; }

    /// <summary>File name relative to the covers folder, or null for a generated cover.</summary>
    public string? CoverFile { get; init; }

    public required Rgb SpineColor { get; init; }
    public bool SpineColorManual { get; init; }
    public required long GenreId { get; init; }
    public string Summary { get; init; } = string.Empty;
    public bool SummaryManual { get; init; }
    public string? DescriptionRaw { get; init; }
    public ReadingStatus ReadingStatus { get; init; } = ReadingStatus.Owned;
    public required DateTimeOffset AddedAt { get; init; }
}
