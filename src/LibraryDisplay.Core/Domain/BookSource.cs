namespace LibraryDisplay.Core.Domain;

/// <summary>Where a book's metadata came from (ADR-004).</summary>
public enum BookSource
{
    OpenLibrary,
    GoogleBooks,
    Manual,
}

public static class BookSources
{
    public static string ToDbValue(this BookSource source) => source switch
    {
        BookSource.OpenLibrary => "openlibrary",
        BookSource.GoogleBooks => "googlebooks",
        BookSource.Manual => "manual",
        _ => throw new ArgumentOutOfRangeException(nameof(source), source, null),
    };

    public static BookSource FromDbValue(string value) => value switch
    {
        "openlibrary" => BookSource.OpenLibrary,
        "googlebooks" => BookSource.GoogleBooks,
        "manual" => BookSource.Manual,
        _ => throw new ArgumentOutOfRangeException(nameof(value), value, "Unknown book source"),
    };
}
