namespace LibraryDisplay.Core.Domain;

/// <summary>The physical (or digital) format the owner has; decides the 3D model (spec §3.4).</summary>
public enum BookFormat
{
    Hardcover,
    Paperback,
    MassMarket,
    Ebook,
    Audiobook,
}

public static class BookFormats
{
    public static IReadOnlyList<BookFormat> All { get; } =
        [BookFormat.Hardcover, BookFormat.Paperback, BookFormat.MassMarket, BookFormat.Ebook, BookFormat.Audiobook];

    /// <summary>Value stored in the database <c>books.format</c> column.</summary>
    public static string ToDbValue(this BookFormat format) => format switch
    {
        BookFormat.Hardcover => "hardcover",
        BookFormat.Paperback => "paperback",
        BookFormat.MassMarket => "mass_market",
        BookFormat.Ebook => "ebook",
        BookFormat.Audiobook => "audiobook",
        _ => throw new ArgumentOutOfRangeException(nameof(format), format, null),
    };

    public static BookFormat FromDbValue(string value) => value switch
    {
        "hardcover" => BookFormat.Hardcover,
        "paperback" => BookFormat.Paperback,
        "mass_market" => BookFormat.MassMarket,
        "ebook" => BookFormat.Ebook,
        "audiobook" => BookFormat.Audiobook,
        _ => throw new ArgumentOutOfRangeException(nameof(value), value, "Unknown book format"),
    };

    /// <summary>English label for the interface.</summary>
    public static string DisplayName(this BookFormat format) => format switch
    {
        BookFormat.Hardcover => "Hardcover",
        BookFormat.Paperback => "Paperback",
        BookFormat.MassMarket => "Mass market",
        BookFormat.Ebook => "Kindle / eBook",
        BookFormat.Audiobook => "Audiobook",
        _ => throw new ArgumentOutOfRangeException(nameof(format), format, null),
    };
}
