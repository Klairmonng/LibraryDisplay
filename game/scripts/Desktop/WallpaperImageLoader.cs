using Godot;
using LibraryDisplay.Core.Infrastructure;
using LibraryDisplay.Game.Desktop.Native;

namespace LibraryDisplay.Game.Desktop;

/// <summary>The user's wallpaper for one monitor, ready to draw: texture, where it sits on screen, colour around it.</summary>
public sealed record WallpaperBackdrop(
    ImageTexture Texture, NormalizedRect Placement, Color Fill, string Path, DateTime Written, WallpaperFitMode Mode, PixelRect Monitor);

/// <summary>
/// Loads the Windows wallpaper of the Display's monitor (spec §3.9, see-through in wallpaper mode). Wallpaper
/// files may lack an extension (TranscodedWallpaper), so the format is sniffed from the bytes. Large images are
/// scaled down to the monitor size to keep video memory low.
/// </summary>
public static class WallpaperImageLoader
{
    /// <summary>The wallpaper for <paramref name="monitorPhysical"/>, or null when none can be read (→ solid background).</summary>
    public static WallpaperBackdrop? Load(PixelRect monitorPhysical, WallpaperBackdrop? previous, out string? problem)
    {
        problem = null;
        IReadOnlyList<MonitorWallpaper> monitors;
        WallpaperPosition position;
        uint background;
        using (PhysicalPixels.Begin())
        {
            (monitors, position, background) = DesktopWallpaperReader.Read();
        }

        var best = monitors
            .Select(m => (m, Overlap: monitorPhysical.OverlapArea(new PixelRect(m.Rect.Left, m.Rect.Top, m.Rect.Right, m.Rect.Bottom))))
            .Where(x => x.Overlap > 0)
            .OrderByDescending(x => x.Overlap)
            .Select(x => x.m)
            .FirstOrDefault();
        if (best is null || string.IsNullOrWhiteSpace(best.ImagePath) || !File.Exists(best.ImagePath))
        {
            problem = best is null ? "no wallpaper monitor matches the Display's monitor" : $"no wallpaper image ('{best?.ImagePath}')";
            return null;
        }

        var written = File.GetLastWriteTimeUtc(best.ImagePath);
        var fill = new Color((background & 0xFF) / 255f, ((background >> 8) & 0xFF) / 255f, ((background >> 16) & 0xFF) / 255f);
        var mode = WallpaperFit.FromWindows((int)position);
        if (previous is not null && previous.Path == best.ImagePath && previous.Written == written && previous.Mode == mode && previous.Monitor == monitorPhysical)
        {
            return previous with { Fill = fill };
        }

        using var image = Decode(File.ReadAllBytes(best.ImagePath));
        if (image is null)
        {
            problem = $"'{best.ImagePath}' is not a JPEG, PNG, WebP or BMP image";
            return null;
        }

        var placement = WallpaperFit.Place(image.GetWidth(), image.GetHeight(), monitorPhysical.Width, monitorPhysical.Height, mode);
        var shrink = Math.Max((double)monitorPhysical.Width / image.GetWidth(), (double)monitorPhysical.Height / image.GetHeight());
        if (shrink < 1 && mode != WallpaperFitMode.Center)
        {
            image.Resize(Math.Max(1, (int)Math.Round(image.GetWidth() * shrink)), Math.Max(1, (int)Math.Round(image.GetHeight() * shrink)), Image.Interpolation.Lanczos);
        }

        return new WallpaperBackdrop(ImageTexture.CreateFromImage(image), placement, fill, best.ImagePath, written, mode, monitorPhysical);
    }

    private static Image? Decode(byte[] bytes)
    {
        if (bytes.Length < 12)
        {
            return null;
        }

        var image = new Image();
        var error = bytes switch
        {
            [0xFF, 0xD8, ..] => image.LoadJpgFromBuffer(bytes),
            [0x89, 0x50, 0x4E, 0x47, ..] => image.LoadPngFromBuffer(bytes),
            [(byte)'B', (byte)'M', ..] => image.LoadBmpFromBuffer(bytes),
            [(byte)'R', (byte)'I', (byte)'F', (byte)'F', _, _, _, _, (byte)'W', (byte)'E', (byte)'B', (byte)'P', ..] => image.LoadWebpFromBuffer(bytes),
            _ => Error.FileUnrecognized,
        };
        if (error == Error.Ok && !image.IsEmpty())
        {
            return image;
        }

        image.Dispose();
        return null;
    }
}
