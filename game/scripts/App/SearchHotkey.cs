using Godot;
using LibraryDisplay.Core.Infrastructure;
using LibraryDisplay.Game.Desktop;
using LibraryDisplay.Game.Scene;
using Microsoft.Extensions.Logging;

namespace LibraryDisplay.Game.App;

/// <summary>
/// The global "find a book" shortcut (Settings → Find-a-book key, default Ctrl+Alt+F): opens the search pop-up on
/// the Display's monitor and gives it the keyboard, whatever program or the desktop had the focus.
/// </summary>
public partial class SearchHotkey : Node
{
    private readonly HotkeyService _service = new();
    private ILogger _log = null!;
    private Func<LibraryScene?> _scene = null!;
    private Func<bool> _wallpaper = null!;

    public void Setup(Func<LibraryScene?> scene, Func<bool> wallpaper)
    {
        _log = AppServices.Logger<SearchHotkey>();
        _scene = scene;
        _wallpaper = wallpaper;
        Name = "SearchHotkey";
        ProcessMode = ProcessModeEnum.Always; // drains presses while paused instead of replaying them on resume
        Apply();
    }

    /// <summary>(Re-)registers the shortcut from Settings; called again after a settings change.</summary>
    public void Apply()
    {
        var text = AppServices.Settings.SearchHotkey;
        if (!Hotkey.TryParse(text, out var hotkey))
        {
            _service.Unregister();
            _log.LogWarning("Find-a-book key '{Text}' is not a valid shortcut (e.g. Ctrl+Alt+F); none registered", text);
            return;
        }

        if (_service.Current == hotkey)
        {
            return;
        }

        if (_service.Register(hotkey, out var error))
        {
            _log.LogInformation("Find-a-book key {Hotkey} registered", hotkey.Text);
        }
        else
        {
            _log.LogWarning("Find-a-book key {Hotkey} could not be registered: {Error}", hotkey.Text, error);
        }
    }

    public override void _Process(double delta)
    {
        if (!_service.TakePress())
        {
            return;
        }

        if (GetTree().Paused)
        {
            _log.LogInformation("Find-a-book key ignored: the Display is paused");
            return;
        }

        Open("Find-a-book key");
    }

    /// <summary>Opens the search pop-up on the Display's monitor with the keyboard focus (hotkey, tray).</summary>
    public void Open(string source)
    {
        if (_scene() is not { } scene)
        {
            return;
        }

        var popup = scene.SearchBox;
        var wallpaper = _wallpaper();
        if (!popup.Visible)
        {
            popup.SetDesktopMode(wallpaper);
            if (!scene.OpenSearch(wallpaper ? MonitorArea() : null))
            {
                return;
            }
        }

        var handle = (nint)DisplayServer.WindowGetNativeHandle(DisplayServer.HandleType.WindowHandle, popup.GetWindowId());
        var how = ForegroundHelper.Bring(handle);
        popup.GrabFocus();
        _log.LogInformation("{Source}: search opened (focus {How})", source, how);
    }

    public override void _ExitTree() => _service.Dispose();

    /// <summary>The Display's monitor in Godot's screen coordinates.</summary>
    private static Rect2I? MonitorArea()
    {
        var screen = MonitorList.Resolve(AppServices.Settings) is { } monitor ? MonitorList.GodotScreenOf(monitor) : -1;
        return screen < 0 ? null : new Rect2I(DisplayServer.ScreenGetPosition(screen), DisplayServer.ScreenGetSize(screen));
    }
}
