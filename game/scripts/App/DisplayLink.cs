using System.Collections.Concurrent;
using Godot;
using LibraryDisplay.Core.Ipc;
using LibraryDisplay.Core.Layout;
using LibraryDisplay.Core.Settings;
using LibraryDisplay.Core.Storage;
using LibraryDisplay.Game.Scene;
using Microsoft.Extensions.Logging;

namespace LibraryDisplay.Game.App;

/// <summary>
/// Applies the Manager's changes to the running Display (spec §2.4): the pipe thread queues messages, the main
/// thread handles them when the scene is idle (no book out, no trip, no drag, search closed). A mood change is
/// applied in place; library, genre, decoration and spine-text changes rebuild the scene on the same genre (a new
/// book: on its genre); a monitor change moves the window.
/// </summary>
public partial class DisplayLink : Node
{
    private readonly ConcurrentQueue<IpcMessage> _inbox = new();
    private ILogger _log = null!;
    private PipeServer? _server;
    private Func<LibraryScene?> _scene = null!;
    private Func<LibraryOptions, Task> _rebuild = null!;
    private Action _placeWindow = null!;
    private Action? _settingsApplied;
    private bool _rebuildPending;
    private long? _focusBook;
    private bool _busy;

    public void Setup(Func<LibraryScene?> scene, Func<LibraryOptions, Task> rebuild, Action placeWindow, Action? settingsApplied = null)
    {
        _settingsApplied = settingsApplied;
        _log = AppServices.Logger<DisplayLink>();
        _scene = scene;
        _rebuild = rebuild;
        _placeWindow = placeWindow;
        Name = "DisplayLink";
        ProcessMode = ProcessModeEnum.Always; // settings (e.g. pause on battery off) must apply while paused
        try
        {
            _server = new PipeServer(PipeNames.PipeName(PipeNames.CurrentUserSid()), _inbox.Enqueue, AppServices.Logger<PipeServer>());
            _server.Start();
            _log.LogInformation("Listening for the Manager");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            _log.LogWarning(ex, "Pipe server could not start; Manager changes appear on the next start");
        }
    }

    public override async void _Process(double delta)
    {
        if (_busy)
        {
            return;
        }

        while (_inbox.TryDequeue(out var message))
        {
            Handle(message);
        }

        if (!_rebuildPending || !SceneIdle() || GetTree().Paused) // rebuilding bakes spines: needs the render loop
        {
            return;
        }

        _busy = true;
        try
        {
            _rebuildPending = false;
            var options = OptionsForRebuild();
            _focusBook = null;
            await _rebuild(options);
        }
        catch (Exception ex)
        {
            _log.LogError(ex, "Rebuilding the library after a Manager change failed");
        }
        finally
        {
            _busy = false;
        }
    }

    public override void _ExitTree()
    {
        if (_server is not null)
        {
            _ = _server.DisposeAsync().AsTask();
            _server = null;
        }
    }

    private void Handle(IpcMessage message)
    {
        switch (message)
        {
            case LibraryChangedMessage changed:
                _rebuildPending = true;
                if (changed.Change == LibraryChange.Added)
                {
                    _focusBook = changed.BookId;
                }

                break;
            case GenresChangedMessage or LibraryReloadedMessage:
                _rebuildPending = true;
                break;
            case SettingsChangedMessage:
                ApplySettings();
                break;
        }
    }

    private void ApplySettings()
    {
        var store = AppServices.SettingsStore;
        if (store is null)
        {
            return;
        }

        var before = AppServices.Settings;
        var after = store.Load();
        AppServices.Settings = after;
        _log.LogInformation(
            "Settings changed: mood {Mood}, style {Style}, layout {Alignment}/{Fill}/{Sort}/{Direction}, decorations {Decorations} ({Categories}), spine {Spine}, monitor {Monitor}",
            after.Mood, after.GlobalBookcaseStyle, after.ShelfAlignment, after.ShelfFillMode, after.ShelfSortOrder, after.SortDirection,
            after.ShowDecorations, after.DecorationCategories, after.SpineTextDirection, after.MonitorDevice ?? "auto");

        var layoutChanged =
            after.ShowDecorations != before.ShowDecorations
            || after.DecorationCategories != before.DecorationCategories
            || after.SpineTextDirection != before.SpineTextDirection
            || after.ShelfAlignment != before.ShelfAlignment
            || after.ShelfFillMode != before.ShelfFillMode
            || after.ShelfSortOrder != before.ShelfSortOrder
            || after.SortDirection != before.SortDirection
            || after.GlobalBookcaseStyle != before.GlobalBookcaseStyle;

        if (layoutChanged)
        {
            _rebuildPending = true; // the rebuilt scene picks the mood up too
        }
        else if (after.Mood != before.Mood || after.CustomColor != before.CustomColor)
        {
            _scene()?.Mood.Apply(after.ResolveMood());
        }

        if (after.MonitorDevice != before.MonitorDevice || after.MonitorIndex != before.MonitorIndex || after.Mode != before.Mode)
        {
            _placeWindow();
        }

        Engine.MaxFps = after.MaxFpsWhileAnimating;
        _settingsApplied?.Invoke();
    }

    private bool SceneIdle()
    {
        var scene = _scene();
        return scene is null
            || (!scene.Interaction.BookOut && !scene.Interaction.Busy && !scene.Travel.Travelling && !scene.Dragging && !scene.SearchBox.Visible);
    }

    /// <summary>Stay on the genre being looked at; for a new book go to its genre (or virtual To Be Read).</summary>
    private LibraryOptions OptionsForRebuild()
    {
        var genres = new GenreRepository(AppServices.Database).GetAll();
        if (_focusBook is { } id && new BookRepository(AppServices.Database).Get(id) is { } book)
        {
            var sectionId = ShelfLayout.SectionGenreIdOf(book);
            if (sectionId == VirtualGenres.ToBeReadGenreId)
            {
                return new LibraryOptions { StartToBeRead = true };
            }

            if (genres.FirstOrDefault(g => g.Id == sectionId) is { } genre)
            {
                return new LibraryOptions { StartGenre = genre.Name };
            }
        }

        var scene = _scene();
        if (scene is null || scene.Carousel.Count == 0)
        {
            return new LibraryOptions();
        }

        var unit = scene.Carousel.Units[Math.Clamp(scene.Rig.CurrentUnit, 0, scene.Carousel.Count - 1)];
        if (unit.GenreId == VirtualGenres.ToBeReadGenreId)
        {
            return new LibraryOptions { StartToBeRead = true, StartUnitInGenre = unit.UnitInGenre, Focus = scene.Rig.Focused };
        }

        var current = genres.FirstOrDefault(g => g.Id == unit.GenreId);
        return current is null
            ? new LibraryOptions { StartUnit = scene.Rig.CurrentUnit }
            : new LibraryOptions { StartGenre = current.Name, StartUnitInGenre = unit.UnitInGenre, Focus = scene.Rig.Focused };
    }
}
