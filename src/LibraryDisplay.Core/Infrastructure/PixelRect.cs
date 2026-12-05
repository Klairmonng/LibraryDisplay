namespace LibraryDisplay.Core.Infrastructure;

/// <summary>A desktop rectangle in pixels, right/bottom exclusive (same shape as Win32 RECT).</summary>
public readonly record struct PixelRect(int Left, int Top, int Right, int Bottom)
{
    public int Width => Right - Left;
    public int Height => Bottom - Top;
    public bool IsEmpty => Width <= 0 || Height <= 0;

    public static PixelRect FromSize(int left, int top, int width, int height) => new(left, top, left + width, top + height);

    /// <summary>True when this rectangle covers all of <paramref name="other"/>, give or take <paramref name="tolerance"/> pixels per edge.</summary>
    public bool Covers(PixelRect other, int tolerance = 0) =>
        !other.IsEmpty
        && Left <= other.Left + tolerance
        && Top <= other.Top + tolerance
        && Right >= other.Right - tolerance
        && Bottom >= other.Bottom - tolerance;

    /// <summary>Area shared with <paramref name="other"/> (0 when they do not touch).</summary>
    public long OverlapArea(PixelRect other)
    {
        var w = Math.Min(Right, other.Right) - Math.Max(Left, other.Left);
        var h = Math.Min(Bottom, other.Bottom) - Math.Max(Top, other.Top);
        return w > 0 && h > 0 ? (long)w * h : 0;
    }

    public override string ToString() => $"({Left},{Top} {Width}x{Height})";
}
