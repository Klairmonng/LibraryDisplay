using Godot;
using LibraryDisplay.Core.Domain;
using LibraryDisplay.Core.Infrastructure;
using LibraryDisplay.Core.Storage;
using LibraryDisplay.Game.Desktop;
using LibraryDisplay.Game.Manager;
using LibraryDisplay.Game.Scene;
using LibraryDisplay.Game.Tools;
using Microsoft.Extensions.Logging;

namespace LibraryDisplay.Game.App;

/// <summary>
/// Entry point (main scene root): parses arguments, starts logging, opens the library and routes to the Display,
/// screenshot mode or the M0 spike harness. Unexpected exceptions are caught here, logged and shown.
/// </summary>
public partial class Bootstrap : Node
{
    private ILogger? _log;
    private LibraryScene? _scene;
    private WallpaperSession? _wallpaper;

    public override async void _Ready()
    {
        var arguments = AppArguments.Parse(OS.GetCmdlineUserArgs());
        if (arguments.Mode == AppMode.Spike)
        {
            GetTree().CallDeferred(SceneTree.MethodName.ChangeSceneToFile, "res://scenes/spike.tscn");
            return;
        }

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
                    StartManager();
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
        PlaceDisplayWindow(DisplayPlacement.Choose(arguments, AppServices.Settings) == WindowPlacement.Windowed);
        Engine.MaxFps = AppServices.Settings.MaxFpsWhileAnimating;

        await RebuildSceneAsync(new LibraryOptions());
        _log?.LogInformation("Display ready: {Books} books in {Units} bookcase units", _scene!.BookCount, _scene.UnitCount);

        var link = new DisplayLink();
        AddChild(link);
        var hotkey = new SearchHotkey();
        AddChild(hotkey);
        hotkey.Setup(() => _scene, () => _wallpaper?.IsEmbedded == true);
        link.Setup(() => _scene, RebuildSceneAsync, () => _ = PlaceAsync(arguments), hotkey.Apply);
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
        AppServices.OpenLibrary(s => scenario.Mood is { } mood ? s with { Mood = mood } : s);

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

    /// <summary>The Manager window (spec §2.1): one per user; a second launch focuses the first.</summary>
    private void StartManager()
    {
        if (!ManagerInstance.TryAcquire())
        {
            _log?.LogInformation("Manager already running; focusing it: {Found}", ManagerInstance.FocusExisting());
            GetTree().Quit();
            return;
        }

        AppServices.OpenLibrary();
        var window = GetWindow();
        window.Title = ManagerInstance.WindowTitle;
        window.Borderless = false;
        window.MinSize = new Vector2I(1100, 700);
        var screen = DisplayServer.GetPrimaryScreen();
        var usable = DisplayServer.ScreenGetUsableRect(screen);
        window.Size = new Vector2I(Math.Min(1440, usable.Size.X - 40), Math.Min(920, usable.Size.Y - 40));
        window.Position = usable.Position + ((usable.Size - window.Size) / 2);
        Engine.MaxFps = 60;

        var root = new ManagerRoot();
        AddChild(root);
        root.Setup(offline: false);
        _log?.LogInformation("Manager ready: {Books} books, catalogue {Catalogue}", root.Context.Editor.Books.GetAll().Count,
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
            PlaceDisplayWindow(placement == WindowPlacement.Windowed);
            return;
        }

        var monitor = MonitorList.Resolve(AppServices.Settings, physical: true);
        if (monitor is null)
        {
            _log?.LogWarning("Wallpaper: no monitor found; staying a window");
            PlaceDisplayWindow(windowed: false);
            return;
        }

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

        await _wallpaper.EnterAsync(monitor.Bounds);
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

    /// <summary>Unit within <see cref="StartGenre"/> (multi-unit genres).</summary>
    public int StartUnitInGenre { get; init; }

    /// <summary>Close camera on the top shelves, for reading spine text in review shots.</summary>
    public bool Closeup { get; init; }

    /// <summary>Start in the focus view of the start unit (spec §12.4).</summary>
    public bool Focus { get; init; }

    /// <summary>Shelf pitches scrolled down in the focus view at start.</summary>
    public int FocusScroll { get; init; }
}
