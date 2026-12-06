using LibraryDisplay.Core.Domain;

namespace LibraryDisplay.Core.Colors;

/// <summary>A colour in OKLab (L 0..1, a/b roughly −0.4..0.4).</summary>
public readonly record struct Oklab(double L, double A, double B);

/// <summary>A colour in OKLCH: lightness 0..1, chroma ≥ 0, hue in degrees 0..360.</summary>
public readonly record struct Oklch(double L, double C, double H);

/// <summary>sRGB ↔ OKLab ↔ OKLCH conversions (Björn Ottosson's OKLab, D65).</summary>
public static class ColorSpaces
{
    private const double GamutEpsilon = 1e-6;

    public static double SrgbToLinear(double channel) =>
        channel <= 0.04045 ? channel / 12.92 : Math.Pow((channel + 0.055) / 1.055, 2.4);

    public static double LinearToSrgb(double channel) =>
        channel <= 0.0031308 ? 12.92 * channel : (1.055 * Math.Pow(channel, 1 / 2.4)) - 0.055;

    public static Oklab ToOklab(Rgb color) =>
        LinearToOklab(SrgbToLinear(color.R / 255.0), SrgbToLinear(color.G / 255.0), SrgbToLinear(color.B / 255.0));

    /// <summary>OKLab from linear-light sRGB channels (0..1).</summary>
    public static Oklab LinearToOklab(double r, double g, double b)
    {
        var l = Math.Cbrt((0.4122214708 * r) + (0.5363325363 * g) + (0.0514459929 * b));
        var m = Math.Cbrt((0.2119034982 * r) + (0.6806995451 * g) + (0.1073969566 * b));
        var s = Math.Cbrt((0.0883024619 * r) + (0.2817188376 * g) + (0.6299787005 * b));

        return new Oklab(
            (0.2104542553 * l) + (0.7936177850 * m) - (0.0040720468 * s),
            (1.9779984951 * l) - (2.4285922050 * m) + (0.4505937099 * s),
            (0.0259040371 * l) + (0.7827717662 * m) - (0.8086757660 * s));
    }

    /// <summary>Linear-light sRGB channels (may be outside 0..1 when the colour is out of gamut).</summary>
    public static (double R, double G, double B) OklabToLinear(Oklab lab)
    {
        var l = lab.L + (0.3963377774 * lab.A) + (0.2158037573 * lab.B);
        var m = lab.L - (0.1055613458 * lab.A) - (0.0638541728 * lab.B);
        var s = lab.L - (0.0894841775 * lab.A) - (1.2914855480 * lab.B);
        l *= l * l;
        m *= m * m;
        s *= s * s;

        return (
            (4.0767416621 * l) - (3.3077115913 * m) + (0.2309699292 * s),
            (-1.2684380046 * l) + (2.6097574011 * m) - (0.3413193965 * s),
            (-0.0041960863 * l) - (0.7034186147 * m) + (1.7076147010 * s));
    }

    public static Oklch ToOklch(Oklab lab)
    {
        var c = Math.Sqrt((lab.A * lab.A) + (lab.B * lab.B));
        var h = Math.Atan2(lab.B, lab.A) * 180 / Math.PI;
        if (h < 0)
        {
            h += 360;
        }

        return new Oklch(lab.L, c, h);
    }

    public static Oklch ToOklch(Rgb color) => ToOklch(ToOklab(color));

    public static Oklab ToOklab(Oklch lch)
    {
        var radians = lch.H * Math.PI / 180;
        return new Oklab(lch.L, lch.C * Math.Cos(radians), lch.C * Math.Sin(radians));
    }

    public static bool IsInGamut(Oklab lab)
    {
        var (r, g, b) = OklabToLinear(lab);
        return InUnit(r) && InUnit(g) && InUnit(b);

        static bool InUnit(double v) => v is >= -GamutEpsilon and <= 1 + GamutEpsilon;
    }

    /// <summary>Converts to sRGB, clamping each channel (use <see cref="ToRgbGamutMapped"/> to keep the hue).</summary>
    public static Rgb ToRgbClamped(Oklab lab)
    {
        var (r, g, b) = OklabToLinear(lab);
        return new Rgb(ToByte(r), ToByte(g), ToByte(b));
    }

    /// <summary>
    /// Converts to sRGB keeping lightness and hue: if the colour is out of gamut, chroma is reduced
    /// (binary search) until it fits.
    /// </summary>
    public static Rgb ToRgbGamutMapped(Oklch lch)
    {
        var lab = ToOklab(lch);
        if (IsInGamut(lab))
        {
            return ToRgbClamped(lab);
        }

        double low = 0, high = lch.C;
        for (var i = 0; i < 24; i++)
        {
            var mid = (low + high) / 2;
            if (IsInGamut(ToOklab(lch with { C = mid })))
            {
                low = mid;
            }
            else
            {
                high = mid;
            }
        }

        return ToRgbClamped(ToOklab(lch with { C = low }));
    }

    private static byte ToByte(double linear)
    {
        var srgb = LinearToSrgb(Math.Clamp(linear, 0, 1));
        return (byte)Math.Clamp(Math.Round(srgb * 255), 0, 255);
    }
}
