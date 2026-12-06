using LibraryDisplay.Core.Colors;
using LibraryDisplay.Core.Domain;
using LibraryDisplay.Core.Search;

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

    /// <summary>The shelf whose open space (floor to the board above) contains a height, or null (boards, plinth, crown).</summary>
    public int? ShelfAt(double yMm)
    {
        for (var shelf = 0; shelf < ShelfCount; shelf++)
        {
            var floor = ShelfFloorMm(shelf);
            if (yMm >= floor && yMm <= floor + ShelfClearHeightMm)
            {
                return shelf;
            }
        }

        return null;
    }
}

/// <summary>Where one book stands: unit index within its genre, shelf (0 = top), left edge from the unit's inner left.</summary>
public sealed record BookPlacement(long BookId, int UnitIndex, int Shelf, double XMm, BookSize Size, double Scale)
{
    /// <summary>Thickness actually used on the shelf (after scaling a too-tall book).</summary>
    public double ShelfThicknessMm => Size.ThicknessMm * Scale;
}

/// <summary>A genre's bookcase(s): one or more adjacent units under one sign.</summary>
public sealed record GenreSection(Genre Genre, int UnitCount, IReadOnlyList<BookPlacement> Placements)
{
    /// <summary>Decorations in the free shelf space (empty when decorations are off).</summary>
    public IReadOnlyList<DecorationPlacement> Decorations { get; init; } = [];

    /// <summary>Resolved bookcase visual preset for this genre.</summary>
    public BookcaseStyle ResolvedStyle { get; init; } = BookcaseStyle.ClassicOak;
}

/// <summary>Packs books onto shelves (spec §3.3 and §12). Pure and deterministic.</summary>
public static class ShelfLayout
{
    /// <summary>A shelf run narrower than this share of the shelf is aligned alternately left/right.</summary>
    public const double AlignThreshold = 0.8;

    /// <summary>Minimum open shelf space (mm) to the right of a book's front cover (+X face) for the cover to show.</summary>
    public const double ExposedCoverGapMm = 10;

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
            var scale = ScaleFor(size, spec);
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
    /// Like <see cref="Compute"/>, but the last (or only) unit spreads its books evenly over all shelves: contiguous
    /// runs that minimise the fullest shelf (spec §12.1). Short runs alternate left/right alignment.
    /// </summary>
    public static IReadOnlyList<BookPlacement> Spread(
        IEnumerable<(long BookId, BookSize Size)> books,
        BookcaseUnitSpec spec,
        ShelfAlignment alignment = ShelfAlignment.Alternating)
    {
        ArgumentNullException.ThrowIfNull(spec);
        var packed = Compute(books, spec);
        if (packed.Count == 0)
        {
            return packed;
        }

        var lastUnit = packed[^1].UnitIndex;
        var full = packed.Where(p => p.UnitIndex < lastUnit);
        var last = packed.Where(p => p.UnitIndex == lastUnit).ToList();
        var runs = BalancedRuns(last.Select(p => p.ShelfThicknessMm).ToList(), spec);
        var shelves = SpreadShelves(runs.Count, spec.ShelfCount);

        var spread = new List<BookPlacement>(last.Count);
        for (var r = 0; r < runs.Count; r++)
        {
            var x = 0.0;
            for (var i = runs[r].Start; i < runs[r].End; i++)
            {
                spread.Add(last[i] with { Shelf = shelves[r], XMm = x });
                x += last[i].ShelfThicknessMm + spec.GapBetweenBooksMm;
            }
        }

        return Align(full.Concat(spread).ToList(), spec, alignment);
    }

    /// <summary>
    /// The owner's arrangement (spec §12.3): books with a slot stand on that shelf in position order; a shelf that
    /// overflows pushes its last books to the front of the next shelf; books without a slot (added later) go after
    /// the last arranged book, in the order given.
    /// </summary>
    public static IReadOnlyList<BookPlacement> Arrange(
        IEnumerable<(long BookId, BookSize Size)> books,
        IReadOnlyDictionary<long, ShelfSlot> slots,
        BookcaseUnitSpec spec,
        ShelfAlignment alignment = ShelfAlignment.Alternating)
    {
        ArgumentNullException.ThrowIfNull(books);
        ArgumentNullException.ThrowIfNull(slots);
        ArgumentNullException.ThrowIfNull(spec);
        var list = books.ToList();
        var assigned = list.Where(b => slots.ContainsKey(b.BookId))
            .OrderBy(b => slots[b.BookId].Slot).ThenBy(b => slots[b.BookId].Position).ThenBy(b => b.BookId)
            .ToList();
        var unassigned = list.Where(b => !slots.ContainsKey(b.BookId)).ToList();
        var lastSlot = assigned.Count > 0 ? slots[assigned[^1].BookId].Slot : 0;

        var bySlot = new SortedDictionary<int, List<(long BookId, BookSize Size)>>();
        foreach (var book in assigned)
        {
            Add(bySlot, slots[book.BookId].Slot, book);
        }

        foreach (var book in unassigned)
        {
            Add(bySlot, lastSlot, book);
        }

        var placements = new List<BookPlacement>(list.Count);
        var carry = new List<(long BookId, BookSize Size)>();
        var maxSlot = bySlot.Count > 0 ? bySlot.Keys.Max() : 0;
        for (var slot = 0; slot <= maxSlot || carry.Count > 0; slot++)
        {
            var queue = new List<(long BookId, BookSize Size)>(carry);
            if (bySlot.TryGetValue(slot, out var own))
            {
                queue.AddRange(own);
            }

            carry = [];
            var x = 0.0;
            var hasBooks = false;
            foreach (var (bookId, size) in queue)
            {
                var scale = ScaleFor(size, spec);
                var thickness = Math.Min(size.ThicknessMm * scale, spec.InnerWidthMm);
                var start = hasBooks ? x + spec.GapBetweenBooksMm : 0;
                if (carry.Count > 0 || (hasBooks && start + thickness > spec.InnerWidthMm + 1e-9))
                {
                    carry.Add((bookId, size));
                    continue;
                }

                placements.Add(new BookPlacement(bookId, slot / spec.ShelfCount, slot % spec.ShelfCount, start, size, scale));
                x = start + thickness;
                hasBooks = true;
            }
        }

        return Align(placements, spec, alignment);
    }

    /// <summary>The section genre id a book is placed into: <see cref="VirtualGenres.ToBeReadGenreId"/> for TBR books, else its real <see cref="Book.GenreId"/>.</summary>
    public static long SectionGenreIdOf(Book book)
    {
        ArgumentNullException.ThrowIfNull(book);
        return book.ReadingStatus == ReadingStatus.ToBeRead ? VirtualGenres.ToBeReadGenreId : book.GenreId;
    }

    /// <summary>
    /// The whole library: genres in their order, empty genres hidden. Rainbow genres are colour-sorted (ties by id)
    /// and spread; manual genres follow <paramref name="slots"/>. Decorations fill free space when requested.
    /// </summary>
    public static IReadOnlyList<GenreSection> ComputeLibrary(
        IEnumerable<Book> books,
        IEnumerable<Genre> genres,
        BookcaseUnitSpec spec,
        IReadOnlyDictionary<long, ShelfSlot>? slots = null,
        bool decorate = false) =>
        ComputeLibrary(books, genres, spec, ShelfLayoutOptions.Default with { ShowDecorations = decorate }, slots);

    /// <summary>
    /// The whole library using the given <paramref name="options"/>: genres in their order, empty genres hidden,
    /// non-manual genres sorted and packed according to <paramref name="options"/>, manual genres following
    /// <paramref name="slots"/>, and styles/decorations resolved per genre.
    /// </summary>
    public static IReadOnlyList<GenreSection> ComputeLibrary(
        IEnumerable<Book> books,
        IEnumerable<Genre> genres,
        BookcaseUnitSpec spec,
        ShelfLayoutOptions options,
        IReadOnlyDictionary<long, ShelfSlot>? slots = null)
    {
        ArgumentNullException.ThrowIfNull(books);
        ArgumentNullException.ThrowIfNull(genres);
        ArgumentNullException.ThrowIfNull(spec);
        ArgumentNullException.ThrowIfNull(options);
        slots ??= new Dictionary<long, ShelfSlot>();
        var bookList = books.ToList();
        var genreList = genres.ToList();
        var ownedByGenre = bookList
            .Where(b => b.ReadingStatus == ReadingStatus.Owned)
            .GroupBy(b => b.GenreId)
            .ToDictionary(g => g.Key, g => g.OrderBy(b => b.Id).ToList());
        var sections = new List<GenreSection>();
        foreach (var genre in genreList.Where(g => g.Id != VirtualGenres.ToBeReadGenreId).OrderBy(g => g.SortOrder).ThenBy(g => g.Id))
        {
            if (!ownedByGenre.TryGetValue(genre.Id, out var genreBooks) || genreBooks.Count == 0)
            {
                continue;
            }

            sections.Add(BuildSection(genre, genreBooks, slots, spec, options));
        }

        var tbrBooks = bookList
            .Where(b => b.ReadingStatus == ReadingStatus.ToBeRead)
            .OrderBy(b => b.Id)
            .ToList();
        if (tbrBooks.Count > 0)
        {
            var tbrGenre = genreList.FirstOrDefault(g => g.Id == VirtualGenres.ToBeReadGenreId) ?? VirtualGenres.ToBeRead;
            sections.Add(BuildSection(tbrGenre, tbrBooks, slots, spec, options));
        }

        return sections;
    }

    private static GenreSection BuildSection(
        Genre genre,
        List<Book> genreBooks,
        IReadOnlyDictionary<long, ShelfSlot> slots,
        BookcaseUnitSpec spec,
        ShelfLayoutOptions options)
    {
        var ordered = OrderBooks(genreBooks, options.SortOrder, options.SortDirection)
            .Select(b => (b.Id, BookGeometry.SizeOf(b)));
        var placements = PackGenre(genre, ordered, slots, spec, options);
        var unitCount = placements.Max(p => p.UnitIndex) + 1;
        var resolvedStyle = BookcaseStyles.Resolve(genre, options.GlobalBookcaseStyle);
        var section = new GenreSection(genre, unitCount, placements)
        {
            ResolvedStyle = resolvedStyle,
        };
        if (options.ShowDecorations && options.DecorationCategories != DecorationCategories.None)
        {
            section = section with
            {
                Decorations = DecorationPlanner.Plan(genre.Id, unitCount, placements, spec, options.DecorationCategories, resolvedStyle),
            };
        }

        return section;
    }

    /// <summary>
    /// On one shelf, the book whose front cover (+X face) faces open space, or null when no front cover is exposed
    /// (empty shelf, right-aligned shelf pressed against the right panel, or a full shelf). Pass every book standing
    /// on the shelf so a format without a front cover at the open end does not expose the neighbour behind it.
    /// </summary>
    public static BookPlacement? FrontCoverFacingOpenSpace(IEnumerable<BookPlacement> shelfBooks, BookcaseUnitSpec spec)
    {
        ArgumentNullException.ThrowIfNull(shelfBooks);
        ArgumentNullException.ThrowIfNull(spec);
        BookPlacement? rightmost = null;
        var rightEdge = double.NegativeInfinity;
        foreach (var placement in shelfBooks)
        {
            var edge = placement.XMm + placement.ShelfThicknessMm;
            if (edge > rightEdge)
            {
                rightEdge = edge;
                rightmost = placement;
            }
        }

        if (rightmost is null)
        {
            return null;
        }

        return spec.InnerWidthMm - rightEdge >= ExposedCoverGapMm - 1e-9 ? rightmost : null;
    }

    /// <summary>Shelves that are not nearly full get their books aligned according to <paramref name="alignment"/>.</summary>
    private static List<BookPlacement> Align(List<BookPlacement> placements, BookcaseUnitSpec spec, ShelfAlignment alignment)
    {
        var result = new List<BookPlacement>(placements.Count);
        foreach (var shelf in placements.GroupBy(p => (p.UnitIndex, p.Shelf)))
        {
            var run = shelf.OrderBy(p => p.XMm).ToList();
            var width = run[^1].XMm + run[^1].ShelfThicknessMm;
            var offset = AlignmentOffset(width, shelf.Key.Shelf, spec.InnerWidthMm, alignment);
            result.AddRange(run.Select(p => p with { XMm = p.XMm + offset }));
        }

        return result.OrderBy(p => p.UnitIndex).ThenBy(p => p.Shelf).ThenBy(p => p.XMm).ToList();
    }

    private static double AlignmentOffset(double width, int shelf, double innerWidthMm, ShelfAlignment alignment)
    {
        if (width >= innerWidthMm * AlignThreshold)
        {
            return 0;
        }

        return alignment switch
        {
            ShelfAlignment.Left => 0,
            ShelfAlignment.Right => innerWidthMm - width,
            ShelfAlignment.Center => (innerWidthMm - width) / 2.0,
            ShelfAlignment.Alternating => shelf % 2 == 1 ? innerWidthMm - width : 0,
            _ => 0,
        };
    }

    private static IReadOnlyList<BookPlacement> PackGenre(
        Genre genre,
        IEnumerable<(long BookId, BookSize Size)> ordered,
        IReadOnlyDictionary<long, ShelfSlot> slots,
        BookcaseUnitSpec spec,
        ShelfLayoutOptions options)
    {
        if (genre.Order == GenreOrder.Manual)
        {
            return Arrange(ordered, slots, spec, options.Alignment);
        }

        return options.FillMode == ShelfFillMode.TopDown
            ? Align(Compute(ordered, spec).ToList(), spec, options.Alignment)
            : Spread(ordered, spec, options.Alignment);
    }

    private static List<Book> OrderBooks(IReadOnlyList<Book> genreBooks, ShelfSortOrder sortOrder, SortDirection direction)
    {
        var ordered = sortOrder switch
        {
            ShelfSortOrder.Author => genreBooks
                .OrderBy(b => string.IsNullOrWhiteSpace(b.Authors) ? 1 : 0)
                .ThenBy(b => TextFolding.Fold(b.Authors), StringComparer.Ordinal)
                .ThenBy(b => TextFolding.Fold(b.Title), StringComparer.Ordinal)
                .ThenBy(b => b.Id)
                .ToList(),
            ShelfSortOrder.Title => genreBooks
                .OrderBy(b => TextFolding.Fold(b.Title), StringComparer.Ordinal)
                .ThenBy(b => b.Id)
                .ToList(),
            ShelfSortOrder.Height => genreBooks
                .Select(b => (Book: b, Size: BookGeometry.SizeOf(b)))
                .OrderBy(x => x.Size.HeightMm)
                .ThenBy(x => x.Size.ThicknessMm)
                .ThenBy(x => x.Book.Id)
                .Select(x => x.Book)
                .ToList(),
            _ => RainbowOrder.Sort(genreBooks, b => b.SpineColor).ToList(),
        };

        if (direction == SortDirection.Descending)
        {
            ordered.Reverse();
        }

        return ordered;
    }

    private static double ScaleFor(BookSize size, BookcaseUnitSpec spec) =>
        size.HeightMm > spec.ShelfClearHeightMm ? spec.ShelfClearHeightMm / size.HeightMm : 1.0;

    private static void Add(SortedDictionary<int, List<(long, BookSize)>> bySlot, int slot, (long, BookSize) book)
    {
        if (!bySlot.TryGetValue(slot, out var list))
        {
            list = [];
            bySlot[slot] = list;
        }

        list.Add(book);
    }

    /// <summary>
    /// Splits widths into min(n, shelves) contiguous runs that minimise the widest run (gaps included), never
    /// exceeding the shelf width. Classic linear partition by dynamic programming.
    /// </summary>
    internal static List<(int Start, int End)> BalancedRuns(IReadOnlyList<double> widths, BookcaseUnitSpec spec)
    {
        var n = widths.Count;
        var runs = Math.Min(n, spec.ShelfCount);
        if (runs == 0)
        {
            return [];
        }

        var prefix = new double[n + 1];
        for (var i = 0; i < n; i++)
        {
            prefix[i + 1] = prefix[i] + widths[i];
        }

        double RunWidth(int start, int end) => prefix[end] - prefix[start] + ((end - start - 1) * spec.GapBetweenBooksMm);

        // best[m, j]: smallest possible widest run when the first j books form m runs.
        var best = new double[runs + 1, n + 1];
        var cut = new int[runs + 1, n + 1];
        for (var m = 0; m <= runs; m++)
        {
            for (var j = 0; j <= n; j++)
            {
                best[m, j] = double.PositiveInfinity;
            }
        }

        best[0, 0] = 0;
        for (var m = 1; m <= runs; m++)
        {
            for (var j = m; j <= n; j++)
            {
                for (var i = m - 1; i < j; i++)
                {
                    var width = RunWidth(i, j);
                    if (width > spec.InnerWidthMm + 1e-9 && j - i > 1)
                    {
                        continue;
                    }

                    var candidate = Math.Max(best[m - 1, i], width);
                    if (candidate < best[m, j] - 1e-9)
                    {
                        best[m, j] = candidate;
                        cut[m, j] = i;
                    }
                }
            }
        }

        var result = new List<(int Start, int End)>(runs);
        var end = n;
        for (var m = runs; m >= 1; m--)
        {
            var start = cut[m, end];
            result.Add((start, end));
            end = start;
        }

        result.Reverse();
        return result;
    }

    /// <summary>Which shelf each of <paramref name="runCount"/> runs goes on: all shelves, or evenly spaced when fewer.</summary>
    internal static int[] SpreadShelves(int runCount, int shelfCount)
    {
        if (runCount <= 1)
        {
            return runCount == 1 ? [0] : [];
        }

        return Enumerable.Range(0, runCount)
            .Select(r => (int)Math.Round(r * (shelfCount - 1) / (double)(runCount - 1), MidpointRounding.AwayFromZero))
            .ToArray();
    }
}
