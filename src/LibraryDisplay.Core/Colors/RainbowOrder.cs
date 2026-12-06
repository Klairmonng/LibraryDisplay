using LibraryDisplay.Core.Domain;

namespace LibraryDisplay.Core.Colors;

/// <summary>
/// Shelf order by spine colour (spec §3.3): colours first by OKLCH hue starting at red
/// (red → orange → yellow → green → blue → purple → pink), ties lighter first; then neutrals (chroma &lt; 0.04)
/// light → dark. Stable: equal keys keep the input order.
/// </summary>
public static class RainbowOrder
{
    public const double NeutralChroma = 0.04;

    /// <summary>Hue where the rainbow starts; just below pure red (≈ 29°) so crimson comes first and pink last.</summary>
    public const double StartHue = 15;

    public static IReadOnlyList<T> Sort<T>(IEnumerable<T> items, Func<T, Rgb> colorOf)
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(colorOf);
        return items
            .Select((item, index) => (Item: item, Index: index, Key: KeyOf(colorOf(item))))
            .OrderBy(x => x.Key.Group)
            .ThenBy(x => x.Key.Primary)
            .ThenByDescending(x => x.Key.Lightness)
            .ThenBy(x => x.Index)
            .Select(x => x.Item)
            .ToList();
    }

    public static bool IsNeutral(Rgb color) => ColorSpaces.ToOklch(color).C < NeutralChroma;

    private static (int Group, double Primary, double Lightness) KeyOf(Rgb color)
    {
        var lch = ColorSpaces.ToOklch(color);
        if (lch.C < NeutralChroma)
        {
            return (1, -lch.L, lch.L); // neutrals: lightest first
        }

        var hue = (lch.H - StartHue + 360) % 360;
        return (0, hue, lch.L);
    }
}
