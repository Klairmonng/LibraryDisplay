using LibraryDisplay.Core.Domain;
using LibraryDisplay.Core.Metadata;

namespace LibraryDisplay.Core.Tests.Metadata;

public sealed class IsbnParserTests
{
    [Theory]
    [InlineData("9780306406157", "9780306406157", "0306406152")]
    [InlineData("978-0-306-40615-7", "9780306406157", "0306406152")]
    [InlineData(" ISBN 978 0 306 40615 7 ", "9780306406157", "0306406152")]
    [InlineData("isbn-13: 978-954-09-0506-8", "9789540905068", "9540905060")]
    [InlineData("ISBN13: 9789540905068", "9789540905068", "9540905060")]
    [InlineData("0306406152", "9780306406157", "0306406152")]
    [InlineData("0-547-92822-x", "9780547928227", "054792822X")]
    [InlineData("ISBN-10: 080442957X", "9780804429573", "080442957X")]
    [InlineData("979-10-90636-07-1", "9791090636071", null)]
    public void TryParse_ValidIsbn_ReturnsBothForms(string text, string isbn13, string? isbn10)
    {
        Assert.True(IsbnParser.TryParse(text, out var isbn));
        Assert.Equal(isbn13, isbn.Isbn13);
        Assert.Equal(isbn10, isbn.Isbn10);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("9780306406158")] // wrong check digit
    [InlineData("0306406153")]
    [InlineData("1234567890123")] // not 978/979
    [InlineData("978030640615")] // 12 digits
    [InlineData("Под игото")]
    [InlineData("hobbit 9780306406157")]
    [InlineData("97803064X6157")]
    public void TryParse_NotAnIsbn_ReturnsFalse(string? text)
    {
        Assert.False(IsbnParser.TryParse(text, out _));
    }
}

public sealed class DimensionParserTests
{
    [Theory]
    [InlineData("21 x 14 x 2 centimeters", 210, 140, 20.0)]
    [InlineData("14 x 21 x 2 cm", 210, 140, 20.0)]
    [InlineData("21,5 x 13,5 x 3 см", 215, 135, 30.0)]
    [InlineData("8.5 x 5.5 x 1 inches", 215.9, 139.7, 25.4)]
    [InlineData("8 1/2 x 5 1/2 x 1 inches", 215.9, 139.7, 25.4)]
    [InlineData("235 x 155 x 30 mm", 235, 155, 30.0)]
    [InlineData("9.3 x 6.1 x 1.3 in", 236.2, 154.9, 33.0)]
    [InlineData("22.86 x 1.83 x 15.24 centimeters", 228.6, 152.4, 18.3)]
    [InlineData("1 x 4 x 6.5 inches", 165.1, 101.6, 25.4)]
    public void Parse_ThreeNumbers_HeightWidthThickness(string text, double h, double w, double t)
    {
        var d = DimensionParser.Parse(text);

        Assert.Equal(h, d.HeightMm!.Value, 1);
        Assert.Equal(w, d.WidthMm!.Value, 1);
        Assert.Equal(t, d.ThicknessMm!.Value, 1);
    }

    [Theory]
    [InlineData("24 cm.", 240)]
    [InlineData("24cm", 240)]
    [InlineData("20 см", 200)]
    public void Parse_SingleNumber_IsHeight(string text, double h)
    {
        var d = DimensionParser.Parse(text);

        Assert.Equal(h, d.HeightMm);
        Assert.Null(d.WidthMm);
        Assert.Null(d.ThicknessMm);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("unknown")]
    [InlineData("2 cm")] // too small for a book
    [InlineData("900 x 200 mm")] // too big
    public void Parse_UnusableText_ReturnsEmpty(string? text)
    {
        Assert.True(DimensionParser.Parse(text).IsEmpty);
    }

    [Theory]
    [InlineData("24.00 cm", 240)]
    [InlineData("9.5 inches", 241.3)]
    [InlineData("15 мм", 15)]
    [InlineData("3,2 cm", 32)]
    public void ParseLength_GoogleStyle_ReturnsMillimetres(string text, double mm)
    {
        Assert.Equal(mm, DimensionParser.ParseLength(text)!.Value, 1);
    }

    [Theory]
    [InlineData("xii, 310 p.", 310)]
    [InlineData("310 p. : ill.", 310)]
    [InlineData("456 с.", 456)]
    [InlineData("vii", null)]
    [InlineData(null, null)]
    public void ParsePageCount_Pagination_LargestNumber(string? text, int? pages)
    {
        Assert.Equal(pages, DimensionParser.ParsePageCount(text));
    }
}

public sealed class FormatNormalizerTests
{
    [Theory]
    [InlineData("Mass Market Paperback", BookFormat.MassMarket)]
    [InlineData("mass market paperback", BookFormat.MassMarket)]
    [InlineData("Hardcover", BookFormat.Hardcover)]
    [InlineData("  HARDBACK ", BookFormat.Hardcover)]
    [InlineData("Hard Cover", BookFormat.Hardcover)]
    [InlineData("Library Binding", BookFormat.Hardcover)]
    [InlineData("School & Library Binding", BookFormat.Hardcover)]
    [InlineData("Bonded Leather", BookFormat.Hardcover)]
    [InlineData("Gebundene Ausgabe", BookFormat.Hardcover)]
    [InlineData("Tapa dura", BookFormat.Hardcover)]
    [InlineData("Capa dura", BookFormat.Hardcover)]
    [InlineData("Твърда корица", BookFormat.Hardcover)]
    [InlineData("твърди корици", BookFormat.Hardcover)]
    [InlineData("Paperback", BookFormat.Paperback)]
    [InlineData("Trade Paperback", BookFormat.Paperback)]
    [InlineData("Softcover", BookFormat.Paperback)]
    [InlineData("Soft cover", BookFormat.Paperback)]
    [InlineData("Flexibound", BookFormat.Paperback)]
    [InlineData("Turtleback", BookFormat.Paperback)]
    [InlineData("Capa comum", BookFormat.Paperback)]
    [InlineData("Rústica", BookFormat.Paperback)]
    [InlineData("Rustica", BookFormat.Paperback)]
    [InlineData("Taschenbuch", BookFormat.Paperback)]
    [InlineData("Мека корица", BookFormat.Paperback)]
    [InlineData("меки корици", BookFormat.Paperback)]
    [InlineData("Kindle Edition", BookFormat.Ebook)]
    [InlineData("ebook", BookFormat.Ebook)]
    [InlineData("E-Book", BookFormat.Ebook)]
    [InlineData("EPUB", BookFormat.Ebook)]
    [InlineData("Electronic resource", BookFormat.Ebook)]
    [InlineData("[electronic resource]", BookFormat.Ebook)]
    [InlineData("PDF", BookFormat.Ebook)]
    [InlineData("Digital", BookFormat.Ebook)]
    [InlineData("Audio CD", BookFormat.Audiobook)]
    [InlineData("Audiobook", BookFormat.Audiobook)]
    [InlineData("Digital audio", BookFormat.Audiobook)]
    [InlineData("Audio Cassette", BookFormat.Audiobook)]
    [InlineData("MP3 CD", BookFormat.Audiobook)]
    [InlineData("cassette", BookFormat.Audiobook)]
    public void Normalize_KnownText_MapsToFormat(string text, BookFormat expected)
    {
        Assert.Equal(expected, FormatNormalizer.Normalize(text));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("Board book")]
    [InlineData("Unknown Binding")]
    [InlineData("Book")]
    public void Normalize_UnknownText_ReturnsNull(string? text)
    {
        Assert.Null(FormatNormalizer.Normalize(text));
    }

    [Fact]
    public void ForFormat_MixedEditions_ExactFirstThenUnknownOthersDropped()
    {
        string?[] editions = ["Paperback", null, "Hardcover", "", "Mass market paperback", "Hardback", "Board book"];

        var result = FormatNormalizer.ForFormat(editions, e => e, BookFormat.Hardcover);

        Assert.Equal(["Hardcover", "Hardback", null, "", "Board book"], result);
    }
}
