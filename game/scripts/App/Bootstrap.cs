using Godot;
using LibraryDisplay.Core.Domain;
using LibraryDisplay.Core.Infrastructure;
using LibraryDisplay.Core.Settings;
using LibraryDisplay.Core.Storage;
using LibraryDisplay.Game.Desktop;
using LibraryDisplay.Game.Manager;
using LibraryDisplay.Game.Scene;
using LibraryDisplay.Game.Tools;
using Microsoft.Extensions.Logging;

namespace LibraryDisplay.Game.App;

/// <summary>
/// Entry point (main scene root): parses arguments, starts logging, opens the library and routes to the Display,
/// the Manager, search or screenshot mode. Unexpected exceptions are caught here, logged and shown.
/// </summary>
public partial class Bootstrap : Node
{
    private ILogger? _log;
    private LibraryScene? _scene;
    private WallpaperSession? _wallpaper;
    private PauseController? _pause;
    private TrayMenu? _tray;
    private bool _quitting;

    public override async void _Ready()
    {
        var arguments = AppArguments.Parse(OS.GetCmdlineUserArgs());
        try
        {
            AppServices.StartLogging(arguments);
            _log = AppServices.Logger<Bootstrap>();
            _log.LogInformation(
                "Start mode={Mode} scenario={Scenario} demo={Demo} godot={Godot} dotnet={DotNet} renderer={Renderer}",
                arguments.Mode, arguments.Scenario, arguments.Demo, Engine.GetVersionInfo()["string"].AsString(),
                System.Environment.Version, RenderingServer.GetCurrentRenderingMethod());

            switch (arguments.Mode)
            {
                case AppMode.Manager:
                    await StartManagerAsync(arguments);
                    return;
                case AppMode.Screenshot when ManagerScreenshotRunner.IsManagerScenario(arguments.Scenario):
                    await StartManagerScreenshotAsync(arguments);
                    return;
                case AppMode.Search:
                    _log.LogWarning("{Mode} arrives in a later milestone (M5); nothing to show yet.", arguments.Mode);
                    OS.Alert($"The {arguments.Mode} window is not built yet.", "Library Display");
                    GetTree().Quit();
                    return;
                case AppMode.Screenshot:
                    await StartScreenshotAsync(arguments);
                    return;
                default:
                    await StartDisplayAsync(arguments);
                    return;
            }
        }
        catch (LibraryDatabaseCorruptException ex)
        {
            Fail("The library database is damaged. Open the Manager to restore the newest backup.", ex);
        }
        catch (Exception ex)
        {
            Fail("Library Display could not start. Details are in the log folder.", ex);
        }
    }

    public override void _Notification(int what)
    {
        if (what == NotificationWMCloseRequest && AppServices.Arguments.Mode == AppMode.Display && !_quitting)
        {
            _quitting = true;
            if (ManagerInstance.IsRunning())
            {
                try
                {
                    ManagerInstance.TryCloseAsync().GetAwaiter().GetResult();
                }
                catch (Exception ex)
                {
                    _log?.LogWarning(ex, "Close request: closing Manager failed");
                }
            }

            _wallpaper?.Leave();
        }

        if (what == NotificationWMCloseRequest || what == NotificationPredelete)
        {
            if (AppServices.Arguments.Mode == AppMode.Manager)
            {
                ManagerInstance.Release();
            }

            AppServices.Shutdown();
        }
    }

    private async Task StartDisplayAsync(AppArguments arguments)
    {
        AppServices.OpenLibrary();
        var placement = DisplayPlacement.Choose(arguments, AppServices.Settings);
        AppServices.WallpaperMode = placement == WindowPlacement.Wallpaper; // see-through draws the wallpaper, not a transparent window
        PlaceDisplayWindow(placement == WindowPlacement.Windowed);
        Engine.MaxFps = AppServices.Settings.MaxFpsWhileAnimating;

        await RebuildSceneAsync(new LibraryOptions());
        _log?.LogInformation("Display ready: {Books} books in {Units} bookcase units", _scene!.BookCount, _scene.UnitCount);

        _pause = new PauseController();
        AddChild(_pause);
        var link = new DisplayLink();
        AddChild(link);
        var hotkey = new SearchHotkey();
        AddChild(hotkey);
        hotkey.Setup(() => _scene, () => _wallpaper?.IsEmbedded == true);
        _tray = new TrayMenu();
        AddChild(_tray);
        _tray.Setup(_pause, () => hotkey.Open("Tray"), SetMood, () => _ = QuitAsync());
        link.Setup(() => _scene, RebuildSceneAsync, () => _ = PlaceAsync(arguments), () =>
        {
            hotkey.Apply();
            SyncStartup();
            _scene?.Backdrop.Refresh();
            _tray.Refresh();
            _pause.Check();
        });
        SyncStartup();
        await PlaceAsync(arguments);
    }

    /// <summary>Replaces the library scene (first build, and after Manager changes).</summary>
    private async Task RebuildSceneAsync(LibraryOptions options)
    {
        if (_scene is not null)
        {
            RemoveChild(_scene);
            _scene.QueueFree();
        }

        _scene = new LibraryScene { Name = "LibraryScene" };
        AddChild(_scene);
        await _scene.BuildAsync(options);
    }

    private async Task StartScreenshotAsync(AppArguments arguments)
    {
        var scenario = ScreenshotScenario.Parse(arguments.Scenario);
        AppServices.OpenLibrary(s =>
        {
            if (scenario.Mood is { } mood)
            {
                s = s with { Mood = mood };
            }

            return scenario.AdjustSettings is { } adjust ? adjust(s) : s;
        });
        if (scenario.Name.StartsWith("seethrough", StringComparison.Ordinal))
        {
            // seethrough = transparent window (PNG keeps the alpha); seethrough-wallpaper = this PC's wallpaper under the tint.
            AppServices.Settings = AppServices.Settings.WithBackground(AppServices.Settings.Mood, new BackgroundSetting(BackgroundStyle.SeeThrough, 60));
            AppServices.WallpaperMode = scenario.Name == "seethrough-wallpaper";
        }

        // Render at the target size whatever the window size is.
        var window = GetWindow();
        window.ContentScaleMode = Window.ContentScaleModeEnum.Viewport;
        window.ContentScaleAspect = Window.ContentScaleAspectEnum.Ignore;
        window.ContentScaleSize = ScreenshotRunner.OutputSize;
        window.Size = ScreenshotRunner.OutputSize / 2;
        window.Title = "Library Display — screenshot";

        var scene = new LibraryScene { Name = "LibraryScene" };
        AddChild(scene);
        var runner = new ScreenshotRunner { Name = "ScreenshotRunner" };
        AddChild(runner);
        var exitCode = await runner.RunAsync(scene, scenario, arguments.OutPath);
        GetTree().Quit(exitCode);
    }

    /// <summary>The Manager window (spec §2.1): one per user; a second launch switches section (if given) and focuses the first.</summary>
    private async Task StartManagerAsync(AppArguments arguments)
    {
        if (!ManagerInstance.TryAcquire())
        {
            var switched = arguments.ManagerSection is { } requested
                && await ManagerInstance.TryShowSectionAsync(requested);
            var focused = ManagerInstance.FocusExisting();
            _log?.LogInformation("Manager already running; switched={Switched} focused={Focused}", switched, focused);
            GetTree().Quit();
            return;
        }

        AppServices.OpenLibrary();
        var window = GetWindow();
        window.Title = ManagerInstance.WindowTitle;
        window.Borderless = false;
        ManagerWindow.Place(window, ManagerWindow.ScaleFor(AppServices.Settings));
        Engine.MaxFps = 60;

        var root = new ManagerRoot();
        AddChild(root);
        root.Setup(offline: false, arguments.ManagerSection ?? ManagerSection.Add);
        var link = new ManagerLink();
        AddChild(link);
        link.Setup(root.ShowSection);
        _log?.LogInformation("Manager ready ({Section}): {Books} books, catalogue {Catalogue}",
            root.Section, root.Context.Editor.Books.GetAll().Count,
            root.Context.Catalogue.HasGoogle ? "Open Library + Google Books" : "Open Library");
    }

    private async Task StartManagerScreenshotAsync(AppArguments arguments)
    {
        AppServices.OpenLibrary();
        var window = GetWindow();
        window.ContentScaleMode = Window.ContentScaleModeEnum.Viewport;
        window.ContentScaleAspect = Window.ContentScaleAspectEnum.Ignore;
        window.ContentScaleSize = ManagerScreenshotRunner.OutputSize;
        window.Size = ManagerScreenshotRunner.OutputSize / 2;
        window.Title = "Library Display — Manager screenshot";

        var root = new ManagerRoot();
        AddChild(root);
        root.Setup(offline: true);
        var runner = new ManagerScreenshotRunner { Name = "ManagerScreenshotRunner" };
        AddChild(runner);
        var exitCode = await runner.RunAsync(root, arguments.Scenario, arguments.OutPath);
        GetTree().Quit(exitCode);
    }

    /// <summary>Windowed, borderless over the chosen monitor, or embedded behind its desktop icons (settings / arguments).</summary>
    private async Task PlaceAsync(AppArguments arguments)
    {
        var placement = DisplayPlacement.Choose(arguments, AppServices.Settings);
        if (placement != WindowPlacement.Wallpaper)
        {
            _wallpaper?.Leave();
            SetWallpaperMode(false);
            PlaceDisplayWindow(placement == WindowPlacement.Windowed);
            return;
        }

        var monitor = MonitorList.Resolve(AppServices.Settings, physical: true);
        if (monitor is null)
        {
            _log?.LogWarning("Wallpaper: no monitor found; staying a window");
            SetWallpaperMode(false);
            PlaceDisplayWindow(windowed: false);
            return;
        }

        SetWallpaperMode(true); // an embedded window cannot be transparent: switch see-through to the drawn wallpaper first

        if (_wallpaper is null)
        {
            _wallpaper = new WallpaperSession();
            _wallpaper.Setup(AppServices.Logger<WallpaperSession>());
            AddChild(_wallpaper);
        }

        if (!_wallpaper.IsEmbedded)
        {
            PlaceDisplayWindow(windowed: false);
        }

        if (!await _wallpaper.EnterAsync(monitor.Bounds))
        {
            SetWallpaperMode(false); // spec §6.1: embedding failed → window mode
        }
    }

    private void SetWallpaperMode(bool wallpaper)
    {
        if (AppServices.WallpaperMode != wallpaper)
        {
            AppServices.WallpaperMode = wallpaper;
            _scene?.Backdrop.Refresh();
        }
    }

    /// <summary>Tray → Mood: saved to settings.json (the Manager shows it next time) and shown at once.</summary>
    private void SetMood(MoodId mood)
    {
        var settings = AppServices.Settings with { Mood = mood };
        AppServices.Settings = settings;
        try
        {
            AppServices.SettingsStore?.Save(settings);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _log?.LogWarning(ex, "Mood {Mood} shown but not saved", mood);
        }

        _scene?.Mood.Apply(settings.ResolveMood());
        _tray?.Refresh();
        _log?.LogInformation("Tray: mood {Mood}", mood);
    }

    private void SyncStartup() =>
        StartupSync.Apply(AppServices.Settings, skip: AppServices.IsDemo || AppServices.Arguments.DataRoot is not null, _log!);

    /// <summary>Tray → Quit: close any running Manager, leave the desktop (the normal wallpaper comes back) and exit.</summary>
    private async Task QuitAsync()
    {
        if (_quitting)
        {
            return;
        }

        _quitting = true;
        try
        {
            if (ManagerInstance.IsRunning())
            {
                var closed = await ManagerInstance.TryCloseAsync();
                _log?.LogInformation("Quit: asked Manager to close ({Closed})", closed);
            }
        }
        catch (Exception ex)
        {
            _log?.LogWarning(ex, "Quit: closing Manager failed");
        }
        finally
        {
            _wallpaper?.Leave();
            GetTree().Quit();
        }
    }

    private static void PlaceDisplayWindow(bool windowed)
    {
        var window = ((SceneTree)Engine.GetMainLoop()).Root;
        window.Title = "Library Display";
        if (windowed)
        {
            window.Borderless = false;
            window.Size = new Vector2I(1600, 900);
            var screen = window.CurrentScreen;
            window.Position = DisplayServer.ScreenGetPosition(screen) + ((DisplayServer.ScreenGetSize(screen) - window.Size) / 2);
            return;
        }

        // Borderless over the chosen monitor (settings; default the first non-primary one, spec §6.1). Wallpaper
        // mode starts from here and then embeds the window behind the icons.
        var target = MonitorList.Resolve(AppServices.Settings) is { } monitor ? MonitorList.GodotScreenOf(monitor) : -1;
        if (target < 0)
        {
            target = DisplayServer.GetPrimaryScreen();
            for (var i = 0; i < DisplayServer.GetScreenCount(); i++)
            {
                if (i != DisplayServer.GetPrimaryScreen())
                {
                    target = i;
                    break;
                }
            }
        }

        window.Borderless = true;
        window.Position = DisplayServer.ScreenGetPosition(target);
        window.Size = DisplayServer.ScreenGetSize(target);
    }

    private void Fail(string message, Exception ex)
    {
        if (_log is not null)
        {
            _log.LogCritical(ex, "Startup failed: {Message}", message);
        }
        else
        {
            GD.PushError($"Startup failed before logging: {ex}");
        }

        if (AppServices.Arguments.Mode != AppMode.Screenshot)
        {
            OS.Alert(message, "Library Display");
        }

        GetTree().Quit(1);
    }
}

/// <summary>What the library scene should show first (Display defaults; screenshot scenarios override).</summary>
public sealed record LibraryOptions
{
    public MoodId? Mood { get; init; }

    /// <summary>Carousel unit to start on; negative counts from the end (−1 = last).</summary>
    public int StartUnit { get; init; }

    public string? StartGenre { get; init; }

    /// <summary>Start directly on the virtual To Be Read bookcase (unambiguous even if a user genre shares that name).</summary>
    public bool StartToBeRead { get; init; }

    /// <summary>Unit within <see cref="StartGenre"/> (multi-unit genres).</summary>
    public int StartUnitInGenre { get; init; }

    /// <summary>Close camera on the top shelves, for reading spine text in review shots.</summary>
    public bool Closeup { get; init; }

    /// <summary>Start in the focus view of the start unit (spec §12.4).</summary>
    public bool Focus { get; init; }

    /// <summary>Shelf pitches scrolled down in the focus view at start.</summary>
    public int FocusScroll { get; init; }
}
