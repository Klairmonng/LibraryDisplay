using System.Runtime.InteropServices;
using LibraryDisplay.Game.Desktop.Native;

namespace LibraryDisplay.Game.Desktop;

/// <summary>How Windows fits the wallpaper image on a monitor (DESKTOP_WALLPAPER_POSITION).</summary>
public enum WallpaperPosition
{
    Center = 0,
    Tile = 1,
    Stretch = 2,
    Fit = 3,
    Fill = 4,
    Span = 5,
}

public sealed record MonitorWallpaper(string MonitorId, RECT Rect, string ImagePath);

/// <summary>Reads the user's current Windows wallpaper per monitor via IDesktopWallpaper (see-through mode).</summary>
public static class DesktopWallpaperReader
{
    private static readonly Guid ClsidDesktopWallpaper = new("C2CF3110-460E-4fc1-B9D0-8A1C0C9CC4BD");

    /// <summary>Wallpaper per monitor, how it is fitted, and the desktop colour around a fitted/centred image (0x00BBGGRR).</summary>
    public static (IReadOnlyList<MonitorWallpaper> Monitors, WallpaperPosition Position, uint BackgroundColor) Read()
    {
        var type = Type.GetTypeFromCLSID(ClsidDesktopWallpaper, throwOnError: true)!;
        var wallpaper = (IDesktopWallpaper)Activator.CreateInstance(type)!;
        try
        {
            var result = new List<MonitorWallpaper>();
            var count = wallpaper.GetMonitorDevicePathCount();
            for (uint i = 0; i < count; i++)
            {
                var id = wallpaper.GetMonitorDevicePathAt(i);
                var rect = wallpaper.GetMonitorRECT(id);
                var path = wallpaper.GetWallpaper(id) ?? string.Empty;
                result.Add(new MonitorWallpaper(id, rect, path));
            }

            return (result, wallpaper.GetPosition(), wallpaper.GetBackgroundColor());
        }
        finally
        {
            Marshal.ReleaseComObject(wallpaper);
        }
    }

    [ComImport]
    [Guid("B92B56A9-8B55-4E14-9A89-0199BBB6F93B")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IDesktopWallpaper
    {
        void SetWallpaper([MarshalAs(UnmanagedType.LPWStr)] string? monitorId, [MarshalAs(UnmanagedType.LPWStr)] string wallpaper);

        [return: MarshalAs(UnmanagedType.LPWStr)]
        string? GetWallpaper([MarshalAs(UnmanagedType.LPWStr)] string? monitorId);

        [return: MarshalAs(UnmanagedType.LPWStr)]
        string GetMonitorDevicePathAt(uint monitorIndex);

        uint GetMonitorDevicePathCount();

        RECT GetMonitorRECT([MarshalAs(UnmanagedType.LPWStr)] string monitorId);

        void SetBackgroundColor(uint color);

        uint GetBackgroundColor();

        void SetPosition(WallpaperPosition position);

        WallpaperPosition GetPosition();
    }
}
