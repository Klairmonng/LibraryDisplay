using LibraryDisplay.Core.Colors;
using LibraryDisplay.Core.Demo;
using LibraryDisplay.Core.Domain;
using LibraryDisplay.Core.Layout;
using LibraryDisplay.Core.Search;
using LibraryDisplay.Core.Storage;
using LibraryDisplay.Core.Tests.Storage;

namespace LibraryDisplay.Core.Tests.Demo;

public sealed class DemoLibraryTests : DatabaseTestBase
{
    [Fact]
    public void SeedIfEmpty_NewLibrary_InsertsAboutSixtyMixedBooks()
    {
        var inserted = DemoLibrary.SeedIfEmpty(Database);

        var all = Books.GetAll();
        Assert.Equal(inserted, all.Count);
        Assert.InRange(all.Count, 55, 70);
        Assert.All(BookFormats.All, f => Assert.Contains(all, b => b.Format == f));
        Assert.Contains(all, b => b.Language == "bg" && Transliterator.ContainsCyrillic(b.Title));
        Assert.Contains(all, b => b.Language == "en");
        Assert.DoesNotContain(all, b => b.GenreId == Genres.GetOther().Id);
    }

    [Fact]
    public void SeedIfEmpty_ExistingBooks_DoesNothing()
    {
        Books.Insert(NewBook());

        Assert.Equal(0, DemoLibrary.SeedIfEmpty(Database));
        Assert.Single(Books.GetAll());
    }

    [Fact]
    public void SeedIfEmpty_ExtraCopies_GrowFantasyIntoSeveralUnits()
    {
        DemoLibrary.SeedIfEmpty(Database, extraFantasyCopies: 20);

        var sections = ShelfLayout.ComputeLibrary(Books.GetAll(), Genres.GetAll(), BookcaseUnitSpec.Default);

        Assert.True(sections.Single(s => s.Genre.Name == "Fantasy").UnitCount >= 2);
    }

    [Fact]
    public void SeedIfEmpty_EveryNonOtherDefaultGenreButFewIsUsed()
    {
        DemoLibrary.SeedIfEmpty(Database);

        var sections = ShelfLayout.ComputeLibrary(Books.GetAll(), Genres.GetAll(), BookcaseUnitSpec.Default);

        Assert.InRange(sections.Count, 12, DefaultGenres.All.Count - 1);
    }
}

public sealed class TextContrastTests
{
    [Theory]
    [InlineData("#FFFFFF", false)]
    [InlineData("#FAFAFA", false)]
    [InlineData("#F4C430", false)] // saffron: dark text
    [InlineData("#87CEEB", false)] // sky blue: dark text
    [InlineData("#000000", true)]
    [InlineData("#1F4E79", true)]
    [InlineData("#7A1F1F", true)]
    [InlineData("#2F5D3A", true)]
    public void TextColorFor_Background_PicksReadableText(string hex, bool expectWhite)
    {
        var text = TextContrast.TextColorFor(Rgb.ParseHex(hex));

        Assert.Equal(expectWhite ? TextContrast.White : TextContrast.Black, text);
    }
}
