using LibraryDisplay.Core.Domain;

namespace LibraryDisplay.Core.Colors;

/// <summary>Black or white text on a coloured spine/cover, whichever reads better (spec §3.5).</summary>
public static class TextContrast
{
    public static Rgb Black { get; } = new(0x1A, 0x1A, 0x1A);
    public static Rgb White { get; } = new(0xF7, 0xF4, 0xEC);

    /// <summary>WCAG contrast ratio decides; near-ties go to white (looks better on mid-tone cloth).</summary>
    public static Rgb TextColorFor(Rgb background)
    {
        var bg = RelativeLuminance(background);
        var withBlack = (bg + 0.05) / (RelativeLuminance(Black) + 0.05);
        var withWhite = (RelativeLuminance(White) + 0.05) / (bg + 0.05);
        return withBlack > withWhite * 1.15 ? Black : White;
    }

    public static double RelativeLuminance(Rgb color) =>
        (0.2126 * ColorSpaces.SrgbToLinear(color.R / 255.0))
        + (0.7152 * ColorSpaces.SrgbToLinear(color.G / 255.0))
        + (0.0722 * ColorSpaces.SrgbToLinear(color.B / 255.0));
}
