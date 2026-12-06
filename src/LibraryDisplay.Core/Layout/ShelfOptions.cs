using LibraryDisplay.Core.Domain;

namespace LibraryDisplay.Core.Layout;

public enum ShelfAlignment
{
    Alternating,
    Left,
    Right,
    Center,
}

public enum ShelfFillMode
{
    Spread,
    TopDown,
}

public enum ShelfSortOrder
{
    Rainbow,
    Author,
    Title,
    Height,
}

public enum SortDirection
{
    Ascending,
    Descending,
}

[Flags]
public enum DecorationCategories
{
    None = 0,
    Bookends = 1 << 0,
    Plants = 1 << 1,
    Lights = 1 << 2,
    Ornaments = 1 << 3,
    BrickFigures = 1 << 4,
    All = Bookends | Plants | Lights | Ornaments | BrickFigures,
}

public sealed record ShelfLayoutOptions
{
    public static ShelfLayoutOptions Default { get; } = new();

    public ShelfAlignment Alignment { get; init; } = ShelfAlignment.Alternating;
    public ShelfFillMode FillMode { get; init; } = ShelfFillMode.Spread;
    public ShelfSortOrder SortOrder { get; init; } = ShelfSortOrder.Rainbow;
    public SortDirection SortDirection { get; init; } = SortDirection.Ascending;
    public bool ShowDecorations { get; init; }
    public DecorationCategories DecorationCategories { get; init; } = DecorationCategories.All;
    public BookcaseStyle GlobalBookcaseStyle { get; init; } = BookcaseStyle.Auto;
}
