using System.Globalization;
using Godot;
using LibraryDisplay.Core.Domain;
using LibraryDisplay.Core.Storage;
using LibraryDisplay.Game.App;
using LibraryDisplay.Game.Scene;
using Microsoft.Extensions.Logging;

namespace LibraryDisplay.Game.Tools;

/// <summary>
/// A screenshot scenario (spec §9): which seeded library, mood and camera position to show.
/// Names: idle, mood-&lt;midnight|dusk|forest|ember|slate&gt;, last, multi, empty, closeup, unit-&lt;n&gt;, genre-&lt;name&gt;,
/// focus, focus-low, click-focus, drag-hold, drag.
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
                "focus" => options with { StartGenre = "Classics", Focus = true },
                "focus-low" => options with { StartGenre = "Classics", Focus = true, FocusScroll = 3 },
                "click-focus" => options with { StartGenre = "Fantasy" },
                "drag" or "drag-hold" => options with { StartGenre = "Fantasy", Focus = true, FocusScroll = 1 },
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
            if (scenario.Name.StartsWith("drag", StringComparison.Ordinal))
            {
                ResetShelfOrder(log); // every run starts from colour order
            }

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
                "SCREENSHOT {Scenario} -> {Path} ({Width}x{Height}); books={Books} units={Units} decorations={Decorations} spines baked={Baked} cached={Cached}",
                scenario.Name, path, image.GetWidth(), image.GetHeight(), scene.BookCount, scene.UnitCount, scene.DecorationCount, scene.SpinesBaked, scene.SpinesFromCache);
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
        else if (name == "click-focus")
        {
            // A click on a book in the overview zooms into that bookcase.
            await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
            var book = scene.Books.First(b => b.UnitIndex == scene.Rig.CurrentUnit && b.Placement.Shelf == 2);
            scene.PointerDown(scene.ScreenPointOf(book));
            scene.PointerUp(scene.ScreenPointOf(book));
            await ToSignal(GetTree().CreateTimer(Timings.FocusSeconds + 0.2), SceneTreeTimer.SignalName.Timeout);
            log.LogInformation("CLICK book {Id}: focused={Focused} on unit {Unit}", book.Book.Id, scene.Rig.Focused, scene.Rig.CurrentUnit);
        }
        else if (name.StartsWith("drag", StringComparison.Ordinal))
        {
            await DragAsync(scene, hold: name == "drag-hold", log);
        }
    }

    /// <summary>
    /// Drags the first book of the top shelf to just after the first book of the second shelf through the real pointer path
    /// (press, moves, release); "drag-hold" captures while the book is held over its new place.
    /// </summary>
    private async Task DragAsync(LibraryScene scene, bool hold, ILogger log)
    {
        await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
        var unit = scene.Rig.CurrentUnit;
        var book = scene.Books.Where(b => b.UnitIndex == unit && b.Placement.Shelf == 0).MinBy(b => b.Placement.XMm);
        var targets = scene.Books.Where(b => b.UnitIndex == unit && b.Placement.Shelf == 1).OrderBy(b => b.Placement.XMm).ToList();
        if (book is null || targets.Count == 0)
        {
            log.LogWarning("DRAG skipped: unit {Unit} lacks books on shelves 0 and 1", unit);
            return;
        }

        var between = targets[0].Placement.XMm + targets[0].Placement.ShelfThicknessMm + 1;
        var from = scene.ScreenPointOf(book, heightShare: 0.25f); // the lower part is on screen one shelf down
        var to = scene.ScreenPointOf(unit, shelf: 1, between, heightMm: 110);
        scene.PointerDown(from);
        const int steps = 8;
        for (var i = 1; i <= steps; i++)
        {
            scene.PointerMove(from.Lerp(to, (float)i / steps));
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        }

        log.LogInformation("DRAG book {Id} '{Title}' from {From} to {To}: dragging={Dragging}", book.Book.Id, book.Book.Title, from, to, scene.Dragging);
        if (hold)
        {
            return;
        }

        scene.PointerUp(to);
        await ToSignal(GetTree().CreateTimer(Timings.ShuffleSeconds + 0.25), SceneTreeTimer.SignalName.Timeout);
        log.LogInformation(
            "DROP book {Id}: now unit {Unit} shelf {Shelf} x={X:F0} mm; sort button shown={Shown}",
            book.Book.Id, book.UnitIndex, book.Placement.Shelf, book.Placement.XMm, scene.SortButton.Shown);
    }

    private static void ResetShelfOrder(ILogger log)
    {
        var repository = new ShelfOrderRepository(AppServices.Database);
        foreach (var genre in new GenreRepository(AppServices.Database).GetAll().Where(g => g.Order == GenreOrder.Manual))
        {
            repository.ResetGenre(genre.Id);
            log.LogInformation("Reset {Genre} to colour order", genre.Name);
        }
    }
}
