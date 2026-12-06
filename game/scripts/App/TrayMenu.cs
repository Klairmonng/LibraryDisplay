using Godot;
using LibraryDisplay.Core.Domain;
using LibraryDisplay.Core.Infrastructure;
using LibraryDisplay.Game.Desktop;
using Microsoft.Extensions.Logging;

namespace LibraryDisplay.Game.App;

/// <summary>
/// The Display's notification-area icon (spec §2.1): Find a book…, Add a book…, Manager…, Settings…, Mood ▸, Pause, Quit.
/// The menu is Godot's <see cref="PopupMenu"/> bound to a native Windows menu through <see cref="StatusIndicator"/>.
/// </summary>
public partial class TrayMenu : Node
{
    private const int FindId = 1;
    private const int AddBookId = 2;
    private const int ManagerId = 3;
    private const int SettingsId = 4;
    private const int PauseId = 5;
    private const int QuitId = 9;
    private const int MoodBaseId = 100;

    private readonly DoubleClickTracker _doubleClick = new();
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

        _menu = new PopupMenu { Name = "Menu", PreferNativeMenu = true };
        AddChild(_menu);
        _moods = new PopupMenu { Name = "Moods", PreferNativeMenu = true };
        _menu.AddChild(_moods);
        foreach (var mood in Moods.Presets)
        {
            _moods.AddRadioCheckItem(mood.Name, MoodBaseId + (int)mood.Id);
        }

        _moods.AddRadioCheckItem("Custom", MoodBaseId + (int)MoodId.Custom);
        _menu.AddItem("Find a book…", FindId);
        _menu.AddSeparator();
        _menu.AddItem("Add a book…", AddBookId);
        _menu.AddItem("Manager…", ManagerId);
        _menu.AddItem("Settings…", SettingsId);
        _menu.AddSeparator();
        _menu.AddSubmenuNodeItem("Mood", _moods);
        _menu.AddCheckItem("Pause", PauseId);
        _menu.AddSeparator();
        _menu.AddItem("Quit Library Display", QuitId);
        _menu.IdPressed += OnMenu;
        _moods.IdPressed += id => _setMood((MoodId)(int)(id - MoodBaseId));

        _indicator = new StatusIndicator { Name = "Indicator", Icon = BuildIcon(), Tooltip = "Library Display" };
        AddChild(_indicator);
        // Leave _indicator.Menu unset so Pressed still fires (Godot suppresses Pressed when Menu is bound):
        // right-click pops up the native menu; left double-click opens the Manager.
        _indicator.Pressed += OnIndicatorPressed;

        _pause.Changed += _ => Refresh();
        Refresh();
        _log.LogInformation("Tray icon shown ({Menu} menu)", _menu.IsNativeMenu() ? "native" : "Godot");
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

    private void OnIndicatorPressed(long button, Vector2I position)
    {
        if (button == (long)MouseButton.Right)
        {
            _doubleClick.Reset();
            _menu.Popup(new Rect2I(position, Vector2I.Zero));
            return;
        }

        if (button == (long)MouseButton.Left && _doubleClick.RegisterClick((long)Time.GetTicksMsec()))
        {
            _ = OpenManagerAsync(ManagerSection.Library);
        }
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
            case AddBookId:
                _ = OpenManagerAsync(ManagerSection.Add);
                break;
            case ManagerId:
                _ = OpenManagerAsync(ManagerSection.Library);
                break;
            case SettingsId:
                _ = OpenManagerAsync(ManagerSection.Settings);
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

    private async Task OpenManagerAsync(ManagerSection section)
    {
        try
        {
            if (ManagerInstance.IsRunning() && await ManagerInstance.TryShowSectionAsync(section))
            {
                ManagerInstance.FocusExisting();
                _log.LogInformation("Tray: Manager switched to {Section}", section);
                return;
            }

            var pid = AppLauncher.StartManager(AppServices.Arguments, section);
            _log.LogInformation("Tray: Manager started on {Section} (pid {Pid})", section, pid);
        }
        catch (Exception ex)
        {
            _log.LogError(ex, "Tray: opening Manager on {Section} failed", section);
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
