using Godot;
using LibraryDisplay.Core.Settings;
using LibraryDisplay.Game.Desktop;

namespace LibraryDisplay.Game.Manager;

/// <summary>
/// Scales and sizes the Manager window (Settings → Manager size). Layout sizes are at 100 %; the window gets them
/// times the scale, kept inside the work area of the monitor it is on.
/// </summary>
public static class ManagerWindow
{
    private const int ScreenMargin = 40;
    private static readonly Vector2 MinLayoutSize = new(1100, 700);
    private static readonly Vector2 PreferredLayoutSize = new(1440, 920);

    /// <summary>The scale for these settings (1 = 100 %).</summary>
    public static float ScaleFor(AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        return ManagerScale.Resolve(settings.ManagerScalePercent, MonitorList.SystemDpi()) / 100f;
    }

    /// <summary>First placement: the preferred size, centred on the main monitor.</summary>
    public static void Place(Window window, float scale)
    {
        ArgumentNullException.ThrowIfNull(window);
        var area = DisplayServer.ScreenGetUsableRect(DisplayServer.GetPrimaryScreen());
        Resize(window, scale, PreferredLayoutSize * scale, area);
        window.Position = area.Position + ((area.Size - window.Size) / 2);
    }

    /// <summary>A new scale while open: the window grows or shrinks with its contents, around its centre.</summary>
    public static void Rescale(Window window, float scale)
    {
        ArgumentNullException.ThrowIfNull(window);
        var previous = window.ContentScaleFactor;
        if (Mathf.IsEqualApprox(previous, scale))
        {
            return;
        }

        var centre = window.Position + (window.Size / 2);
        var area = DisplayServer.ScreenGetUsableRect(window.CurrentScreen);
        Resize(window, scale, (Vector2)window.Size * (scale / previous), area);
        var position = centre - (window.Size / 2);
        window.Position = new Vector2I(
            Math.Clamp(position.X, area.Position.X, Math.Max(area.Position.X, area.End.X - window.Size.X)),
            Math.Clamp(position.Y, area.Position.Y, Math.Max(area.Position.Y, area.End.Y - window.Size.Y)));
    }

    private static void Resize(Window window, float scale, Vector2 wanted, Rect2I area)
    {
        var room = area.Size - new Vector2I(ScreenMargin, ScreenMargin);
        window.ContentScaleFactor = scale;
        window.MinSize = Fit(MinLayoutSize * scale, room);
        window.Size = Fit(wanted, room);
    }

    private static Vector2I Fit(Vector2 size, Vector2I room) =>
        new(Math.Min((int)size.X, room.X), Math.Min((int)size.Y, room.Y));
}
