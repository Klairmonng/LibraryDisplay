using LibraryDisplay.Core.Colors;
using LibraryDisplay.Core.Domain;

namespace LibraryDisplay.Core.Tests.Colors;

/// <summary>Builds synthetic RGBA covers.</summary>
internal sealed class Canvas(int width, int height)
{
    public int Width { get; } = width;
    public int Height { get; } = height;
    public byte[] Pixels { get; } = new byte[width * height * 4];

    public Canvas Fill(Rgb color, int x0 = 0, int y0 = 0, int x1 = int.MaxValue, int y1 = int.MaxValue, byte alpha = 255)
    {
        for (var y = Math.Max(0, y0); y < Math.Min(Height, y1); y++)
        {
            for (var x = Math.Max(0, x0); x < Math.Min(Width, x1); x++)
            {
                var o = ((y * Width) + x) * 4;
                Pixels[o] = color.R;
                Pixels[o + 1] = color.G;
                Pixels[o + 2] = color.B;
                Pixels[o + 3] = alpha;
            }
        }

        return this;
    }

    public Rgb Extract() => SpineColorExtractor.Extract(Pixels, Width, Height);
}

public sealed class SpineColorExtractorTests
{
    private static readonly Rgb Red = new(180, 30, 30);
    private static readonly Rgb Navy = new(20, 30, 90);
    private static readonly Rgb Cream = new(240, 232, 210);
    private static readonly Rgb Grey = new(128, 128, 128);

    [Fact]
    public void Extract_SolidCover_ReturnsThatColour()
    {
        Assert.Equal(Navy, new Canvas(64, 96).Fill(Navy).Extract());
    }

    [Fact]
    public void Extract_DominantColour_Wins()
    {
        var canvas = new Canvas(64, 96).Fill(Cream).Fill(Red, 0, 0, 64, 70);

        Assert.Equal(Red, canvas.Extract());
    }

    [Fact]
    public void Extract_LeftStripCountsDouble_TipsAnEvenSplit()
    {
        // Navy covers the left 48 % of pixels, red 52 % and is more colourful: without the doubled strip red would win.
        var canvas = new Canvas(64, 96).Fill(Red).Fill(Navy, 0, 0, 31, 96);

        Assert.Equal(Navy, canvas.Extract());
    }

    [Fact]
    public void Extract_ChromaBreaksNearTies_TowardsColourfulCluster()
    {
        // Same pixel counts, no left-strip bias (both span the strip equally): colourful red beats grey.
        var canvas = new Canvas(64, 96).Fill(Grey).Fill(Red, 0, 0, 64, 48);

        Assert.Equal(Red, canvas.Extract());
    }

    [Fact]
    public void Extract_TransparentPixels_AreIgnored()
    {
        var canvas = new Canvas(64, 96).Fill(Red, alpha: 0).Fill(Navy, 0, 0, 64, 10);

        Assert.Equal(Navy, canvas.Extract());
    }

    [Fact]
    public void Extract_FullyTransparent_ReturnsNeutralGrey()
    {
        Assert.Equal(Rgb.NeutralGrey, new Canvas(8, 8).Extract());
    }

    [Fact]
    public void Extract_NoisyCover_IsDeterministic()
    {
        var canvas = new Canvas(64, 96);
        var random = new Random(1234);
        random.NextBytes(canvas.Pixels);
        for (var i = 3; i < canvas.Pixels.Length; i += 4)
        {
            canvas.Pixels[i] = 255;
        }

        Assert.Equal(canvas.Extract(), canvas.Extract());
    }

    [Fact]
    public void Extract_ShortBuffer_Throws()
    {
        Assert.Throws<ArgumentException>(() => SpineColorExtractor.Extract(new byte[10], 4, 4));
    }
}

public sealed class RainbowOrderTests
{
    [Fact]
    public void Sort_Colours_FollowRainbowThenNeutralsLightToDark()
    {
        string[] input = ["#000000", "#8000FF", "#00A000", "#FF8000", "#FFFFFF", "#0040FF", "#FFE000", "#D01010", "#808080", "#FF60B0"];

        var sorted = RainbowOrder.Sort(input.Select(Rgb.ParseHex), c => c).Select(c => c.ToHex()).ToList();

        Assert.Equal(
            ["#D01010", "#FF8000", "#FFE000", "#00A000", "#0040FF", "#8000FF", "#FF60B0", "#FFFFFF", "#808080", "#000000"],
            sorted);
    }

    [Fact]
    public void Sort_SameHue_LighterFirst()
    {
        var dark = new Rgb(100, 0, 0);
        var light = new Rgb(255, 60, 60);

        Assert.Equal([light, dark], RainbowOrder.Sort([dark, light], c => c));
    }

    [Fact]
    public void Sort_EqualColours_KeepInputOrder()
    {
        var books = new[] { ("a", Rgb.NeutralGrey), ("b", Rgb.NeutralGrey), ("c", Rgb.NeutralGrey) };

        Assert.Equal(["a", "b", "c"], RainbowOrder.Sort(books, b => b.Item2).Select(b => b.Item1));
    }

    [Theory]
    [InlineData("#808080", true)]
    [InlineData("#F0E8D2", true)] // cream is near-neutral
    [InlineData("#B41E1E", false)]
    public void IsNeutral_Colour_ByChroma(string hex, bool neutral)
    {
        Assert.Equal(neutral, RainbowOrder.IsNeutral(Rgb.ParseHex(hex)));
    }
}
