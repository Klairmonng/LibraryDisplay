namespace LibraryDisplay.Core.Domain;

/// <summary>How a genre's books are ordered on its shelves.</summary>
public enum GenreOrder
{
    /// <summary>By spine colour (spec §3.3), spread over the shelves.</summary>
    Rainbow,

    /// <summary>The owner's own arrangement, made by dragging books (spec §12).</summary>
    Manual,
}

public static class GenreOrders
{
    public static string ToDbValue(this GenreOrder order) => order switch
    {
        GenreOrder.Rainbow => "rainbow",
        GenreOrder.Manual => "manual",
        _ => throw new ArgumentOutOfRangeException(nameof(order), order, null),
    };

    public static GenreOrder FromDbValue(string? value) => value == "manual" ? GenreOrder.Manual : GenreOrder.Rainbow;
}

/// <summary>A genre = one bookcase group. Exactly one genre is "Other" and cannot be deleted.</summary>
public sealed record Genre(long Id, string Name, int SortOrder, IReadOnlyList<string> Keywords, bool IsOther)
{
    public GenreOrder Order { get; init; } = GenreOrder.Rainbow;
    public BookcaseStyle Style { get; init; } = BookcaseStyle.Auto;
}
