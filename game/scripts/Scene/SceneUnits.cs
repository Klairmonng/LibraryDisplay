using Godot;
using LibraryDisplay.Core.Domain;

namespace LibraryDisplay.Game.Scene;

/// <summary>Core uses millimetres and <see cref="Rgb"/>; the scene uses metres and Godot colours. Convert only here.</summary>
public static class SceneUnits
{
    public static float M(double millimetres) => (float)(millimetres / 1000.0);

    public static Color ToColor(this Rgb rgb, float alpha = 1f) => new(rgb.R / 255f, rgb.G / 255f, rgb.B / 255f, alpha);

    /// <summary>Stable small hash for cosmetic per-book variation (font style, tiny depth jitter).</summary>
    public static uint Hash(long id)
    {
        var x = (ulong)id * 0x9E3779B97F4A7C15UL;
        x ^= x >> 31;
        x *= 0xBF58476D1CE4E5B9UL;
        x ^= x >> 27;
        return (uint)x;
    }
}
