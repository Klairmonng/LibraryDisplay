using System.Globalization;

namespace LibraryDisplay.Core.Domain;

/// <summary>An sRGB colour with 8 bits per channel.</summary>
public readonly record struct Rgb(byte R, byte G, byte B)
{
    public static Rgb NeutralGrey { get; } = new(0x80, 0x80, 0x80);

    /// <summary>Upper-case "#RRGGBB".</summary>
    public string ToHex() => string.Create(CultureInfo.InvariantCulture, $"#{R:X2}{G:X2}{B:X2}");

    public override string ToString() => ToHex();

    /// <summary>Parses "#RRGGBB" or "RRGGBB" (case-insensitive).</summary>
    public static bool TryParseHex(string? text, out Rgb color)
    {
        color = default;
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        var span = text.AsSpan().Trim();
        if (span.StartsWith("#"))
        {
            span = span[1..];
        }

        if (span.Length != 6 || !uint.TryParse(span, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var value))
        {
            return false;
        }

        color = new Rgb((byte)(value >> 16), (byte)(value >> 8), (byte)value);
        return true;
    }

    public static Rgb ParseHex(string text) =>
        TryParseHex(text, out var color) ? color : throw new FormatException($"Not a #RRGGBB colour: '{text}'");
}
