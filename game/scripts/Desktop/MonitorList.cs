using System.Runtime.InteropServices;
using Godot;
using LibraryDisplay.Core.Settings;
using LibraryDisplay.Game.Desktop.Native;

namespace LibraryDisplay.Game.Desktop;

/// <summary>A monitor as Windows names it (<c>\.\DISPLAY2</c>) with its desktop rectangle.</summary>
public sealed record MonitorInfo(string Device, Rect2I Bounds, bool Primary)
{
    /// <summary>"DISPLAY2 — 1920 × 1080 (primary)".</summary>
    public string Label => Device.TrimStart('\\', '.') + $" — {Bounds.Size.X} × {Bounds.Size.Y}" + (Primary ? " (primary)" : string.Empty);
}

/// <summary>
/// Lists monitors with their device names (Godot only knows indices) and maps the chosen one to a Godot screen
/// (spec §6.1: chosen by device name; default the first non-primary; falls back to the primary).
/// </summary>
public static unsafe class MonitorList
{
    [ThreadStatic]
    private static List<MonitorInfo>? s_found;

    /// <summary>The DPI Godot's windows are laid out for (192 on a 200 % main monitor); Windows rescales them on other monitors.</summary>
    public static int SystemDpi() => (int)User32.GetDpiForSystem();

    /// <param name="physical">Real pixels (for embedding); otherwise the coordinates Godot's windows use.</param>
    public static IReadOnlyList<MonitorInfo> All(bool physical = false)
    {
        using var scope = physical ? PhysicalPixels.Begin() : default;
        s_found = [];
        try
        {
            User32.EnumDisplayMonitors(0, 0, &OnMonitor, 0);
            return s_found;
        }
        finally
        {
            s_found = null;
        }
    }

    /// <summary>The monitor the settings choose: by device name, then index, else the first non-primary, else the primary.</summary>
    public static MonitorInfo? Resolve(AppSettings settings, bool physical = false)
    {
        ArgumentNullException.ThrowIfNull(settings);
        var all = All(physical);
        if (all.Count == 0)
        {
            return null;
        }

        return all.FirstOrDefault(m => string.Equals(m.Device, settings.MonitorDevice, StringComparison.OrdinalIgnoreCase))
            ?? (settings.MonitorDevice is null && settings.MonitorIndex is { } i && i < all.Count ? all[i] : null)
            ?? (settings.MonitorDevice is null ? all.FirstOrDefault(m => !m.Primary) : null)
            ?? all.FirstOrDefault(m => m.Primary)
            ?? all[0];
    }

    /// <summary>The Godot screen index showing the same desktop rectangle, or −1.</summary>
    public static int GodotScreenOf(MonitorInfo monitor)
    {
        ArgumentNullException.ThrowIfNull(monitor);
        for (var i = 0; i < DisplayServer.GetScreenCount(); i++)
        {
            if (DisplayServer.ScreenGetPosition(i) == monitor.Bounds.Position && DisplayServer.ScreenGetSize(i) == monitor.Bounds.Size)
            {
                return i;
            }
        }

        return -1;
    }

    [UnmanagedCallersOnly]
    private static int OnMonitor(nint monitor, nint hdc, RECT* clip, nint data)
    {
        var info = new MONITORINFOEXW { Size = (uint)sizeof(MONITORINFOEXW) };
        if (User32.GetMonitorInfo(monitor, &info))
        {
            var device = new string(info.Device);
            var r = info.Monitor;
            s_found?.Add(new MonitorInfo(device, new Rect2I(r.Left, r.Top, r.Width, r.Height), (info.Flags & User32.MONITORINFOF_PRIMARY) != 0));
        }

        return 1;
    }
}
