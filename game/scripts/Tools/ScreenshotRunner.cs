using System.Globalization;
using Godot;
using LibraryDisplay.Core.Domain;
using LibraryDisplay.Game.App;
using LibraryDisplay.Game.Scene;
using Microsoft.Extensions.Logging;

namespace LibraryDisplay.Game.Tools;

/// <summary>
/// A screenshot scenario (spec §9): which seeded library, mood and camera position to show.
/// Names: idle, mood-&lt;midnight|dusk|forest|ember|slate&gt;, last, multi, empty, closeup, unit-&lt;n&gt;, genre-&lt;name&gt;.
/// </summary>
public sealed record ScreenshotScenario(string Name, LibraryOptions Options)
{
    public MoodId? Mood => Options.Mood;

    public static ScreenshotScenario Parse(string name)
    {
        var options = new LibraryOptions();
        if (name.StartsWith("mood-", StringComparison.Ordinal) && Enum.TryParse<MoodId>(name[5..], ignoreCase: true, out var mood))
        {
            options = options with { Mood = mood };
        }
        else if (name.StartsWith("unit-", StringComparison.Ordinal) && int.TryParse(name[5..], NumberStyles.Integer, CultureInfo.InvariantCulture, out var unit))
        {
            options = options with { StartUnit = unit };
        }
        else if (name.StartsWith("genre-", StringComparison.Ordinal))
        {
            options = options with { StartGenre = name[6..] };
        }
        else
        {
            options = name switch
            {
                "last" => options with { StartUnit = -1 },
                "multi" => options with { StartGenre = "Fantasy", StartUnitInGenre = 1 },
                "closeup" => options with { StartGenre = "Classics", Closeup = true },
                _ => options,
            };
        }

        return new ScreenshotScenario(name, options);
    }
}

/// <summary>Builds the scene for a scenario, waits for spines and covers, saves one PNG and reports an exit code.</summary>
public partial class ScreenshotRunner : Node
{
    public static readonly Vector2I OutputSize = new(1920, 1080);

    public async Task<int> RunAsync(LibraryScene scene, ScreenshotScenario scenario, string? outPath)
    {
        ArgumentNullException.ThrowIfNull(scene);
        ArgumentNullException.ThrowIfNull(scenario);
        var log = AppServices.Logger<ScreenshotRunner>();
        OS.LowProcessorUsageMode = false;
        try
        {
            await scene.BuildAsync(scenario.Options);
            await PlayInteractionAsync(scene, scenario.Name, log);

            // Let shadows and late material swaps settle.
            for (var i = 0; i < 4; i++)
            {
                await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            }

            var image = GetViewport().GetTexture().GetImage();
            var path = Path.GetFullPath(outPath ?? Path.Combine("screenshots", scenario.Name + ".png"));
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var error = image.SavePng(path);
            if (error != Error.Ok)
            {
                log.LogError("Saving {Path} failed: {Error}", path, error);
                return 2;
            }

            log.LogInformation(
                "SCREENSHOT {Scenario} -> {Path} ({Width}x{Height}); books={Books} units={Units} spines baked={Baked} cached={Cached}",
                scenario.Name, path, image.GetWidth(), image.GetHeight(), scene.BookCount, scene.UnitCount, scene.SpinesBaked, scene.SpinesFromCache);
            return 0;
        }
        catch (Exception ex)
        {
            log.LogError(ex, "Screenshot {Scenario} failed", scenario.Name);
            return 1;
        }
    }

    /// <summary>
    /// Interaction scenarios drive the real input path: "click-sign" clicks the second genre sign through the
    /// same ray-cast a mouse click uses and waits for the glide; "glide" captures mid-way to the next unit.
    /// </summary>
    private async Task PlayInteractionAsync(LibraryScene scene, string name, ILogger log)
    {
        if (name == "click-sign")
        {
            var signs = scene.GetNode("Signs").GetChildren().OfType<GenreSign>().ToList();
            if (signs.Count < 2)
            {
                return;
            }

            await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
            var target = signs[1];
            var point = target.GlobalPosition + new Vector3(0, GenreSign.TotalHeight * 0.6f, 0);
            var screen = scene.Rig.Camera.UnprojectPosition(point);
            var settled = new TaskCompletionSource<int>();
            scene.Rig.Settled += unit => settled.TrySetResult(unit);
            var hit = scene.Pick(screen);
            var unit = await Task.WhenAny(settled.Task, Task.Delay(3000)) == settled.Task ? settled.Task.Result : -1;
            log.LogInformation("CLICK sign {Genre} at {Screen}: hit={Hit}, settled on unit {Unit}", target.Genre.Name, screen, hit, unit);
        }
        else if (name == "glide")
        {
            scene.Rig.Step(1);
            await ToSignal(GetTree().CreateTimer(0.12), SceneTreeTimer.SignalName.Timeout);
        }
    }
}
