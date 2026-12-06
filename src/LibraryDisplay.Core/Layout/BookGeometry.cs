using LibraryDisplay.Core.Domain;

namespace LibraryDisplay.Core.Layout;

/// <summary>A book's size in millimetres: height (standing), width (front cover, = shelf depth used), thickness (spine).</summary>
public readonly record struct BookSize(double HeightMm, double WidthMm, double ThicknessMm);

/// <summary>Book proportions by format (spec §3.4).</summary>
public static class BookGeometry
{
    public const int DefaultPageCount = 320;
    public const double MinThicknessMm = 6;
    public const double MaxThicknessMm = 80;

    private sealed record FormatRule(double HeightMm, double WidthMm, double MmPerPage, double CoversMm, double? FixedThicknessMm);

    private static FormatRule RuleFor(BookFormat format) => format switch
    {
        BookFormat.Hardcover => new(235, 155, 0.05, 6, null),
        BookFormat.Paperback => new(215, 135, 0.055, 1, null),
        BookFormat.MassMarket => new(175, 108, 0.06, 0.6, null),
        BookFormat.Ebook => new(175, 115, 0, 0, 8),
        BookFormat.Audiobook => new(125, 142, 0, 0, 10),
        _ => throw new ArgumentOutOfRangeException(nameof(format), format, null),
    };

    public static BookSize DefaultSize(BookFormat format)
    {
        var rule = RuleFor(format);
        return new BookSize(rule.HeightMm, rule.WidthMm, ThicknessFor(format, null));
    }

    /// <summary>Thickness from the page count (unknown → 320), clamped to 6–80 mm; fixed for Kindle/audiobook.</summary>
    public static double ThicknessFor(BookFormat format, int? pageCount)
    {
        var rule = RuleFor(format);
        if (rule.FixedThicknessMm is { } fixedMm)
        {
            return fixedMm;
        }

        var pages = pageCount is > 0 ? pageCount.Value : DefaultPageCount;
        return Math.Clamp((pages * rule.MmPerPage) + rule.CoversMm, MinThicknessMm, MaxThicknessMm);
    }

    /// <summary>
    /// The book's size: API dimensions override the defaults for paper formats (thickness still clamped);
    /// Kindle and audiobook models always use their fixed device/case size.
    /// </summary>
    public static BookSize SizeOf(BookFormat format, int? pageCount, Dimensions dimensions)
    {
        var rule = RuleFor(format);
        if (rule.FixedThicknessMm is not null)
        {
            return DefaultSize(format);
        }

        var height = dimensions.HeightMm is > 0 ? dimensions.HeightMm.Value : rule.HeightMm;
        var width = dimensions.WidthMm is > 0 ? dimensions.WidthMm.Value : rule.WidthMm;
        var thickness = dimensions.ThicknessMm is > 0
            ? Math.Clamp(dimensions.ThicknessMm.Value, MinThicknessMm, MaxThicknessMm)
            : ThicknessFor(format, pageCount);
        return new BookSize(height, width, thickness);
    }

    public static BookSize SizeOf(Book book)
    {
        ArgumentNullException.ThrowIfNull(book);
        return SizeOf(book.Format, book.PageCount, book.Dimensions);
    }

    /// <summary>Estimated physical dimensions from format and page count (for books without measured dimensions).</summary>
    public static Dimensions Estimate(BookFormat format, int? pageCount)
    {
        var size = SizeOf(format, pageCount, default);
        return new Dimensions(size.HeightMm, size.WidthMm, size.ThicknessMm);
    }
}
