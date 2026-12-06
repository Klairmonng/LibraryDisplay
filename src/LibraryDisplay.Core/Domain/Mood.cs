using LibraryDisplay.Core.Colors;

namespace LibraryDisplay.Core.Domain;

/// <summary>Background moods (spec §3.9).</summary>
public enum MoodId
{
    Midnight,
    Dusk,
    Forest,
    Ember,
    Slate,
    Custom,
}

/// <summary>A resolved mood: background colour and the accent/glow colour.</summary>
public sealed record Mood(MoodId Id, string Name, Rgb Background, Rgb Accent);

public static class Moods
{
    public const MoodId DefaultId = MoodId.Midnight;

    /// <summary>Custom accent = custom colour's hue with this OKLCH lightness…</summary>
    public const double CustomAccentLightness = 0.82;

    /// <summary>…and chroma capped at this value.</summary>
    public const double CustomAccentMaxChroma = 0.12;

    public static IReadOnlyList<Mood> Presets { get; } =
    [
        new(MoodId.Midnight, "Midnight", Rgb.ParseHex("#0F1B3D"), Rgb.ParseHex("#8FB8FF")),
        new(MoodId.Dusk, "Dusk", Rgb.ParseHex("#2A1840"), Rgb.ParseHex("#D2A8FF")),
        new(MoodId.Forest, "Forest", Rgb.ParseHex("#10291E"), Rgb.ParseHex("#9FE0A8")),
        new(MoodId.Ember, "Ember", Rgb.ParseHex("#2E1A10"), Rgb.ParseHex("#FFC27A")),
        new(MoodId.Slate, "Slate", Rgb.ParseHex("#1C1F24"), Rgb.ParseHex("#E0E0E0")),
    ];

    /// <summary>Resolves a mood; <paramref name="customColor"/> is only used for <see cref="MoodId.Custom"/>.</summary>
    public static Mood Resolve(MoodId id, Rgb customColor)
    {
        if (id == MoodId.Custom)
        {
            return new Mood(MoodId.Custom, "Custom", customColor, CustomAccent(customColor));
        }

        foreach (var mood in Presets)
        {
            if (mood.Id == id)
            {
                return mood;
            }
        }

        throw new ArgumentOutOfRangeException(nameof(id), id, "Unknown mood");
    }

    /// <summary>Same hue in OKLCH with L = 0.82 and C = min(C, 0.12), mapped into the sRGB gamut.</summary>
    public static Rgb CustomAccent(Rgb background)
    {
        var lch = ColorSpaces.ToOklch(background);
        return ColorSpaces.ToRgbGamutMapped(
            new Oklch(CustomAccentLightness, Math.Min(lch.C, CustomAccentMaxChroma), lch.H));
    }
}
