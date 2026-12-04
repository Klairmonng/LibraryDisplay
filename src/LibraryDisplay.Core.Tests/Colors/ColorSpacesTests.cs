using LibraryDisplay.Core.Colors;
using LibraryDisplay.Core.Domain;

namespace LibraryDisplay.Core.Tests.Colors;

public sealed class ColorSpacesTests
{
    [Fact]
    public void ToOklab_White_IsLightnessOneNoChroma()
    {
        var lab = ColorSpaces.ToOklab(new Rgb(255, 255, 255));

        Assert.Equal(1.0, lab.L, 3);
        Assert.Equal(0.0, lab.A, 3);
        Assert.Equal(0.0, lab.B, 3);
    }

    [Fact]
    public void ToOklab_Black_IsZero()
    {
        Assert.Equal(0.0, ColorSpaces.ToOklab(new Rgb(0, 0, 0)).L, 6);
    }

    [Fact]
    public void ToOklch_PureRed_MatchesReference()
    {
        // Reference: oklch(0.628 0.2577 29.23) for #FF0000.
        var lch = ColorSpaces.ToOklch(new Rgb(255, 0, 0));

        Assert.Equal(0.628, lch.L, 2);
        Assert.Equal(0.258, lch.C, 2);
        Assert.InRange(lch.H, 28.5, 30);
    }

    [Theory]
    [InlineData(0, 0, 0)]
    [InlineData(255, 255, 255)]
    [InlineData(15, 27, 61)]
    [InlineData(200, 120, 30)]
    [InlineData(1, 254, 128)]
    public void RoundTrip_RgbThroughOklch_IsLossless(int r, int g, int b)
    {
        var color = new Rgb((byte)r, (byte)g, (byte)b);

        var back = ColorSpaces.ToRgbGamutMapped(ColorSpaces.ToOklch(color));

        Assert.Equal(color, back);
    }

    [Fact]
    public void ToRgbGamutMapped_OutOfGamut_KeepsHueAndLightness()
    {
        var wanted = new Oklch(0.82, 0.4, 145);

        var rgb = ColorSpaces.ToRgbGamutMapped(wanted);

        var got = ColorSpaces.ToOklch(rgb);
        Assert.Equal(0.82, got.L, 2);
        Assert.InRange(got.H, 142, 148);
        Assert.True(got.C < 0.4);
    }
}
