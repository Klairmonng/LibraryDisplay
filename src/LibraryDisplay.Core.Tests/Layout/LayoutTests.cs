using LibraryDisplay.Core.Domain;
using LibraryDisplay.Core.Layout;

namespace LibraryDisplay.Core.Tests.Layout;

public sealed class BookGeometryTests
{
    [Theory]
    [InlineData(BookFormat.Hardcover, 400, 26.0)]     // 400 × 0.05 + 6
    [InlineData(BookFormat.Paperback, 400, 23.0)]     // 400 × 0.055 + 1
    [InlineData(BookFormat.MassMarket, 400, 24.6)]    // 400 × 0.06 + 0.6
    [InlineData(BookFormat.Paperback, null, 18.6)]    // unknown → 320
    [InlineData(BookFormat.Paperback, 20, 6.0)]       // clamped up
    [InlineData(BookFormat.Hardcover, 3000, 80.0)]    // clamped down
    [InlineData(BookFormat.Ebook, 900, 8.0)]
    [InlineData(BookFormat.Audiobook, 900, 10.0)]
    public void ThicknessFor_FormatAndPages_FollowsSpec(BookFormat format, int? pages, double expected)
    {
        Assert.Equal(expected, BookGeometry.ThicknessFor(format, pages), 3);
    }

    [Theory]
    [InlineData(BookFormat.Hardcover, 235, 155)]
    [InlineData(BookFormat.Paperback, 215, 135)]
    [InlineData(BookFormat.MassMarket, 175, 108)]
    [InlineData(BookFormat.Ebook, 175, 115)]
    [InlineData(BookFormat.Audiobook, 125, 142)]
    public void DefaultSize_Format_MatchesSpecTable(BookFormat format, double h, double w)
    {
        var size = BookGeometry.DefaultSize(format);

        Assert.Equal(h, size.HeightMm);
        Assert.Equal(w, size.WidthMm);
    }

    [Fact]
    public void SizeOf_ApiDimensions_OverrideDefaultsForPaper()
    {
        var size = BookGeometry.SizeOf(BookFormat.Paperback, 200, new Dimensions(198, 129, 95));

        Assert.Equal(new BookSize(198, 129, 80), size);
    }

    [Fact]
    public void SizeOf_PartialDimensions_FillFromDefaults()
    {
        var size = BookGeometry.SizeOf(BookFormat.Hardcover, 100, new Dimensions(240, null, null));

        Assert.Equal(new BookSize(240, 155, 11), size);
    }

    [Fact]
    public void SizeOf_Ebook_IgnoresPrintDimensions()
    {
        Assert.Equal(BookGeometry.DefaultSize(BookFormat.Ebook), BookGeometry.SizeOf(BookFormat.Ebook, 500, new Dimensions(240, 160, 40)));
    }

    [Fact]
    public void Estimate_FormatAndPages_ReturnsEstimatedDimensions()
    {
        var dims = BookGeometry.Estimate(BookFormat.Hardcover, 400);

        Assert.Equal(235, dims.HeightMm);
        Assert.Equal(155, dims.WidthMm);
        Assert.Equal(26.0, dims.ThicknessMm!.Value, 3);
    }
}

public sealed class ShelfLayoutTests
{
    private static readonly BookcaseUnitSpec Small = BookcaseUnitSpec.Default with { InnerWidthMm = 100, ShelfCount = 2 };

    private static IEnumerable<(long, BookSize)> Books(params double[] thicknesses) =>
        thicknesses.Select((t, i) => ((long)(i + 1), new BookSize(200, 130, t)));

    [Fact]
    public void Compute_FewBooks_PackLeftToRightWithGap()
    {
        var p = ShelfLayout.Compute(Books(20, 30), Small);

        Assert.Equal(0, p[0].XMm);
        Assert.Equal(21.5, p[1].XMm);
        Assert.All(p, b => Assert.Equal((0, 0), (b.UnitIndex, b.Shelf)));
    }

    [Fact]
    public void Compute_ExactFit_StaysOnShelf()
    {
        // 48.5 + 1.5 + 50 = 100
        var p = ShelfLayout.Compute(Books(48.5, 50), Small);

        Assert.Equal(0, p[1].Shelf);
    }

    [Fact]
    public void Compute_Overflow_StartsNextShelfThenNextUnit()
    {
        var p = ShelfLayout.Compute(Books(60, 60, 60, 60), Small);

        Assert.Equal((0, 0, 0.0), (p[0].UnitIndex, p[0].Shelf, p[0].XMm));
        Assert.Equal((0, 1, 0.0), (p[1].UnitIndex, p[1].Shelf, p[1].XMm));
        Assert.Equal((1, 0, 0.0), (p[2].UnitIndex, p[2].Shelf, p[2].XMm));
        Assert.Equal((1, 1, 0.0), (p[3].UnitIndex, p[3].Shelf, p[3].XMm));
    }

    [Fact]
    public void Compute_TooTallBook_IsScaledToClearHeight()
    {
        var p = ShelfLayout.Compute([(1L, new BookSize(400, 250, 40))], BookcaseUnitSpec.Default);

        Assert.Equal(0.75, p[0].Scale, 6);
        Assert.Equal(30, p[0].ShelfThicknessMm, 6);
    }

    [Fact]
    public void Compute_SameInput_IsDeterministic()
    {
        var input = Books(10, 25, 33, 8, 70, 12, 44).ToList();

        Assert.Equal(ShelfLayout.Compute(input, Small), ShelfLayout.Compute(input, Small));
    }

    [Fact]
    public void Compute_DefaultUnit_HoldsAboutFortyPaperbacksPerShelf()
    {
        var p = ShelfLayout.Compute(Enumerable.Range(1, 41).Select(i => ((long)i, new BookSize(215, 135, 20.6))), BookcaseUnitSpec.Default);

        Assert.Equal(0, p[^2].Shelf);
        Assert.Equal(1, p[^1].Shelf);
    }

    [Fact]
    public void ComputeLibrary_HidesEmptyGenresAndSortsByRainbow()
    {
        var genres = new[]
        {
            new Genre(1, "Fantasy", 0, [], false),
            new Genre(2, "Horror", 1, [], false),
            new Genre(3, "Other", 2, [], true),
        };
        var books = new[]
        {
            Book(10, 1, "#0040FF"),
            Book(11, 1, "#D01010"),
            Book(12, 3, "#808080"),
        };

        var sections = ShelfLayout.ComputeLibrary(books, genres, BookcaseUnitSpec.Default);

        Assert.Equal(["Fantasy", "Other"], sections.Select(s => s.Genre.Name));
        Assert.Equal([11L, 10L], sections[0].Placements.Select(p => p.BookId));
        Assert.Equal(1, sections[0].UnitCount);
    }

    [Fact]
    public void ComputeLibrary_BigGenre_GrowsIntoMoreUnits()
    {
        var genres = new[] { new Genre(1, "Classics", 0, [], false), new Genre(2, "Other", 1, [], true) };
        var books = Enumerable.Range(1, 300).Select(i => Book(i, 1, "#7A1F1F") with { PageCount = 500 });

        var sections = ShelfLayout.ComputeLibrary(books, genres, BookcaseUnitSpec.Default);

        Assert.Equal(2, sections[0].UnitCount);
    }

    [Fact]
    public void FrontCoverFacingOpenSpace_LeftAlignedShelf_ReturnsRightmostBook()
    {
        var spec = BookcaseUnitSpec.Default;
        var books = new[]
        {
            new BookPlacement(1, 0, 0, 0, new BookSize(200, 130, 20), 1),
            new BookPlacement(2, 0, 0, 21.5, new BookSize(200, 130, 20), 1),
        };

        var exposed = ShelfLayout.FrontCoverFacingOpenSpace(books, spec);

        Assert.Equal(2, exposed?.BookId);
    }

    [Fact]
    public void FrontCoverFacingOpenSpace_RightAlignedShelf_ReturnsNull()
    {
        var spec = BookcaseUnitSpec.Default;
        var books = new[]
        {
            new BookPlacement(1, 0, 1, spec.InnerWidthMm - 41.5, new BookSize(200, 130, 20), 1),
            new BookPlacement(2, 0, 1, spec.InnerWidthMm - 20, new BookSize(200, 130, 20), 1),
        };

        Assert.Null(ShelfLayout.FrontCoverFacingOpenSpace(books, spec));
    }

    [Fact]
    public void FrontCoverFacingOpenSpace_FullShelf_ReturnsNull()
    {
        var spec = BookcaseUnitSpec.Default;
        var books = new[]
        {
            new BookPlacement(1, 0, 0, spec.InnerWidthMm - 25, new BookSize(200, 130, 20), 1), // 5 mm left < 10 mm
        };

        Assert.Null(ShelfLayout.FrontCoverFacingOpenSpace(books, spec));
    }

    [Fact]
    public void FrontCoverFacingOpenSpace_ExactThresholdGap_ReturnsRightmostBook()
    {
        var spec = BookcaseUnitSpec.Default;
        var books = new[]
        {
            new BookPlacement(1, 0, 0, spec.InnerWidthMm - 20 - ShelfLayout.ExposedCoverGapMm, new BookSize(200, 130, 20), 1),
        };

        Assert.Equal(1, ShelfLayout.FrontCoverFacingOpenSpace(books, spec)?.BookId);
    }

    [Fact]
    public void FrontCoverFacingOpenSpace_EmptyShelf_ReturnsNull()
    {
        Assert.Null(ShelfLayout.FrontCoverFacingOpenSpace([], BookcaseUnitSpec.Default));
    }

    [Fact]
    public void FrontCoverFacingOpenSpace_SpreadLayout_ExposedOnEvenShelvesOnly()
    {
        var spec = BookcaseUnitSpec.Default;
        var placements = ShelfLayout.Spread(Books(25, 25, 25, 25, 25, 25), spec);

        foreach (var group in placements.GroupBy(p => p.Shelf))
        {
            var exposed = ShelfLayout.FrontCoverFacingOpenSpace(group, spec);
            if (group.Key % 2 == 0)
            {
                Assert.Equal(group.MaxBy(p => p.XMm)!.BookId, exposed?.BookId);
            }
            else
            {
                Assert.Null(exposed);
            }
        }
    }

    [Fact]
    public void FrontCoverFacingOpenSpace_ScaledTallBook_UsesShelfThickness()
    {
        var spec = BookcaseUnitSpec.Default;
        // 40 mm raw thickness scaled to 0.75 = 30 mm on shelf → 15 mm open to the right (>= 10 mm), whereas raw would leave 5 mm.
        var book = new BookPlacement(1, 0, 0, spec.InnerWidthMm - 45, new BookSize(400, 250, 40), 0.75);

        Assert.Equal(1, ShelfLayout.FrontCoverFacingOpenSpace([book], spec)?.BookId);
    }

    [Fact]
    public void SectionGenreIdOf_OwnedVsToBeRead_ReturnsRealOrVirtualId()
    {
        var owned = Book(1, 5, "#AA0000");
        var tbr = Book(2, 5, "#00AA00") with { ReadingStatus = ReadingStatus.ToBeRead };

        Assert.Equal(5, ShelfLayout.SectionGenreIdOf(owned));
        Assert.Equal(VirtualGenres.ToBeReadGenreId, ShelfLayout.SectionGenreIdOf(tbr));
    }

    [Fact]
    public void ComputeLibrary_WithToBeReadBooks_AppendsVirtualBookcaseAndPreservesRealGenre()
    {
        var fantasy = new Genre(1, "Fantasy", 0, ["fantasy"], false);
        var classics = new Genre(2, "Classics", 1, ["classics"], false);
        var books = new[]
        {
            Book(1, fantasy.Id, "#AA0000"),
            Book(2, classics.Id, "#00AA00") with { Title = "Железният светилник", ReadingStatus = ReadingStatus.ToBeRead },
            Book(3, fantasy.Id, "#0000AA") with { Title = "Dune", ReadingStatus = ReadingStatus.ToBeRead },
        };

        var sections = ShelfLayout.ComputeLibrary(books, [fantasy, classics], BookcaseUnitSpec.Default, decorate: true);

        Assert.Equal(2, sections.Count);
        Assert.Equal(fantasy.Id, sections[0].Genre.Id);
        Assert.Equal([1L], sections[0].Placements.Select(p => p.BookId));
        Assert.Equal(VirtualGenres.ToBeReadGenreId, sections[1].Genre.Id);
        Assert.Equal("To Be Read", sections[1].Genre.Name);
        Assert.Equal(2, sections[1].Placements.Count);
        Assert.NotEmpty(sections[1].Decorations);
        Assert.Equal(classics.Id, books[1].GenreId); // real genre preserved
    }

    [Fact]
    public void ComputeLibrary_NoToBeReadBooks_OmitsVirtualBookcase()
    {
        var fantasy = new Genre(1, "Fantasy", 0, ["fantasy"], false);
        var sections = ShelfLayout.ComputeLibrary([Book(1, fantasy.Id, "#AA0000")], [fantasy], BookcaseUnitSpec.Default);

        Assert.Single(sections);
        Assert.DoesNotContain(sections, s => s.Genre.Id == VirtualGenres.ToBeReadGenreId);
    }

    internal static Book Book(long id, long genreId, string color) => new()
    {
        Id = id,
        Title = "Книга " + id,
        Format = BookFormat.Paperback,
        Source = BookSource.Manual,
        SpineColor = Rgb.ParseHex(color),
        GenreId = genreId,
        AddedAt = DateTimeOffset.UnixEpoch,
    };
}

public sealed class ShelfAtTests
{
    [Fact]
    public void ShelfAt_HeightsInsideEachShelf_ReturnShelfTopFirst()
    {
        var spec = BookcaseUnitSpec.Default;
        for (var shelf = 0; shelf < spec.ShelfCount; shelf++)
        {
            Assert.Equal(shelf, spec.ShelfAt(spec.ShelfFloorMm(shelf) + 100));
        }
    }

    [Fact]
    public void ShelfAt_BoardPlinthOrCrown_ReturnsNull()
    {
        var spec = BookcaseUnitSpec.Default;

        Assert.Null(spec.ShelfAt(10));
        Assert.Null(spec.ShelfAt(spec.ShelfFloorMm(4) - 5));
        Assert.Null(spec.ShelfAt(spec.TotalHeightMm - 5));
    }
}

public sealed class CarouselModelTests
{
    private static CarouselModel Model()
    {
        var spec = BookcaseUnitSpec.Default;
        var sections = new[]
        {
            new GenreSection(new Genre(1, "A", 0, [], false), 1, []),
            new GenreSection(new Genre(2, "B", 1, [], false), 2, []),
            new GenreSection(new Genre(3, "C", 2, [], true), 1, []),
        };
        return new CarouselModel(sections, spec, genreGapMm: 100);
    }

    [Fact]
    public void Units_Positions_UseUnitWidthAndGenreGaps()
    {
        var model = Model();

        Assert.Equal(4, model.Count);
        Assert.Equal([0.0, 1050, 2000, 3050], model.Units.Select(u => u.CenterXMm));
        Assert.Equal([0, 0, 1, 0], model.Units.Select(u => u.UnitInGenre));
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(-470, 0)]
    [InlineData(1500, 1)]
    [InlineData(2470, 2)]
    public void UnitAt_InsideAUnit_ReturnsIt(double xMm, int expected)
    {
        Assert.Equal(expected, Model().UnitAt(xMm));
    }

    [Theory]
    [InlineData(-500)]
    [InlineData(500)]   // genre gap between A and B
    [InlineData(3600)]
    public void UnitAt_GapOrBeyondTheEnds_ReturnsNull(double xMm)
    {
        Assert.Null(Model().UnitAt(xMm));
    }

    [Fact]
    public void FirstUnitOf_Genre_ReturnsIndexOrNull()
    {
        var model = Model();

        Assert.Equal(1, model.FirstUnitOf(2));
        Assert.Null(model.FirstUnitOf(99));
    }

    [Theory]
    [InlineData(-500, 0)]
    [InlineData(520, 0)]
    [InlineData(530, 1)]
    [InlineData(2500, 2)]
    [InlineData(99999, 3)]
    public void NearestUnit_CameraX_PicksClosestCentre(double x, int expected)
    {
        Assert.Equal(expected, Model().NearestUnit(x));
    }

    [Fact]
    public void Clamp_OutOfRange_NoWrapAround()
    {
        var model = Model();

        Assert.Equal(0, model.Clamp(-1));
        Assert.Equal(3, model.Clamp(10));
    }

    [Fact]
    public void GapBefore_OnlyAtGenreStarts()
    {
        var model = Model();

        Assert.Equal([0.0, 100, 0, 100], Enumerable.Range(0, 4).Select(model.GapBefore));
    }
}
