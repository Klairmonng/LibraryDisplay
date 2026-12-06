using System.Globalization;
using Godot;
using LibraryDisplay.Core.Domain;
using LibraryDisplay.Core.Interaction;
using LibraryDisplay.Core.Layout;
using LibraryDisplay.Core.Search;
using LibraryDisplay.Core.Settings;
using LibraryDisplay.Core.Storage;
using LibraryDisplay.Game.App;
using LibraryDisplay.Game.Scene;
using Microsoft.Extensions.Logging;

namespace LibraryDisplay.Game.Tools;

/// <summary>
/// A screenshot scenario (spec В§9): which seeded library, mood and camera position to show.
/// Names: idle, mood-&lt;midnight|dusk|forest|ember|slate&gt;, last, multi, empty, closeup, unit-&lt;n&gt;, genre-&lt;name&gt;,
/// focus, focus-low, click-focus, drag-hold, drag, M3: hover, pull-mid, inspect, inspect-turned, open,
/// open-kindle, open-audio, search, travel, travel-arrive, and M7: style-&lt;classic|study|gothic|scifi|modern&gt;,
/// align-&lt;left|right|center&gt;, sort-title.
/// </summary>
public sealed record ScreenshotScenario(string Name, LibraryOptions Options)
{
    public MoodId? Mood => Options.Mood;

    public Func<AppSettings, AppSettings>? AdjustSettings { get; init; }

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
                "hover" or "pull-mid" or "inspect" or "inspect-turned" or "inspect-back" or "open" or "open-audio" => options with { StartGenre = "Classics", Focus = true },
                "inspect-paperback" or "open-kindle" or "search" => options with { StartGenre = "Fantasy", Focus = true },
                "tbr" => options with { StartToBeRead = true },
                "travel" or "travel-arrive" => options with { StartUnit = 0 },
                "style-classic" or "style-study" or "align-left" or "align-right" or "align-center" or "sort-title" => options with { StartGenre = "Classics" },
                "style-gothic" => options with { StartGenre = "Fantasy" },
                "style-scifi" => options with { StartGenre = "Science Fiction" },
                "style-modern" => options with { StartGenre = "Romance" },
                _ => options,
            };
        }

        return new ScreenshotScenario(name, options) { AdjustSettings = SettingsFor(name) };
    }

    private static Func<AppSettings, AppSettings>? SettingsFor(string name) => name switch
    {
        "style-classic" => s => s with { GlobalBookcaseStyle = BookcaseStyle.ClassicOak },
        "style-study" => s => s with { GlobalBookcaseStyle = BookcaseStyle.DarkStudy },
        "style-gothic" => s => s with { GlobalBookcaseStyle = BookcaseStyle.Gothic },
        "style-scifi" => s => s with { GlobalBookcaseStyle = BookcaseStyle.SciFi },
        "style-modern" => s => s with { GlobalBookcaseStyle = BookcaseStyle.Modern },
        "align-left" => s => s with { ShelfAlignment = ShelfAlignment.Left },
        "align-right" => s => s with { ShelfAlignment = ShelfAlignment.Right },
        "align-center" => s => s with { ShelfAlignment = ShelfAlignment.Center },
        "sort-title" => s => s with { ShelfSortOrder = ShelfSortOrder.Title, ShelfFillMode = ShelfFillMode.TopDown },
        _ => null,
    };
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
        List<long>? temporaryTbr = null;
        try
        {
            if (scenario.Name.StartsWith("drag", StringComparison.Ordinal))
            {
                ResetShelfOrder(log); // every run starts from colour order
            }

            if (scenario.Name == "tbr")
            {
                temporaryTbr = MarkSampleTbrBooks(log);
            }

            await scene.BuildAsync(scenario.Options);
            await PlayInteractionAsync(scene, scenario.Name, log);

            // Let shadows and late material swaps settle.
            for (var i = 0; i < 4; i++)
            {
                await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            }

            var image = GetViewport().GetTexture().GetImage();
            if (scenario.Name == "search" && scene.SearchBox.Visible)
            {
                // The pop-up is its own native window: paste it where it sits on a 1920Г—1080 Display.
                var popup = scene.SearchBox.GetTexture().GetImage();
                popup.Convert(image.GetFormat());
                image.BlitRect(popup, new Rect2I(Vector2I.Zero, popup.GetSize()), new Vector2I((OutputSize.X - popup.GetWidth()) / 2, 90));
            }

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
        finally
        {
            if (temporaryTbr is not null)
            {
                RestoreSampleTbrBooks(temporaryTbr);
            }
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
        else
        {
            await PlayBookInteractionAsync(scene, name, log);
        }
    }

    /// <summary>M3 scenarios: hover, pull out, inspect, turn, open, search and travel, all through the real input path.</summary>
    private async Task PlayBookInteractionAsync(LibraryScene scene, string name, ILogger log)
    {
        switch (name)
        {
            case "hover":
            {
                var book = await ShowBookAsync(scene, "Под игото");
                scene.PointerMove(scene.ScreenPointOf(book));
                await Wait(Timings.HoverSeconds + 0.1);
                log.LogInformation("HOVER book {Id}: hovered={Hovered}", book.Book.Id, scene.Hovered?.Book.Id);
                break;
            }

            case "pull-mid":
            {
                var book = await ShowBookAsync(scene, "Под игото");
                Click(scene, scene.ScreenPointOf(book));
                await Wait((Timings.TipSeconds + Timings.SlideSeconds) * 0.85);
                log.LogInformation("PULL book {Id}: state={State}", book.Book.Id, scene.Interaction.State);
                break;
            }

            case "inspect" or "inspect-turned" or "inspect-back" or "open":
            {
                var book = await InspectAsync(scene, "Под игото", log);
                if (name == "inspect-turned")
                {
                    await TurnBookAsync(scene, book, totalDelta: new Vector2(84, 36), steps: 6);
                }
                else if (name == "inspect-back")
                {
                    await TurnBookAsync(scene, book, totalDelta: new Vector2(366, 12), steps: 12);
                }
                else if (name == "open")
                {
                    await OpenAsync(scene, log);
                }

                break;
            }

            case "inspect-paperback":
            {
                var paperback = scene.Books.FirstOrDefault(b => b.Book.Format == BookFormat.Paperback)
                    ?? throw new InvalidOperationException("No paperback in the demo library");
                var book = await InspectAsync(scene, paperback.Book.Title, log);
                await TurnBookAsync(scene, book, totalDelta: new Vector2(72, 24), steps: 6);
                break;
            }

            case "open-kindle" or "open-audio":
            {
                await InspectAsync(scene, name == "open-kindle" ? "Mistborn" : "Анна Каренина", log);
                await OpenAsync(scene, log);
                break;
            }

            case "search":
                scene.OpenSearch();
                scene.SearchBox.TypeForTest("vazov");
                await Wait(0.3);
                log.LogInformation("SEARCH 'vazov': {Count} results: {Titles}", scene.SearchBox.Results.Count, string.Join(" | ", scene.SearchBox.Results.Select(r => r.Book?.Title ?? r.Genre.Name)));
                break;

            case "travel" or "travel-arrive":
            {
                scene.OpenSearch();
                scene.SearchBox.TypeForTest("steve jobs");
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                var from = scene.Rig.CurrentUnit;
                scene.SearchBox.PickForTest(0);
                if (name == "travel")
                {
                    await Wait(TravelPlanner.RushSeconds / 2); // mid-rush, with the bookcases streaming past
                    log.LogInformation("TRAVEL {Kind} from unit {From}: travelling={Travelling}", scene.Travel.Kind, from, scene.Travel.Travelling);
                }
                else
                {
                    var state = await WaitForStateAsync(scene, InteractionState.Inspecting, 6);
                    log.LogInformation("TRAVEL {Kind} from unit {From} arrived on unit {Unit}: state={State}, book={Book}", scene.Travel.Kind, from, scene.Rig.CurrentUnit, state, scene.Interaction.Current?.Book.Title);
                }

                break;
            }
        }
    }

    /// <summary>Focuses the book's bookcase and scrolls to its shelf.</summary>
    private async Task<BookNode> ShowBookAsync(LibraryScene scene, string title)
    {
        var book = scene.Books.FirstOrDefault(b => b.Book.Title == title)
            ?? throw new InvalidOperationException($"Book '{title}' not in the demo library");

        scene.Rig.GoTo(book.UnitIndex, animate: false);
        scene.Rig.Focus(book.UnitIndex, animate: false);
        scene.Rig.ShowHeight(scene.ShelfMiddle(book.Placement.Shelf), animate: false);
        await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
        return book;
    }

    private async Task<BookNode> InspectAsync(LibraryScene scene, string title, ILogger log)
    {
        var book = await ShowBookAsync(scene, title);
        Click(scene, scene.ScreenPointOf(book));
        var state = await WaitForStateAsync(scene, InteractionState.Inspecting, 3);
        log.LogInformation("INSPECT book {Id} '{Title}' ({Format}): state={State}", book.Book.Id, book.Book.Title, book.Book.Format, state);
        return book;
    }

    private async Task OpenAsync(LibraryScene scene, ILogger log)
    {
        scene.Interaction.ToggleOpen();
        var state = await WaitForStateAsync(scene, InteractionState.Open, 4);
        log.LogInformation("OPEN book {Id}: state={State}", scene.Interaction.Current?.Book.Id, state);
    }

    private static void Click(LibraryScene scene, Vector2 point)
    {
        scene.PointerDown(point);
        scene.PointerUp(point);
    }

    private async Task<InteractionState> WaitForStateAsync(LibraryScene scene, InteractionState wanted, double timeoutSeconds)
    {
        var started = Time.GetTicksMsec();
        while (scene.Interaction.State != wanted && Time.GetTicksMsec() - started < timeoutSeconds * 1000)
        {
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        }

        return scene.Interaction.State;
    }

    private async Task Wait(double seconds) =>
        await ToSignal(GetTree().CreateTimer(seconds), SceneTreeTimer.SignalName.Timeout);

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

    private async Task TurnBookAsync(LibraryScene scene, BookNode book, Vector2 totalDelta, int steps)
    {
        var from = scene.ScreenPointOf(book, 0.5f);
        scene.PointerDown(from);
        for (var i = 1; i <= steps; i++)
        {
            scene.PointerMove(from + (totalDelta * ((float)i / steps)));
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        }

        scene.PointerUp(from + totalDelta);
    }

    private static List<long> MarkSampleTbrBooks(ILogger log)
    {
        var repository = new BookRepository(AppServices.Database);
        var ids = repository.GetAll()
            .Where(b => b.ReadingStatus == ReadingStatus.Owned)
            .Take(5)
            .Select(b => b.Id)
            .ToList();
        foreach (var id in ids)
        {
            repository.SetReadingStatus(id, ReadingStatus.ToBeRead);
        }

        log.LogInformation("TBR scenario: marked {Count} books as To Be Read", ids.Count);
        return ids;
    }

    private static void RestoreSampleTbrBooks(List<long> ids)
    {
        var repository = new BookRepository(AppServices.Database);
        foreach (var id in ids)
        {
            repository.SetReadingStatus(id, ReadingStatus.Owned);
        }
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
