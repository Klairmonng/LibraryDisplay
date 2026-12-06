using LibraryDisplay.Core.Domain;
using LibraryDisplay.Core.Layout;

namespace LibraryDisplay.Core.Tests.Layout;

public sealed class SpreadTests
{
    private static readonly BookcaseUnitSpec Spec = BookcaseUnitSpec.Default;

    private static IEnumerable<(long, BookSize)> Books(int count, double thickness = 25) =>
        Enumerable.Range(1, count).Select(i => ((long)i, new BookSize(215, 135, thickness)));

    [Fact]
    public void Spread_ElevenBooks_UseAllFiveShelvesEvenly()
    {
        var placements = ShelfLayout.Spread(Books(11), Spec);

        var perShelf = placements.GroupBy(p => p.Shelf).ToDictionary(g => g.Key, g => g.Count());
        Assert.Equal([0, 1, 2, 3, 4], perShelf.Keys.Order());
        Assert.All(perShelf.Values, count => Assert.InRange(count, 2, 3));
        Assert.All(placements, p => Assert.Equal(0, p.UnitIndex));
    }

    [Fact]
    public void Spread_KeepsOrderAcrossShelves()
    {
        var placements = ShelfLayout.Spread(Books(11), Spec);

        var reading = placements.OrderBy(p => p.Shelf).ThenBy(p => p.XMm).Select(p => p.BookId);
        Assert.Equal(Enumerable.Range(1, 11).Select(i => (long)i), reading);
    }

    [Fact]
    public void Spread_ThreeBooks_SpaceShelvesOut()
    {
        var placements = ShelfLayout.Spread(Books(3), Spec);

        Assert.Equal([0, 2, 4], placements.Select(p => p.Shelf));
    }

    [Fact]
    public void Spread_ShortRuns_AlternateLeftAndRight()
    {
        var placements = ShelfLayout.Spread(Books(10), Spec);

        var shelf0 = placements.Where(p => p.Shelf == 0).ToList();
        var shelf1 = placements.Where(p => p.Shelf == 1).ToList();
        Assert.Equal(0, shelf0.Min(p => p.XMm));
        Assert.Equal(Spec.InnerWidthMm, shelf1.Max(p => p.XMm + p.ShelfThicknessMm), 6);
    }

    [Fact]
    public void Spread_FullUnits_StayPackedTopFirst()
    {
        // 300 × 25 mm books: unit 0 is full (packed), unit 1 holds the rest spread out.
        var placements = ShelfLayout.Spread(Books(300), Spec);
        var packed = ShelfLayout.Compute(Books(300), Spec);

        Assert.Equal(packed.Where(p => p.UnitIndex == 0), placements.Where(p => p.UnitIndex == 0));
        Assert.Equal(5, placements.Where(p => p.UnitIndex == 1).Select(p => p.Shelf).Distinct().Count());
    }

    [Fact]
    public void Spread_NeverOverfillsAShelf()
    {
        var mixed = Enumerable.Range(1, 120).Select(i => ((long)i, new BookSize(215, 135, 6 + (i * 7 % 40))));

        var placements = ShelfLayout.Spread(mixed, Spec);

        Assert.All(placements, p => Assert.InRange(p.XMm + p.ShelfThicknessMm, 0, Spec.InnerWidthMm + 1e-6));
    }

    [Fact]
    public void BalancedRuns_MinimisesTheWidestRun()
    {
        var runs = ShelfLayout.BalancedRuns([100, 100, 100, 300, 100, 100], Spec with { ShelfCount = 3, GapBetweenBooksMm = 0 });

        // Best split: [100,100,100] [300] [100,100] → widest 300.
        Assert.Equal([(0, 3), (3, 4), (4, 6)], runs);
    }
}

public sealed class ArrangeTests
{
    private static readonly BookcaseUnitSpec Small = BookcaseUnitSpec.Default with { InnerWidthMm = 100, ShelfCount = 2 };

    private static List<(long, BookSize)> Books(params double[] thicknesses) =>
        thicknesses.Select((t, i) => ((long)(i + 1), new BookSize(200, 130, t))).ToList();

    [Fact]
    public void Arrange_FollowsSlotsAndPositions()
    {
        var slots = new Dictionary<long, ShelfSlot>
        {
            [1] = new(1, 1),
            [2] = new(1, 0),
            [3] = new(0, 0),
        };

        var placements = ShelfLayout.Arrange(Books(20, 20, 20), slots, Small);

        Assert.Equal([3L], placements.Where(p => p.Shelf == 0).Select(p => p.BookId));
        Assert.Equal([2L, 1L], placements.Where(p => p.Shelf == 1).OrderBy(p => p.XMm).Select(p => p.BookId));
    }

    [Fact]
    public void Arrange_FullShelf_PushesLastBooksToNextShelf()
    {
        var slots = new Dictionary<long, ShelfSlot> { [1] = new(0, 0), [2] = new(0, 1), [3] = new(0, 2) };

        var placements = ShelfLayout.Arrange(Books(45, 45, 45), slots, Small);

        Assert.Equal(0, placements.Single(p => p.BookId == 1).Shelf);
        Assert.Equal(0, placements.Single(p => p.BookId == 2).Shelf);
        Assert.Equal(1, placements.Single(p => p.BookId == 3).Shelf);
    }

    [Fact]
    public void Arrange_OverflowPastLastShelf_StartsANewUnit()
    {
        var slots = new Dictionary<long, ShelfSlot> { [1] = new(1, 0), [2] = new(1, 1), [3] = new(1, 2) };

        var placements = ShelfLayout.Arrange(Books(45, 45, 45), slots, Small);

        var third = placements.Single(p => p.BookId == 3);
        Assert.Equal((1, 0), (third.UnitIndex, third.Shelf));
    }

    [Fact]
    public void Arrange_NewBooks_GoAfterTheLastArrangedBook()
    {
        var slots = new Dictionary<long, ShelfSlot> { [2] = new(1, 0) };

        var placements = ShelfLayout.Arrange(Books(20, 20, 20), slots, Small);

        Assert.Equal([2L, 1L, 3L], placements.Where(p => p.Shelf == 1).OrderBy(p => p.XMm).Select(p => p.BookId));
        Assert.DoesNotContain(placements, p => p.Shelf == 0);
    }

    [Fact]
    public void ComputeLibrary_ManualGenre_UsesSlots_RainbowGenreIgnoresThem()
    {
        var manual = new Genre(1, "Поезия", 0, [], false) { Order = GenreOrder.Manual };
        var rainbow = new Genre(2, "Other", 1, [], true);
        var books = new[]
        {
            ShelfLayoutTests.Book(10, 1, "#D01010"),
            ShelfLayoutTests.Book(11, 1, "#0040FF"),
            ShelfLayoutTests.Book(12, 2, "#0040FF"),
            ShelfLayoutTests.Book(13, 2, "#D01010"),
        };
        var slots = new Dictionary<long, ShelfSlot> { [11] = new(3, 0), [10] = new(3, 1), [12] = new(0, 0) };

        var sections = ShelfLayout.ComputeLibrary(books, [manual, rainbow], BookcaseUnitSpec.Default, slots);

        Assert.All(sections[0].Placements, p => Assert.Equal(3, p.Shelf));
        Assert.Equal([11L, 10L], sections[0].Placements.OrderBy(p => p.XMm).Select(p => p.BookId));
        Assert.Equal([13L, 12L], sections[1].Placements.Select(p => p.BookId)); // red before blue: slots ignored
    }
}

public sealed class ManualArrangementTests
{
    [Fact]
    public void FromPlacements_NumbersEachShelfLeftToRight()
    {
        var size = new BookSize(200, 130, 20);
        var placements = new[]
        {
            new BookPlacement(5, 0, 1, 500, size, 1),
            new BookPlacement(6, 0, 1, 100, size, 1),
            new BookPlacement(7, 1, 0, 0, size, 1),
        };

        var slots = ManualArrangement.FromPlacements(placements, shelfCount: 5);

        Assert.Equal(new ShelfSlot(1, 1), slots[5]);
        Assert.Equal(new ShelfSlot(1, 0), slots[6]);
        Assert.Equal(new ShelfSlot(5, 0), slots[7]);
    }

    [Fact]
    public void Move_WithinShelf_ReordersAndRenumbers()
    {
        var slots = new Dictionary<long, ShelfSlot> { [1] = new(0, 0), [2] = new(0, 1), [3] = new(0, 2) };

        var moved = ManualArrangement.Move(slots, bookId: 3, targetSlot: 0, targetIndex: 0);

        Assert.Equal(new ShelfSlot(0, 0), moved[3]);
        Assert.Equal(new ShelfSlot(0, 1), moved[1]);
        Assert.Equal(new ShelfSlot(0, 2), moved[2]);
    }

    [Fact]
    public void Move_ToAnotherShelf_ClosesTheGapAndInserts()
    {
        var slots = new Dictionary<long, ShelfSlot> { [1] = new(0, 0), [2] = new(0, 1), [3] = new(2, 0) };

        var moved = ManualArrangement.Move(slots, bookId: 1, targetSlot: 2, targetIndex: 99);

        Assert.Equal(new ShelfSlot(0, 0), moved[2]);
        Assert.Equal(new ShelfSlot(2, 0), moved[3]);
        Assert.Equal(new ShelfSlot(2, 1), moved[1]);
    }

    [Fact]
    public void InsertionIndex_CountsBookCentresLeftOfTheDrop_SkippingTheMovingBook()
    {
        var size = new BookSize(200, 130, 20);
        var shelf = new[]
        {
            new BookPlacement(1, 0, 0, 0, size, 1),   // centre 10
            new BookPlacement(2, 0, 0, 22, size, 1),  // centre 32 (moving)
            new BookPlacement(3, 0, 0, 44, size, 1),  // centre 54
        };

        Assert.Equal(0, ManualArrangement.InsertionIndex(shelf, 5, movingBookId: 2));
        Assert.Equal(1, ManualArrangement.InsertionIndex(shelf, 40, movingBookId: 2));
        Assert.Equal(2, ManualArrangement.InsertionIndex(shelf, 800, movingBookId: 2));
        Assert.Equal(0, ManualArrangement.InsertionIndex([], 300, movingBookId: 2));
    }

    [Fact]
    public void SlotOf_SecondUnitThirdShelf_IsShelfCountPlusTwo()
    {
        Assert.Equal(7, ManualArrangement.SlotOf(unitInGenre: 1, shelf: 2, shelfCount: 5));
    }

    [Fact]
    public void SameAs_ComparesEveryBook()
    {
        var a = new Dictionary<long, ShelfSlot> { [1] = new(0, 0), [2] = new(0, 1) };
        var b = new Dictionary<long, ShelfSlot> { [2] = new(0, 1), [1] = new(0, 0) };
        var c = new Dictionary<long, ShelfSlot> { [1] = new(0, 1), [2] = new(0, 0) };

        Assert.True(ManualArrangement.SameAs(a, b));
        Assert.False(ManualArrangement.SameAs(a, c));
        Assert.False(ManualArrangement.SameAs(a, new Dictionary<long, ShelfSlot> { [1] = new(0, 0) }));
    }

    [Fact]
    public void Move_DoesNotChangeTheInput()
    {
        var slots = new Dictionary<long, ShelfSlot> { [1] = new(0, 0), [2] = new(0, 1) };

        _ = ManualArrangement.Move(slots, 2, 0, 0);

        Assert.Equal(new ShelfSlot(0, 1), slots[2]);
    }
}

public sealed class DecorationPlannerTests
{
    private static readonly BookcaseUnitSpec Spec = BookcaseUnitSpec.Default;

    private static IReadOnlyList<BookPlacement> SpreadBooks(int count) =>
        ShelfLayout.Spread(Enumerable.Range(1, count).Select(i => ((long)i, new BookSize(215, 135, 25))), Spec);

    [Fact]
    public void Plan_SameInput_IsDeterministic()
    {
        var books = SpreadBooks(11);

        Assert.Equal(DecorationPlanner.Plan(7, 1, books, Spec), DecorationPlanner.Plan(7, 1, books, Spec));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(3)]
    [InlineData(11)]
    [InlineData(60)]
    public void Plan_NeverOverlapsBooksOrLeavesTheShelf(int bookCount)
    {
        var books = SpreadBooks(bookCount);
        var units = bookCount == 0 ? 1 : books.Max(b => b.UnitIndex) + 1;

        var decorations = DecorationPlanner.Plan(3, units, books, Spec);

        foreach (var d in decorations)
        {
            Assert.InRange(d.XMm, -1e-6, Spec.InnerWidthMm - d.WidthMm + 1e-6);
            Assert.DoesNotContain(books, b => b.UnitIndex == d.UnitIndex && b.Shelf == d.Shelf
                && b.XMm < d.XMm + d.WidthMm - 1e-6 && d.XMm < b.XMm + b.ShelfThicknessMm - 1e-6);
            Assert.DoesNotContain(decorations, o => !ReferenceEquals(o, d) && o.UnitIndex == d.UnitIndex && o.Shelf == d.Shelf
                && o.XMm < d.XMm + d.WidthMm - 1e-6 && d.XMm < o.XMm + o.WidthMm - 1e-6);
        }
    }

    [Fact]
    public void Plan_ShelvesWithRoom_GetABookendAgainstTheRun()
    {
        var books = SpreadBooks(11);

        var bookends = DecorationPlanner.Plan(1, 1, books, Spec).Where(d => d.Kind == DecorationKind.Bookend).ToList();

        Assert.Equal(5, bookends.Count);
        foreach (var bookend in bookends)
        {
            var run = books.Where(b => b.Shelf == bookend.Shelf).ToList();
            var touchesRight = Math.Abs(bookend.XMm - (run.Max(b => b.XMm + b.ShelfThicknessMm) + Spec.GapBetweenBooksMm)) < 1e-6;
            var touchesLeft = Math.Abs(bookend.XMm + bookend.WidthMm + Spec.GapBetweenBooksMm - run.Min(b => b.XMm)) < 1e-6;
            Assert.True(touchesRight || touchesLeft);
        }
    }

    [Fact]
    public void Plan_AtMostOneLampPerUnit_AndNoKindTwiceOnAShelf()
    {
        for (var genre = 1; genre <= 40; genre++)
        {
            var decorations = DecorationPlanner.Plan(genre, 1, [], Spec);

            Assert.True(decorations.Count(d => d.Kind == DecorationKind.Lamp) <= 1);
            Assert.All(decorations.GroupBy(d => d.Shelf), shelf =>
                Assert.Equal(shelf.Count(), shelf.Select(d => d.Kind).Distinct().Count()));
        }
    }

    [Fact]
    public void Plan_FullShelves_GetNothing()
    {
        var books = ShelfLayout.Compute(Enumerable.Range(1, 200).Select(i => ((long)i, new BookSize(215, 135, 22))), Spec)
            .Where(b => b.UnitIndex == 0).ToList();

        var decorations = DecorationPlanner.Plan(1, 1, books, Spec);

        Assert.Empty(decorations);
    }

    [Fact]
    public void ComputeLibrary_Decorate_AddsDecorationsOnlyWhenAsked()
    {
        var genres = new[] { new Genre(1, "Фентъзи", 0, [], false) };
        var books = Enumerable.Range(1, 8).Select(i => ShelfLayoutTests.Book(i, 1, "#2F5D3A")).ToList();

        Assert.Empty(ShelfLayout.ComputeLibrary(books, genres, Spec)[0].Decorations);
        Assert.NotEmpty(ShelfLayout.ComputeLibrary(books, genres, Spec, decorate: true)[0].Decorations);
    }

    [Fact]
    public void CategoryOf_EveryDecorationKind_MapsToSingleCategoryFlag()
    {
        foreach (var kind in Enum.GetValues<DecorationKind>())
        {
            var category = DecorationCatalog.CategoryOf(kind);
            Assert.NotEqual(DecorationCategories.None, category);
            Assert.True(DecorationCategories.All.HasFlag(category));
        }

        Assert.Equal(DecorationCategories.Bookends, DecorationCatalog.CategoryOf(DecorationKind.Bookend));
        Assert.Equal(DecorationCategories.Plants, DecorationCatalog.CategoryOf(DecorationKind.Plant));
        Assert.Equal(DecorationCategories.Plants, DecorationCatalog.CategoryOf(DecorationKind.Succulent));
        Assert.Equal(DecorationCategories.Lights, DecorationCatalog.CategoryOf(DecorationKind.Candles));
        Assert.Equal(DecorationCategories.Lights, DecorationCatalog.CategoryOf(DecorationKind.Lamp));
        Assert.Equal(DecorationCategories.Ornaments, DecorationCatalog.CategoryOf(DecorationKind.Globe));
        Assert.Equal(DecorationCategories.Ornaments, DecorationCatalog.CategoryOf(DecorationKind.Hourglass));
        Assert.Equal(DecorationCategories.Ornaments, DecorationCatalog.CategoryOf(DecorationKind.Frame));
        Assert.Equal(DecorationCategories.Ornaments, DecorationCatalog.CategoryOf(DecorationKind.BookStack));
        Assert.Equal(DecorationCategories.BrickFigures, DecorationCatalog.CategoryOf(DecorationKind.BrickSnowman));
        Assert.Equal(DecorationCategories.BrickFigures, DecorationCatalog.CategoryOf(DecorationKind.BrickTree));
        Assert.Equal(DecorationCategories.BrickFigures, DecorationCatalog.CategoryOf(DecorationKind.BrickRobot));
        Assert.Equal(DecorationCategories.BrickFigures, DecorationCatalog.CategoryOf(DecorationKind.BrickDuck));
    }

    [Fact]
    public void Plan_CategoryFiltering_RespectsSelectedFlags()
    {
        var books = SpreadBooks(11);

        Assert.Empty(DecorationPlanner.Plan(1, 1, books, Spec, DecorationCategories.None));

        var onlyBookends = DecorationPlanner.Plan(1, 1, books, Spec, DecorationCategories.Bookends);
        Assert.NotEmpty(onlyBookends);
        Assert.All(onlyBookends, d => Assert.Equal(DecorationKind.Bookend, d.Kind));

        var onlyPlants = DecorationPlanner.Plan(1, 1, books, Spec, DecorationCategories.Plants);
        Assert.NotEmpty(onlyPlants);
        Assert.All(onlyPlants, d => Assert.Equal(DecorationCategories.Plants, DecorationCatalog.CategoryOf(d.Kind)));

        var lightsAndBricks = DecorationPlanner.Plan(1, 1, books, Spec, DecorationCategories.Lights | DecorationCategories.BrickFigures);
        Assert.NotEmpty(lightsAndBricks);
        Assert.All(lightsAndBricks, d =>
            Assert.True((DecorationCategories.Lights | DecorationCategories.BrickFigures).HasFlag(DecorationCatalog.CategoryOf(d.Kind))));
    }

    [Fact]
    public void Plan_CenteredRun_PlacesBookendsAndDecorationsOnBothSidesWithoutOverlap()
    {
        var books = ShelfLayout.Spread(
            Enumerable.Range(1, 10).Select(i => ((long)i, new BookSize(215, 135, 25))),
            Spec,
            ShelfAlignment.Center);

        var decorations = DecorationPlanner.Plan(5, 1, books, Spec, DecorationCategories.All, BookcaseStyle.ClassicOak);

        for (var shelf = 0; shelf < Spec.ShelfCount; shelf++)
        {
            var run = books.Where(b => b.Shelf == shelf).ToList();
            var runLeft = run.Min(b => b.XMm);
            var runRight = run.Max(b => b.XMm + b.ShelfThicknessMm);
            var shelfDecos = decorations.Where(d => d.Shelf == shelf).ToList();

            var bookends = shelfDecos.Where(d => d.Kind == DecorationKind.Bookend).ToList();
            Assert.Equal(2, bookends.Count);
            Assert.Contains(bookends, b => b.Mirrored && b.XMm + b.WidthMm <= runLeft);
            Assert.Contains(bookends, b => !b.Mirrored && b.XMm >= runRight);

            var freeStanding = shelfDecos.Where(d => d.Kind != DecorationKind.Bookend).ToList();
            Assert.Contains(freeStanding, d => d.XMm + d.WidthMm <= runLeft);
            Assert.Contains(freeStanding, d => d.XMm >= runRight);
            Assert.Equal(freeStanding.Count, freeStanding.Select(d => d.Kind).Distinct().Count());
        }

        foreach (var d in decorations)
        {
            Assert.InRange(d.XMm, -1e-6, Spec.InnerWidthMm - d.WidthMm + 1e-6);
            Assert.DoesNotContain(books, b => b.UnitIndex == d.UnitIndex && b.Shelf == d.Shelf
                && b.XMm < d.XMm + d.WidthMm - 1e-6 && d.XMm < b.XMm + b.ShelfThicknessMm - 1e-6);
            Assert.DoesNotContain(decorations, o => !ReferenceEquals(o, d) && o.UnitIndex == d.UnitIndex && o.Shelf == d.Shelf
                && o.XMm < d.XMm + d.WidthMm - 1e-6 && d.XMm < o.XMm + o.WidthMm - 1e-6);
        }
    }

    [Fact]
    public void PoolFor_ConcreteStyles_HaveDistinctWeightsAndShiftDistribution()
    {
        Assert.Equal(DecorationCatalog.Pool, DecorationCatalog.PoolFor(BookcaseStyle.Auto));
        Assert.Equal(DecorationCatalog.Pool, DecorationCatalog.PoolFor(BookcaseStyle.ClassicOak));
        foreach (var style in BookcaseStyles.Concrete)
        {
            Assert.NotEmpty(DecorationCatalog.PoolFor(style));
        }

        int CountKind(BookcaseStyle style, DecorationKind kind) =>
            Enumerable.Range(1, 60)
                .SelectMany(genreId => DecorationPlanner.Plan(genreId, 1, [], Spec, DecorationCategories.All, style))
                .Count(d => d.Kind == kind);

        Assert.True(CountKind(BookcaseStyle.Gothic, DecorationKind.Candles) > CountKind(BookcaseStyle.SciFi, DecorationKind.Candles));
        Assert.True(CountKind(BookcaseStyle.SciFi, DecorationKind.BrickRobot) > CountKind(BookcaseStyle.Modern, DecorationKind.BrickRobot));
        Assert.True(CountKind(BookcaseStyle.Modern, DecorationKind.Plant) > CountKind(BookcaseStyle.SciFi, DecorationKind.Plant));
        Assert.True(CountKind(BookcaseStyle.DarkStudy, DecorationKind.Globe) > CountKind(BookcaseStyle.Modern, DecorationKind.Globe));
    }
}

public sealed class ShelfLayoutOptionsTests
{
    private static readonly BookcaseUnitSpec Spec = BookcaseUnitSpec.Default;

    private static IEnumerable<(long, BookSize)> SizedBooks(int count, double thickness = 25) =>
        Enumerable.Range(1, count).Select(i => ((long)i, new BookSize(215, 135, thickness)));

    private static Book MakeBook(long id, long genreId, string title, string authors, string color, double heightMm = 215, double thicknessMm = 25) => new()
    {
        Id = id,
        Title = title,
        Authors = authors,
        Format = BookFormat.Paperback,
        Source = BookSource.Manual,
        Dimensions = new Dimensions(heightMm, 135, thicknessMm),
        SpineColor = Rgb.ParseHex(color),
        GenreId = genreId,
        AddedAt = DateTimeOffset.UnixEpoch,
    };

    [Fact]
    public void Spread_Alignments_PositionShortRunsAsRequested()
    {
        var left = ShelfLayout.Spread(SizedBooks(10), Spec, ShelfAlignment.Left);
        var right = ShelfLayout.Spread(SizedBooks(10), Spec, ShelfAlignment.Right);
        var center = ShelfLayout.Spread(SizedBooks(10), Spec, ShelfAlignment.Center);

        foreach (var shelf in left.GroupBy(p => p.Shelf))
        {
            Assert.Equal(0, shelf.Min(p => p.XMm), 6);
        }

        foreach (var shelf in right.GroupBy(p => p.Shelf))
        {
            Assert.Equal(Spec.InnerWidthMm, shelf.Max(p => p.XMm + p.ShelfThicknessMm), 6);
        }

        foreach (var shelf in center.GroupBy(p => p.Shelf))
        {
            var leftGap = shelf.Min(p => p.XMm);
            var rightGap = Spec.InnerWidthMm - shelf.Max(p => p.XMm + p.ShelfThicknessMm);
            Assert.Equal(leftGap, rightGap, 6);
            Assert.True(leftGap > 100);
        }
    }

    [Fact]
    public void Spread_NearlyFullShelf_StaysLeftAlignedInAllModes()
    {
        // 30 * 25 mm + 29 * 1.5 mm = 793.5 mm >= 0.8 * 900 (720 mm)
        var books = SizedBooks(30).ToList();
        var smallSpec = Spec with { ShelfCount = 1 };

        foreach (var alignment in Enum.GetValues<ShelfAlignment>())
        {
            var placements = ShelfLayout.Spread(books, smallSpec, alignment);
            Assert.Equal(0, placements.Min(p => p.XMm), 6);
        }
    }

    [Fact]
    public void Arrange_AppliesAlignmentToManualShelves()
    {
        var slots = new Dictionary<long, ShelfSlot> { [1] = new(0, 0), [2] = new(1, 0) };

        var centered = ShelfLayout.Arrange(SizedBooks(2, 40), slots, Spec, ShelfAlignment.Center);

        Assert.All(centered, p => Assert.Equal((Spec.InnerWidthMm - 40) / 2.0, p.XMm, 6));
    }

    [Fact]
    public void ComputeLibrary_TopDownFillMode_PacksTopShelfFirstAndAligns()
    {
        var genre = new Genre(1, "Classics", 0, [], false);
        var books = Enumerable.Range(1, 5).Select(i => MakeBook(i, 1, $"Book {i}", "Author", "#7A1F1F")).ToList();
        var options = ShelfLayoutOptions.Default with
        {
            FillMode = ShelfFillMode.TopDown,
            Alignment = ShelfAlignment.Right,
        };

        var section = ShelfLayout.ComputeLibrary(books, [genre], Spec, options).Single();

        Assert.All(section.Placements, p => Assert.Equal(0, p.Shelf));
        Assert.Equal(Spec.InnerWidthMm, section.Placements.Max(p => p.XMm + p.ShelfThicknessMm), 6);
    }

    [Fact]
    public void ComputeLibrary_SortByAuthor_FoldsCyrillicPutsEmptyLastAndReversesDescending()
    {
        var genre = new Genre(1, "Класика", 0, [], false);
        var books = new[]
        {
            MakeBook(1, 1, "Без автор", "   ", "#111111"),
            MakeBook(2, 1, "Тютюн", "димитър димов", "#222222"),
            MakeBook(3, 1, "Под игото", "ИВАН ВАЗОВ", "#333333"),
            MakeBook(4, 1, "Немили-недраги", "Иван Вазов", "#444444"),
        };

        var asc = ShelfLayout.ComputeLibrary(books, [genre], Spec, ShelfLayoutOptions.Default with
        {
            FillMode = ShelfFillMode.TopDown,
            SortOrder = ShelfSortOrder.Author,
            SortDirection = SortDirection.Ascending,
        }).Single();

        // д (димитър димов) < и (иван вазов: немили-недраги < под игото) < empty author
        Assert.Equal([2L, 4L, 3L, 1L], asc.Placements.Select(p => p.BookId));

        var desc = ShelfLayout.ComputeLibrary(books, [genre], Spec, ShelfLayoutOptions.Default with
        {
            FillMode = ShelfFillMode.TopDown,
            SortOrder = ShelfSortOrder.Author,
            SortDirection = SortDirection.Descending,
        }).Single();

        Assert.Equal([1L, 3L, 4L, 2L], desc.Placements.Select(p => p.BookId));
    }

    [Fact]
    public void ComputeLibrary_SortByTitle_FoldsCyrillicAndLatinAndReversesDescending()
    {
        var genre = new Genre(1, "Поезия", 0, [], false);
        var books = new[]
        {
            MakeBook(1, 1, "Яворов", "A", "#111111"),
            MakeBook(2, 1, "азбука", "A", "#222222"),
            MakeBook(3, 1, "Ábsalom", "A", "#333333"),
            MakeBook(4, 1, "Beta", "A", "#444444"),
            MakeBook(5, 1, "Азбука", "A", "#555555"),
        };

        var asc = ShelfLayout.ComputeLibrary(books, [genre], Spec, ShelfLayoutOptions.Default with
        {
            FillMode = ShelfFillMode.TopDown,
            SortOrder = ShelfSortOrder.Title,
            SortDirection = SortDirection.Ascending,
        }).Single();

        // Folded ordinal: "absalom" (3), "beta" (4), "азбука" (2 then 5 by Id), "яворов" (1)
        Assert.Equal([3L, 4L, 2L, 5L, 1L], asc.Placements.Select(p => p.BookId));

        var desc = ShelfLayout.ComputeLibrary(books, [genre], Spec, ShelfLayoutOptions.Default with
        {
            FillMode = ShelfFillMode.TopDown,
            SortOrder = ShelfSortOrder.Title,
            SortDirection = SortDirection.Descending,
        }).Single();

        Assert.Equal([1L, 5L, 2L, 4L, 3L], desc.Placements.Select(p => p.BookId));
    }

    [Fact]
    public void ComputeLibrary_SortByHeight_TieBreaksByThicknessThenIdAndReversesDescending()
    {
        var genre = new Genre(1, "Other", 0, [], true);
        var books = new[]
        {
            MakeBook(1, 1, "Tall", "A", "#111111", heightMm: 240, thicknessMm: 20),
            MakeBook(2, 1, "MidThick", "A", "#222222", heightMm: 200, thicknessMm: 35),
            MakeBook(3, 1, "MidThinB", "A", "#333333", heightMm: 200, thicknessMm: 18),
            MakeBook(4, 1, "MidThinA", "A", "#444444", heightMm: 200, thicknessMm: 18),
            MakeBook(5, 1, "Short", "A", "#555555", heightMm: 170, thicknessMm: 25),
        };

        var asc = ShelfLayout.ComputeLibrary(books, [genre], Spec, ShelfLayoutOptions.Default with
        {
            FillMode = ShelfFillMode.TopDown,
            SortOrder = ShelfSortOrder.Height,
            SortDirection = SortDirection.Ascending,
        }).Single();

        Assert.Equal([5L, 3L, 4L, 2L, 1L], asc.Placements.Select(p => p.BookId));

        var desc = ShelfLayout.ComputeLibrary(books, [genre], Spec, ShelfLayoutOptions.Default with
        {
            FillMode = ShelfFillMode.TopDown,
            SortOrder = ShelfSortOrder.Height,
            SortDirection = SortDirection.Descending,
        }).Single();

        Assert.Equal([1L, 2L, 4L, 3L, 5L], desc.Placements.Select(p => p.BookId));
    }

    [Fact]
    public void ComputeLibrary_RainbowDescending_ReversesRainbowOrder()
    {
        var genre = new Genre(1, "Fantasy", 0, [], false);
        var books = new[]
        {
            MakeBook(1, 1, "Blue", "A", "#0040FF"),
            MakeBook(2, 1, "Red", "A", "#D01010"),
            MakeBook(3, 1, "Green", "A", "#10A010"),
        };

        var asc = ShelfLayout.ComputeLibrary(books, [genre], Spec, ShelfLayoutOptions.Default with
        {
            FillMode = ShelfFillMode.TopDown,
            SortOrder = ShelfSortOrder.Rainbow,
            SortDirection = SortDirection.Ascending,
        }).Single();

        var desc = ShelfLayout.ComputeLibrary(books, [genre], Spec, ShelfLayoutOptions.Default with
        {
            FillMode = ShelfFillMode.TopDown,
            SortOrder = ShelfSortOrder.Rainbow,
            SortDirection = SortDirection.Descending,
        }).Single();

        Assert.Equal(asc.Placements.Select(p => p.BookId).Reverse(), desc.Placements.Select(p => p.BookId));
    }

    [Fact]
    public void ComputeLibrary_ResolvesBookcaseStyleAndDecorationCategories()
    {
        var genres = new[]
        {
            new Genre(1, "Фентъзи", 0, [], false),
            new Genre(2, "Поезия", 1, [], false) { Style = BookcaseStyle.DarkStudy },
            new Genre(3, "Other", 2, [], true),
        };
        var books = new[]
        {
            MakeBook(1, 1, "A", "Author", "#AA2222"),
            MakeBook(2, 2, "B", "Author", "#22AA22"),
            MakeBook(3, 3, "C", "Author", "#2222AA"),
        };

        var autoSections = ShelfLayout.ComputeLibrary(books, genres, Spec, ShelfLayoutOptions.Default with
        {
            ShowDecorations = true,
            DecorationCategories = DecorationCategories.Bookends,
        });

        Assert.Equal(BookcaseStyle.Gothic, autoSections[0].ResolvedStyle);
        Assert.Equal(BookcaseStyle.DarkStudy, autoSections[1].ResolvedStyle);
        Assert.Equal(BookcaseStyle.ClassicOak, autoSections[2].ResolvedStyle);
        Assert.All(autoSections.SelectMany(s => s.Decorations), d => Assert.Equal(DecorationKind.Bookend, d.Kind));

        var overridden = ShelfLayout.ComputeLibrary(books, genres, Spec, ShelfLayoutOptions.Default with
        {
            GlobalBookcaseStyle = BookcaseStyle.SciFi,
            ShowDecorations = true,
            DecorationCategories = DecorationCategories.None,
        });

        Assert.All(overridden, s => Assert.Equal(BookcaseStyle.SciFi, s.ResolvedStyle));
        Assert.All(overridden, s => Assert.Empty(s.Decorations));
    }
}
