using LibraryDisplay.Core.Colors;
using LibraryDisplay.Core.Domain;

namespace LibraryDisplay.Core.Layout;

/// <summary>One bookcase unit (spec §3.2). Millimetres.</summary>
public sealed record BookcaseUnitSpec
{
    public static BookcaseUnitSpec Default { get; } = new();

    public double InnerWidthMm { get; init; } = 900;
    public int ShelfCount { get; init; } = 5;
    public double ShelfClearHeightMm { get; init; } = 300;
    public double DepthMm { get; init; } = 280;
    public double GapBetweenBooksMm { get; init; } = 1.5;

    /// <summary>Side panel thickness; a unit's outer width = inner width + 2 × this.</summary>
    public double SidePanelMm { get; init; } = 25;

    public double ShelfBoardMm { get; init; } = 20;
    public double PlinthMm { get; init; } = 70;
    public double TopBoardMm { get; init; } = 25;
    public double BackPanelMm { get; init; } = 10;

    /// <summary>How far book spines stand back from the shelf's front edge.</summary>
    public double SpineInsetMm { get; init; } = 12;

    public double OuterWidthMm => InnerWidthMm + (2 * SidePanelMm);

    public double OuterDepthMm => DepthMm + BackPanelMm;

    /// <summary>Plinth + bottom board + shelves (clear height + board each, last board replaced by the top).</summary>
    public double TotalHeightMm => PlinthMm + (ShelfCount * (ShelfClearHeightMm + ShelfBoardMm)) + TopBoardMm;

    /// <summary>Height of the surface books stand on, for shelf 0 (top) … ShelfCount − 1 (bottom).</summary>
    public double ShelfFloorMm(int shelf)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(shelf);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(shelf, ShelfCount);
        return PlinthMm + ShelfBoardMm + ((ShelfCount - 1 - shelf) * (ShelfClearHeightMm + ShelfBoardMm));
    }
}

/// <summary>Where one book stands: unit index within its genre, shelf (0 = top), left edge from the unit's inner left.</summary>
public sealed record BookPlacement(long BookId, int UnitIndex, int Shelf, double XMm, BookSize Size, double Scale)
{
    /// <summary>Thickness actually used on the shelf (after scaling a too-tall book).</summary>
    public double ShelfThicknessMm => Size.ThicknessMm * Scale;
}

/// <summary>A genre's bookcase(s): one or more adjacent units under one sign.</summary>
public sealed record GenreSection(Genre Genre, int UnitCount, IReadOnlyList<BookPlacement> Placements);

/// <summary>Packs books onto shelves (spec §3.3). Pure and deterministic.</summary>
public static class ShelfLayout
{
    /// <summary>
    /// Packs <paramref name="books"/> in the given order: left → right, top shelf first, gap between books; a book
    /// that does not fit starts the next shelf; a full unit starts the next unit. Books taller than the clear height
    /// are scaled down uniformly to fit.
    /// </summary>
    public static IReadOnlyList<BookPlacement> Compute(IEnumerable<(long BookId, BookSize Size)> books, BookcaseUnitSpec spec)
    {
        ArgumentNullException.ThrowIfNull(books);
        ArgumentNullException.ThrowIfNull(spec);
        var placements = new List<BookPlacement>();
        int unit = 0, shelf = 0;
        var x = 0.0;
        var shelfHasBooks = false;

        foreach (var (bookId, size) in books)
        {
            var scale = size.HeightMm > spec.ShelfClearHeightMm ? spec.ShelfClearHeightMm / size.HeightMm : 1.0;
            var thickness = Math.Min(size.ThicknessMm * scale, spec.InnerWidthMm);
            var start = shelfHasBooks ? x + spec.GapBetweenBooksMm : 0;
            if (shelfHasBooks && start + thickness > spec.InnerWidthMm + 1e-9)
            {
                shelf++;
                if (shelf == spec.ShelfCount)
                {
                    shelf = 0;
                    unit++;
                }

                start = 0;
            }

            placements.Add(new BookPlacement(bookId, unit, shelf, start, size, scale));
            x = start + thickness;
            shelfHasBooks = true;
        }

        return placements;
    }

    /// <summary>
    /// The whole library: genres in their order, empty genres hidden, each genre's books in rainbow order
    /// (ties by id) packed into one or more units.
    /// </summary>
    public static IReadOnlyList<GenreSection> ComputeLibrary(IEnumerable<Book> books, IEnumerable<Genre> genres, BookcaseUnitSpec spec)
    {
        ArgumentNullException.ThrowIfNull(books);
        ArgumentNullException.ThrowIfNull(genres);
        var byGenre = books.GroupBy(b => b.GenreId).ToDictionary(g => g.Key, g => g.OrderBy(b => b.Id).ToList());
        var sections = new List<GenreSection>();
        foreach (var genre in genres.OrderBy(g => g.SortOrder).ThenBy(g => g.Id))
        {
            if (!byGenre.TryGetValue(genre.Id, out var genreBooks) || genreBooks.Count == 0)
            {
                continue;
            }

            var ordered = RainbowOrder.Sort(genreBooks, b => b.SpineColor);
            var placements = Compute(ordered.Select(b => (b.Id, BookGeometry.SizeOf(b))), spec);
            sections.Add(new GenreSection(genre, placements[^1].UnitIndex + 1, placements));
        }

        return sections;
    }
}
