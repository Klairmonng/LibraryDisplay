using Godot;
using LibraryDisplay.Core.Domain;
using LibraryDisplay.Core.Infrastructure;
using LibraryDisplay.Game.Desktop;
using Microsoft.Extensions.Logging;

namespace LibraryDisplay.Game.App;

/// <summary>
/// The Display's notification-area icon (spec §2.1): Find a book…, Add or edit books…, Mood ▸, Pause, Quit.
/// The menu is Godot's <see cref="PopupMenu"/> bound to a native Windows menu through <see cref="StatusIndicator"/>.
/// </summary>
public partial class TrayMenu : Node
{
    private const int FindId = 1;
    private const int ManagerId = 2;
    private const int PauseId = 3;
    private const int QuitId = 9;
    private const int MoodBaseId = 100;

    private ILogger _log = null!;
    private StatusIndicator _indicator = null!;
    private PopupMenu _menu = null!;
    private PopupMenu _moods = null!;
    private PauseController _pause = null!;
    private Action _find = null!;
    private Action<MoodId> _setMood = null!;
    private Action _quit = null!;

    public void Setup(PauseController pause, Action find, Action<MoodId> setMood, Action quit)
    {
        Name = "TrayMenu";
        ProcessMode = ProcessModeEnum.Always;
        _log = AppServices.Logger<TrayMenu>();
        _pause = pause;
        _find = find;
        _setMood = setMood;
        _quit = quit;

        _menu = new PopupMenu { Name = "Menu" };
        AddChild(_menu);
        _moods = new PopupMenu { Name = "Moods" };
        _menu.AddChild(_moods);
        foreach (var mood in Moods.Presets)
        {
            _moods.AddRadioCheckItem(mood.Name, MoodBaseId + (int)mood.Id);
        }

        _moods.AddRadioCheckItem("Custom", MoodBaseId + (int)MoodId.Custom);
        _menu.AddItem("Find a book…", FindId);
        _menu.AddItem("Add or edit books…", ManagerId);
        _menu.AddSeparator();
        _menu.AddSubmenuNodeItem("Mood", _moods);
        _menu.AddCheckItem("Pause", PauseId);
        _menu.AddSeparator();
        _menu.AddItem("Quit Library Display", QuitId);
        _menu.IdPressed += OnMenu;
        _moods.IdPressed += id => _setMood((MoodId)(int)(id - MoodBaseId));

        _indicator = new StatusIndicator { Name = "Indicator", Icon = BuildIcon(), Tooltip = "Library Display" };
        AddChild(_indicator);
        var native = NativeMenu.HasFeature(NativeMenu.Feature.PopupMenu);
        if (native)
        {
            _indicator.Menu = _indicator.GetPathTo(_menu);
        }
        else
        {
            // No native menus: show the Godot pop-up at the click (it is its own window, embed_subwindows=false).
            _indicator.Pressed += (_, position) =>
            {
                _menu.Position = position;
                _menu.Popup();
            };
        }

        _pause.Changed += _ => Refresh();
        Refresh();
        _log.LogInformation("Tray icon shown ({Menu} menu)", native ? "native" : "Godot");
    }

    /// <summary>Re-reads the mood and pause state into the menu ticks and the tooltip.</summary>
    public void Refresh()
    {
        if (_menu is null)
        {
            return;
        }

        var current = AppServices.Settings.Mood;
        for (var i = 0; i < _moods.ItemCount; i++)
        {
            _moods.SetItemChecked(i, _moods.GetItemId(i) == MoodBaseId + (int)current);
        }

        var pauseIndex = _menu.GetItemIndex(PauseId);
        _menu.SetItemChecked(pauseIndex, _pause.Manual);
        _indicator.Tooltip = _pause.Reason switch
        {
            PauseReason.None => "Library Display",
            PauseReason.Manual => "Library Display — paused",
            PauseReason.Locked => "Library Display — paused (locked)",
            PauseReason.FullScreen => "Library Display — paused (full-screen app)",
            PauseReason.Battery => "Library Display — paused (on battery)",
            _ => "Library Display",
        };
    }

    private void OnMenu(long id)
    {
        switch (id)
        {
            case FindId:
                if (_pause.Manual)
                {
                    _pause.Manual = false;
                }

                _find();
                break;
            case ManagerId:
                var pid = AppLauncher.StartManager(AppServices.Arguments);
                _log.LogInformation("Tray: Manager started (pid {Pid})", pid);
                break;
            case PauseId:
                _pause.Manual = !_pause.Manual;
                Refresh();
                break;
            case QuitId:
                _log.LogInformation("Tray: quit");
                _quit();
                break;
        }
    }

    /// <summary>A 32 px icon: four book spines of different heights and colours on a shelf.</summary>
    private static ImageTexture BuildIcon()
    {
        const int size = 32;
        using var image = Image.CreateEmpty(size, size, false, Image.Format.Rgba8);
        image.Fill(Colors.Transparent);
        (int X, int W, int Top, Color Color)[] spines =
        [
            (3, 6, 6, new Color("#C0504D")),
            (10, 5, 3, new Color("#E8B04B")),
            (16, 6, 8, new Color("#4F81BD")),
            (23, 6, 5, new Color("#6BA368")),
        ];
        foreach (var (x, w, top, color) in spines)
        {
            image.FillRect(new Rect2I(x, top, w, 26 - top), color);
            image.FillRect(new Rect2I(x + 1, top + 4, w - 2, 2), color.Lightened(0.45f));
        }

        image.FillRect(new Rect2I(1, 26, 30, 4), new Color("#8B5A2B"));
        return ImageTexture.CreateFromImage(image);
    }
}
