namespace LibraryDisplay.Core.Infrastructure;

/// <summary>How the Windows wallpaper image is fitted on a monitor; tile and span are treated as fill (spec §3.9).</summary>
public enum WallpaperFitMode
{
    Fill,
    Fit,
    Stretch,
    Center,
}

/// <summary>Where the image sits on the screen, as fractions of the screen size (may extend past 0..1 when cropped).</summary>
public readonly record struct NormalizedRect(double X, double Y, double Width, double Height);

/// <summary>
/// Places the user's wallpaper image the way Windows does, so the see-through background in wallpaper mode looks
/// like the real desktop under the mood tint.
/// </summary>
public static class WallpaperFit
{
    /// <summary>Maps DESKTOP_WALLPAPER_POSITION (0 centre, 1 tile, 2 stretch, 3 fit, 4 fill, 5 span).</summary>
    public static WallpaperFitMode FromWindows(int position) => position switch
    {
        0 => WallpaperFitMode.Center,
        2 => WallpaperFitMode.Stretch,
        3 => WallpaperFitMode.Fit,
        _ => WallpaperFitMode.Fill,
    };

    public static NormalizedRect Place(int imageWidth, int imageHeight, int screenWidth, int screenHeight, WallpaperFitMode mode)
    {
        if (imageWidth <= 0 || imageHeight <= 0 || screenWidth <= 0 || screenHeight <= 0 || mode == WallpaperFitMode.Stretch)
        {
            return new NormalizedRect(0, 0, 1, 1);
        }

        double sx = (double)screenWidth / imageWidth;
        double sy = (double)screenHeight / imageHeight;
        var scale = mode switch
        {
            WallpaperFitMode.Fit => Math.Min(sx, sy),
            WallpaperFitMode.Center => 1.0,
            _ => Math.Max(sx, sy),
        };

        var w = imageWidth * scale / screenWidth;
        var h = imageHeight * scale / screenHeight;
        return new NormalizedRect((1 - w) / 2, (1 - h) / 2, w, h);
    }
}
