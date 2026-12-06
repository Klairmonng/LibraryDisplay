namespace LibraryDisplay.Core.Domain;

/// <summary>Whether the owner has the book or plans to read/buy it (virtual "To Be Read" bookcase).</summary>
public enum ReadingStatus
{
    Owned,
    ToBeRead,
}

public static class ReadingStatuses
{
    public static IReadOnlyList<ReadingStatus> All { get; } = [ReadingStatus.Owned, ReadingStatus.ToBeRead];

    /// <summary>Value stored in the database <c>books.reading_status</c> column.</summary>
    public static string ToDbValue(this ReadingStatus status) => status switch
    {
        ReadingStatus.Owned => "owned",
        ReadingStatus.ToBeRead => "tbr",
        _ => throw new ArgumentOutOfRangeException(nameof(status), status, null),
    };

    public static ReadingStatus FromDbValue(string value) => value switch
    {
        "owned" => ReadingStatus.Owned,
        "tbr" => ReadingStatus.ToBeRead,
        _ => throw new ArgumentOutOfRangeException(nameof(value), value, "Unknown reading status"),
    };

    /// <summary>English label for the interface.</summary>
    public static string DisplayName(this ReadingStatus status) => status switch
    {
        ReadingStatus.Owned => "Owned",
        ReadingStatus.ToBeRead => "To Be Read",
        _ => throw new ArgumentOutOfRangeException(nameof(status), status, null),
    };
}
