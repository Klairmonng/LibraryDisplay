using Godot;

namespace LibraryDisplay.Game.Scene;

/// <summary>Small deterministic textures generated at start (no image assets needed for wood and cloth).</summary>
public static class ProceduralTextures
{
    /// <summary>Greyscale wood grain (≈ 0.7–1.0, gentle), grain along u. Tiles horizontally and vertically.</summary>
    public static ImageTexture WoodGrain(int width = 512, int height = 256)
    {
        using var image = Image.CreateEmpty(width, height, false, Image.Format.Rgb8);
        for (var y = 0; y < height; y++)
        {
            var v = (float)y / height;
            for (var x = 0; x < width; x++)
            {
                var u = (float)x / width;

                // Rings: stretched sine bands along u, warped by low-frequency noise.
                var warp = (Noise(u * 3, v * 2, 7, 3, 2) * 0.9f) + (Noise(u * 9, v * 5, 11, 9, 5) * 0.25f);
                var rings = Mathf.Sin((v * 18f + warp * 1.6f) * Mathf.Pi);
                var ringShade = Mathf.Pow(Mathf.Abs(rings), 0.6f);
                var fibre = Noise(u * 64, v * 3, 3, 64, 3) * 0.07f;
                var pores = Noise(u * 128, v * 64, 5, 128, 64) > 0.86f ? -0.04f : 0f;
                var value = 0.8f + (ringShade * 0.13f) + fibre + pores;
                value = Mathf.Clamp(value, 0.7f, 1f);
                image.SetPixel(x, y, new Color(value, value, value));
            }
        }

        image.GenerateMipmaps();
        return ImageTexture.CreateFromImage(image);
    }

    /// <summary>Fine near-white noise (≈ 0.88–1.0): cloth/paper tooth when multiplied with a colour.</summary>
    public static ImageTexture ClothNoise(int size = 128)
    {
        using var image = Image.CreateEmpty(size, size, false, Image.Format.Rgb8);
        for (var y = 0; y < size; y++)
        {
            for (var x = 0; x < size; x++)
            {
                // Woven feel: faint horizontal and vertical threads plus speckle.
                var thread = ((x % 2 == 0) ? 0.015f : 0f) + ((y % 2 == 0) ? 0.015f : 0f);
                var speckle = Hash01(x, y, 17) * 0.06f;
                var mottling = Noise(x / 32f, y / 32f, 23, size / 32, size / 32) * 0.04f;
                var value = 1f - thread - speckle - mottling;
                image.SetPixel(x, y, new Color(value, value, value));
            }
        }

        image.GenerateMipmaps();
        return ImageTexture.CreateFromImage(image);
    }

    /// <summary>Soft rectangular shadow: alpha 1 in the middle fading to 0 at the edges (contact shadow under furniture).</summary>
    public static ImageTexture SoftShadow(int width = 128, int height = 64, float fade = 0.32f)
    {
        using var image = Image.CreateEmpty(width, height, false, Image.Format.La8);
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var ex = Edge((x + 0.5f) / width, fade);
                var ey = Edge((y + 0.5f) / height, fade * 2);
                image.SetPixel(x, y, new Color(0, 0, 0, ex * ey));
            }
        }

        return ImageTexture.CreateFromImage(image);
    }

    private static float Edge(float t, float fade)
    {
        var d = Mathf.Min(t, 1 - t) / fade;
        var s = Mathf.Clamp(d, 0f, 1f);
        return s * s * (3 - (2 * s));
    }

    /// <summary>Smooth value noise in 0..1 that repeats every <paramref name="periodX"/> × <paramref name="periodY"/> cells (so textures tile).</summary>
    private static float Noise(float x, float y, int seed, int periodX, int periodY)
    {
        var x0 = Mathf.FloorToInt(x);
        var y0 = Mathf.FloorToInt(y);
        var fx = x - x0;
        var fy = y - y0;
        var sx = fx * fx * (3 - (2 * fx));
        var sy = fy * fy * (3 - (2 * fy));
        var a = Hash01(Wrap(x0, periodX), Wrap(y0, periodY), seed);
        var b = Hash01(Wrap(x0 + 1, periodX), Wrap(y0, periodY), seed);
        var c = Hash01(Wrap(x0, periodX), Wrap(y0 + 1, periodY), seed);
        var d = Hash01(Wrap(x0 + 1, periodX), Wrap(y0 + 1, periodY), seed);
        return Mathf.Lerp(Mathf.Lerp(a, b, sx), Mathf.Lerp(c, d, sx), sy);
    }

    private static int Wrap(int value, int period) => ((value % period) + period) % period;

    private static float Hash01(int x, int y, int seed)
    {
        unchecked
        {
            var h = (uint)(((x & 1023) * 374761393) + ((y & 1023) * 668265263) + (seed * 2147483647));
            h = (h ^ (h >> 13)) * 1274126177u;
            h ^= h >> 16;
            return (h & 0xFFFFFF) / (float)0xFFFFFF;
        }
    }
}
