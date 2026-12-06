using Godot;
using LibraryDisplay.Game.Desktop.Native;
using Microsoft.Extensions.Logging;

namespace LibraryDisplay.Game.Desktop;

/// <summary>
/// Wallpaper mode for the Display (ADR-003): the main window is embedded behind the desktop icons on one monitor,
/// and a low-level mouse hook replays clicks, drags and the wheel made on the bare desktop of that monitor as Godot
/// input. The desktop icons stay on top and keep working. Leaving (mode change, quit, Ctrl+C in the console) puts
/// the window back and repaints the normal wallpaper.
/// </summary>
public partial class WallpaperSession : Node
{
    private static int s_cancelHooked;
    private static volatile bool s_quitRequested;

    private readonly WallpaperHost _host = new();
    private ILogger _log = null!;
    private MouseForwarder? _forwarder;
    private Vector2 _lastPos;
    private Vector2 _monitorSize = Vector2.One;
    private MouseButtonMask _buttons;

    public bool IsEmbedded => _host.IsEmbedded;

    public void Setup(ILogger log)
    {
        ProcessMode = ProcessModeEnum.Always; // Ctrl+C must quit (and restore the wallpaper) while paused too
        _log = log;
        Name = "WallpaperSession";
        if (Interlocked.Exchange(ref s_cancelHooked, 1) == 0)
        {
            // Embedded, the window has no title bar or taskbar button: Ctrl+C in the console is the way out while
            // there is no tray icon yet (M5). Quit cleanly when we get the chance; Godot's console launcher usually
            // kills us first, and then WallpaperWatchdog restores the wallpaper.
            Console.CancelKeyPress += (_, e) =>
            {
                e.Cancel = true;
                s_quitRequested = true;
            };
            AppDomain.CurrentDomain.ProcessExit += (_, _) => WallpaperHost.RefreshDesktopWallpaper();
        }
    }

    /// <summary>Embeds the main window over <paramref name="monitor"/> (physical screen pixels), or moves it there.</summary>
    public async Task<bool> EnterAsync(Rect2I monitor)
    {
        _monitorSize = monitor.Size;
        var rect = new RECT { Left = monitor.Position.X, Top = monitor.Position.Y, Right = monitor.End.X, Bottom = monitor.End.Y };
        if (_host.IsEmbedded)
        {
            if (!_host.Reposition(rect, out var moveError))
            {
                _log.LogWarning("Wallpaper: could not move to {Monitor}: {Error}", rect, moveError);
            }

            _forwarder?.UpdateMonitor(rect);
            return true;
        }

        // Let the borderless window appear on the monitor before touching its native handle (as in spike T0.3).
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        var hwnd = (nint)DisplayServer.WindowGetNativeHandle(DisplayServer.HandleType.WindowHandle);
        if (!_host.TryEmbed(hwnd, rect, out var error))
        {
            _log.LogWarning("Wallpaper: embedding failed ({Error}); staying a borderless window", error);
            return false;
        }

        WallpaperWatchdog.Start(result => _log.LogInformation("Wallpaper: restore {Result}", result));
        _forwarder = new MouseForwarder();
        var hooked = _forwarder.Start(rect, hwnd);
        _log.LogInformation("Wallpaper: behind the desktop icons on {Monitor} (layout {Layout}); mouse hook {Hook}",
            rect, _host.Layout, hooked ? "on" : "failed: " + _forwarder.LastError);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        _log.LogInformation("Wallpaper: Godot sees the window as {Size}, viewport {Viewport}",
            GetWindow().Size, GetViewport().GetVisibleRect().Size);
        WarnAboutCompetitors(rect);
        return true;
    }

    private void WarnAboutCompetitors(RECT rect)
    {
        foreach (var (windowClass, processId) in _host.FindCompetitors(rect))
        {
            string app;
            try
            {
                using var process = System.Diagnostics.Process.GetProcessById((int)processId);
                app = process.ProcessName;
            }
            catch (ArgumentException)
            {
                app = $"process {processId}";
            }

            _log.LogWarning(
                "Wallpaper: another app draws on this monitor's desktop ({App}, window {Class}) and will cover the library. "
                + "Remove its wallpaper from this monitor (Wallpaper Engine: pick the monitor, Remove wallpaper) or quit it, "
                + "or use Settings → Show as → Window",
                app, windowClass);
        }
    }

    /// <summary>Takes the window out of the desktop again (back to a normal top-level window).</summary>
    public void Leave()
    {
        _forwarder?.Dispose();
        _forwarder = null;
        _buttons = 0;
        if (_host.IsEmbedded)
        {
            _host.Restore();
            _log.LogInformation("Wallpaper: left the desktop");
        }
    }

    public override void _Process(double delta)
    {
        if (s_quitRequested)
        {
            s_quitRequested = false;
            _log.LogInformation("Wallpaper: Ctrl+C — quitting");
            Leave();
            GetTree().Quit();
            return;
        }

        if (_forwarder is null)
        {
            return;
        }

        while (_forwarder.TryDequeue(out var e))
        {
            Replay(e);
        }
    }

    public override void _Notification(int what)
    {
        if (what is (int)NotificationWMCloseRequest or (int)NotificationPredelete or (int)NotificationExitTree)
        {
            Leave();
        }
    }

    private void Replay(ForwardedMouseEvent e)
    {
        // Hook points are physical pixels; the viewport may be sized in Godot's (DPI-scaled) pixels.
        var pos = new Vector2(e.X, e.Y) * (GetViewport().GetVisibleRect().Size / _monitorSize);
        InputEvent? input = e.Kind switch
        {
            ForwardedMouseKind.Move => new InputEventMouseMotion
            {
                Position = pos,
                GlobalPosition = pos,
                Relative = pos - _lastPos,
                ButtonMask = _buttons,
            },
            ForwardedMouseKind.LeftDown or ForwardedMouseKind.LeftUp =>
                Button(MouseButton.Left, MouseButtonMask.Left, e.Kind == ForwardedMouseKind.LeftDown, pos),
            ForwardedMouseKind.RightDown or ForwardedMouseKind.RightUp =>
                Button(MouseButton.Right, MouseButtonMask.Right, e.Kind == ForwardedMouseKind.RightDown, pos),
            ForwardedMouseKind.MiddleDown or ForwardedMouseKind.MiddleUp =>
                Button(MouseButton.Middle, MouseButtonMask.Middle, e.Kind == ForwardedMouseKind.MiddleDown, pos),
            ForwardedMouseKind.Wheel => new InputEventMouseButton
            {
                ButtonIndex = e.WheelDelta > 0 ? MouseButton.WheelUp : MouseButton.WheelDown,
                Pressed = true,
                Position = pos,
                GlobalPosition = pos,
            },
            _ => null,
        };
        _lastPos = pos;
        if (input is not null)
        {
            Input.ParseInputEvent(input);
        }
    }

    private InputEventMouseButton Button(MouseButton button, MouseButtonMask mask, bool pressed, Vector2 pos)
    {
        _buttons = pressed ? _buttons | mask : _buttons & ~mask;
        return new InputEventMouseButton { ButtonIndex = button, Pressed = pressed, Position = pos, GlobalPosition = pos, ButtonMask = _buttons };
    }
}
