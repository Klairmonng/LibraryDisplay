using LibraryDisplay.Core.Domain;

namespace LibraryDisplay.Core.Layout;

/// <summary>Virtual bookcases that are not stored in the <c>genres</c> table.</summary>
public static class VirtualGenres
{
    public const long ToBeReadGenreId = -1L;

    public static Genre ToBeRead { get; } = new(
        ToBeReadGenreId,
        "To Be Read",
        int.MaxValue,
        ["to be read", "tbr", "wishlist", "за четене"],
        IsOther: false);
}
