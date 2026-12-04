using Godot;
using LibraryDisplay.Core.Domain;
using LibraryDisplay.Core.Infrastructure;
using LibraryDisplay.Core.Storage;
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
                case AppMode.Search:
                    _log.LogWarning("{Mode} arrives in a later milestone (M4/M3); nothing to show yet.", arguments.Mode);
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
            AppServices.Shutdown();
        }
    }

    private async Task StartDisplayAsync(AppArguments arguments)
    {
        AppServices.OpenLibrary();
        PlaceDisplayWindow(arguments);
        Engine.MaxFps = AppServices.Settings.MaxFpsWhileAnimating;

        var scene = new LibraryScene { Name = "LibraryScene" };
        AddChild(scene);
        await scene.BuildAsync(new LibraryOptions());
        _log?.LogInformation("Display ready: {Books} books in {Units} bookcase units", scene.BookCount, scene.UnitCount);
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

    private static void PlaceDisplayWindow(AppArguments arguments)
    {
        var window = ((SceneTree)Engine.GetMainLoop()).Root;
        window.Title = "Library Display";
        if (arguments.Windowed)
        {
            window.Borderless = false;
            window.Size = new Vector2I(1600, 900);
            var screen = window.CurrentScreen;
            window.Position = DisplayServer.ScreenGetPosition(screen) + ((DisplayServer.ScreenGetSize(screen) - window.Size) / 2);
            return;
        }

        // Until wallpaper embedding lands (M5): borderless over the secondary monitor when there is one.
        var target = 0;
        var primary = DisplayServer.GetPrimaryScreen();
        for (var i = 0; i < DisplayServer.GetScreenCount(); i++)
        {
            if (i != primary)
            {
                target = i;
                break;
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
