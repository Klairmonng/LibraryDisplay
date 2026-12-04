using LibraryDisplay.Core.Colors;
using LibraryDisplay.Core.Domain;

namespace LibraryDisplay.Core.Tests.Domain;

public sealed class RgbTests
{
    [Theory]
    [InlineData("#0F1B3D", 0x0F, 0x1B, 0x3D)]
    [InlineData("0f1b3d", 0x0F, 0x1B, 0x3D)]
    [InlineData("  #ffffff ", 255, 255, 255)]
    public void TryParseHex_ValidText_Parses(string text, int r, int g, int b)
    {
        Assert.True(Rgb.TryParseHex(text, out var color));
        Assert.Equal(new Rgb((byte)r, (byte)g, (byte)b), color);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("#12345")]
    [InlineData("#GGGGGG")]
    [InlineData("#1234567")]
    public void TryParseHex_InvalidText_ReturnsFalse(string? text)
    {
        Assert.False(Rgb.TryParseHex(text, out _));
    }

    [Fact]
    public void ToHex_AnyColor_IsUpperCaseWithHash()
    {
        Assert.Equal("#0AFF3C", new Rgb(0x0A, 0xFF, 0x3C).ToHex());
    }
}

public sealed class EnumMappingTests
{
    [Fact]
    public void BookFormat_DbValue_RoundTrips()
    {
        foreach (var format in BookFormats.All)
        {
            Assert.Equal(format, BookFormats.FromDbValue(format.ToDbValue()));
        }

        Assert.Equal("mass_market", BookFormat.MassMarket.ToDbValue());
        Assert.Equal("Kindle / eBook", BookFormat.Ebook.DisplayName());
    }

    [Fact]
    public void BookFormat_UnknownDbValue_Throws()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => BookFormats.FromDbValue("scroll"));
    }

    [Theory]
    [InlineData(BookSource.OpenLibrary, "openlibrary")]
    [InlineData(BookSource.GoogleBooks, "googlebooks")]
    [InlineData(BookSource.Manual, "manual")]
    public void BookSource_DbValue_RoundTrips(BookSource source, string db)
    {
        Assert.Equal(db, source.ToDbValue());
        Assert.Equal(source, BookSources.FromDbValue(db));
    }
}

public sealed class MoodTests
{
    [Fact]
    public void Resolve_Midnight_IsSpecDefault()
    {
        var mood = Moods.Resolve(MoodId.Midnight, Rgb.NeutralGrey);

        Assert.Equal("#0F1B3D", mood.Background.ToHex());
        Assert.Equal("#8FB8FF", mood.Accent.ToHex());
    }

    [Fact]
    public void Presets_CoverEveryNonCustomMood()
    {
        var ids = Moods.Presets.Select(m => m.Id).ToHashSet();
        foreach (var id in Enum.GetValues<MoodId>().Where(id => id != MoodId.Custom))
        {
            Assert.Contains(id, ids);
        }
    }

    [Theory]
    [InlineData("#7A1F1F")]
    [InlineData("#103060")]
    [InlineData("#00FF00")]
    [InlineData("#FF00FF")]
    public void CustomAccent_AnyColor_HasSameHueLightnessAndCappedChroma(string hex)
    {
        var background = Rgb.ParseHex(hex);

        var accent = Moods.Resolve(MoodId.Custom, background).Accent;

        var bg = ColorSpaces.ToOklch(background);
        var ac = ColorSpaces.ToOklch(accent);
        Assert.InRange(ac.L, 0.80, 0.84);
        Assert.True(ac.C <= Moods.CustomAccentMaxChroma + 0.01, $"chroma {ac.C}");
        Assert.InRange(HueDistance(bg.H, ac.H), 0, 6);
    }

    [Fact]
    public void CustomAccent_Grey_StaysNeutral()
    {
        var accent = Moods.CustomAccent(new Rgb(40, 40, 40));

        Assert.True(ColorSpaces.ToOklch(accent).C < 0.01);
    }

    private static double HueDistance(double a, double b)
    {
        var d = Math.Abs(a - b) % 360;
        return d > 180 ? 360 - d : d;
    }
}
