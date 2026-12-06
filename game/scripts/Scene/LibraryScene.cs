using Godot;
using LibraryDisplay.Core.Domain;
using LibraryDisplay.Core.Interaction;
using LibraryDisplay.Core.Layout;
using LibraryDisplay.Core.Search;
using LibraryDisplay.Core.Storage;
using LibraryDisplay.Game.App;
using LibraryDisplay.Game.Interaction;
using LibraryDisplay.Game.Search;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging;

namespace LibraryDisplay.Game.Scene;

/// <summary>
/// The 3D library (architect data flow 1): loads books, genres and the owner's shelf order, asks Core for the
/// layout, decorations and carousel, builds bookcases, signs, books and decorations, then bakes spines. Handles the
/// overview ↔ focus view (spec §12.4), dragging a book to a new place (spec §12.3), and is the single input path
/// (ADR-003 SceneInput: event positions only) for book interaction (spec §3.6) and search travel (spec §3.8).
/// Godot code here renders Core's answers; the rules (layout, insertion, arrangement, interaction) live in Core.
/// </summary>
public partial class LibraryScene : Node3D, IBookShelfHost
{
    /// <summary>Hover lift (spec §3.6: ~3 mm).</summary>
    private const float HoverLift = 0.003f;

    /// <summary>Pointer travel before a press on a book becomes a drag.</summary>
    private const float DragThresholdPixels = 6f;

    /// <summary>How far a dragged book comes out towards the viewer (metres).</summary>
    private const float DragLift = 0.07f;

    /// <summary>Share of the screen height at the top/bottom edge where a held book scrolls the shelves.</summary>
    private const float DragEdgeShare = 0.08f;

    /// <summary>Units around the active bookcase that keep baked spine textures in GPU memory.</summary>
    private const int SpineLoadRadius = 2;

    /// <summary>Units beyond this distance release spine textures so 1,000+ books stay within the VRAM budget.</summary>
    private const int SpineEvictRadius = 3;

    private readonly List<BookNode> _books = [];
    private readonly Dictionary<long, BookNode> _nodesById = [];
    private readonly Dictionary<BookcaseStyle, Mesh> _bookcaseMeshes = [];
    private Mesh? _signPlaqueMesh;
    private List<Book> _bookData = [];
    private List<Genre> _genres = [];
    private IReadOnlyDictionary<long, ShelfSlot> _slots = new Dictionary<long, ShelfSlot>();
    private IReadOnlyList<GenreSection> _sections = [];
    private BookcaseUnitSpec _spec = null!;
    private ILogger _log = null!;
    private SceneMaterials _materials = null!;
    private FontLibrary _fonts = null!;
    private BookMeshFactory _meshes = null!;
    private DecorationModels _decorations = null!;
    private CanvasBaker _baker = null!;
    private SpineBaker _spines = null!;
    private CoverTextureCache _covers = null!;
    private CarouselModel _carousel = null!;
    private Node3D _bookcaseRoot = null!;
    private Node3D _signRoot = null!;
    private Node3D _bookRoot = null!;
    private Node3D _decorationRoot = null!;
    private HudButton _sortButton = null!;
    private string _sortButtonCaption = string.Empty;
    private MeshInstance3D _dropMarker = null!;
    private DragState? _drag;
    private InspectPress? _inspectPress;
    private BookNode? _hovered;
    private BookNode? _inspectedBackCover;
    private readonly Dictionary<BookNode, Tween> _hoverTweens = [];
    private PageRenderer _pages = null!;
    private InteractionController _interaction = null!;
    private TravelDirector _travel = null!;
    private SearchPopup _search = null!;
    private HudButton _searchButton = null!;
    private ulong _lastAutoScrollMs;
    private bool _built;
    private bool _disposed;
    private int _coverRequest;
    private int _spineRequest;

    public CarouselRig Rig { get; private set; } = null!;
    public MoodController Mood { get; private set; } = null!;

    public BackdropController Backdrop { get; private set; } = null!;
    public int BookCount => _books.Count;
    public int UnitCount => _carousel?.Count ?? 0;
    public IReadOnlyList<BookNode> Books => _books;
    public CarouselModel Carousel => _carousel;
    public BookcaseUnitSpec Spec => _spec;
    public int SpinesBaked => _spines?.Baked ?? 0;
    public int SpinesFromCache => _spines?.CacheHits ?? 0;
    public int DecorationCount => _decorationRoot?.GetChildCount() ?? 0;

    /// <summary>True while a book is being dragged.</summary>
    public bool Dragging => _drag?.Active == true;

    /// <summary>The "Sort by colour" button (shown in the focus view of a manually ordered genre).</summary>
    public HudButton SortButton => _sortButton;

    /// <summary>Pull-out / inspect / open / put back (spec §3.6).</summary>
    public InteractionController Interaction => _interaction;

    /// <summary>Search trips (spec §3.8).</summary>
    public TravelDirector Travel => _travel;

    /// <summary>The pop-up search box (spec §3.8).</summary>
    public SearchPopup SearchBox => _search;

    /// <summary>The book under the pointer in the focus view, if any.</summary>
    public BookNode? Hovered => _hovered;

    public Color Accent => Mood.Current.Accent.ToColor();

    public PageRenderer Pages => _pages;

    /// <summary>Builds the whole scene; completes when spines and nearby covers are on the books.</summary>
    public async Task BuildAsync(LibraryOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        _log = AppServices.Logger<LibraryScene>();
        var started = System.Diagnostics.Stopwatch.StartNew();
        _spec = AppServices.UnitSpec;
        var database = AppServices.Database;

        var (books, genres, slots) = await Task.Run(() => (
            new BookRepository(database).GetAll(),
            new GenreRepository(database).GetAll(),
            new ShelfOrderRepository(database).GetAll()));
        _bookData = [.. books];
        _genres = [.. genres];
        _slots = slots;
        _sections = ComputeSections();
        _carousel = new CarouselModel(_sections, _spec);
        foreach (var section in _sections.Where(s => s.Placements.Any(p => p.Scale < 1)))
        {
            _log.LogInformation("{Count} tall book(s) in {Genre} scaled down to fit the shelf", section.Placements.Count(p => p.Scale < 1), section.Genre.Name);
        }

        _materials = new SceneMaterials();
        _fonts = new FontLibrary();
        if (!_fonts.Bundled)
        {
            _log.LogInformation("Bundled fonts not found; using Windows fonts with Cyrillic (Segoe UI, Georgia)");
        }

        _meshes = new BookMeshFactory();
        _decorations = new DecorationModels(_materials);
        _baker = new CanvasBaker { Name = "CanvasBaker" };
        AddChild(_baker);
        _spines = new SpineBaker(_baker, _fonts, _materials.ClothNoise, AppServices.Paths.Spines, _log);
        _covers = new CoverTextureCache(_baker, _fonts, _materials.ClothNoise, AppServices.Paths, _log);

        var (environment, key, fill, rim) = BuildLights();
        _bookcaseRoot = AddRoot("Bookcases");
        _signRoot = AddRoot("Signs");
        _bookRoot = AddRoot("Books");
        _decorationRoot = AddRoot("Decorations");

        Rig = new CarouselRig();
        AddChild(Rig);
        var top = SceneUnits.M(_spec.TotalHeightMm) + GenreSign.TotalHeight;
        Rig.Setup(_carousel, bottom: -0.02f, top: top, _fonts.Serif, _fonts.Sans);
        Rig.ConfigureFocus(SceneUnits.M(_spec.OuterWidthMm + 28), SceneUnits.M(_spec.ShelfClearHeightMm + _spec.ShelfBoardMm));
        if (options.Closeup)
        {
            Rig.UseCloseup(SceneUnits.M(_spec.ShelfFloorMm(0) + (_spec.ShelfClearHeightMm / 2)), visibleHeight: 0.42f);
        }

        _sortButtonCaption = SortButtonCaption();
        _sortButton = Rig.AddButton("SortByColour", _sortButtonCaption, HudCorner.TopRight, SortFocusedGenreByColour);
        _searchButton = Rig.AddButton("Find", "Find a book…", HudCorner.BottomRight, OpenSearch);
        _pages = new PageRenderer(_baker, _fonts, _materials.ClothNoise);

        BuildBookcases();
        BuildSigns();
        BuildBooks();
        BuildDecorations();
        _dropMarker = BuildDropMarker();

        var vignette = BuildOverlay();
        Backdrop = new BackdropController();
        AddChild(Backdrop);
        Backdrop.Setup(Rig.Camera, environment, vignette);
        Mood = new MoodController(environment, key, fill, rim, vignette, Rig, Backdrop);
        Mood.Apply(options.Mood is { } moodId
            ? Moods.Resolve(moodId, AppServices.Settings.CustomColor)
            : AppServices.Settings.ResolveMood());

        _interaction = new InteractionController();
        AddChild(_interaction);
        _interaction.Setup(this);
        _interaction.StateChanged += OnInteractionStateChanged;
        _travel = new TravelDirector();
        AddChild(_travel);
        _search = new SearchPopup();
        AddChild(_search);
        _search.Setup(QueryLibrary, _fonts);
        _search.Picked += OnSearchPicked;

        if (_carousel.Count == 0)
        {
            BuildEmptyState();
        }

        Rig.GoTo(StartUnit(options), animate: false);
        if (options.Focus)
        {
            Rig.Focus(Rig.CurrentUnit, animate: false);
            Rig.Scroll(options.FocusScroll, animate: false);
        }

        await RefreshSpinesAsync(Rig.CurrentUnit);
        await RefreshCoversAsync(Rig.CurrentUnit);
        Rig.Settled += OnSettled;
        Rig.FocusChanged += _ => UpdateButtons();
        UpdateButtons();
        _built = true;
        _log.LogInformation(
            "Scene built in {Ms} ms: {Books} books, {Units} units, {Decorations} decorations ({Models} models), {BookModels} book meshes, spines baked {Baked} / cached {Cached}",
            started.ElapsedMilliseconds, _books.Count, _carousel.Count, DecorationCount, _decorations.CachedModels, _meshes.CachedModels, _spines.Baked, _spines.CacheHits);
        MemoryReport.Log(_log);
    }

    // ── Input ───────────────────────────────────────────────────────────────────────────────────────────────

    public override void _UnhandledInput(InputEvent @event)
    {
        if (!_built)
        {
            return;
        }

        var handled = true;
        switch (@event)
        {
            case InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.WheelDown }:
                Wheel(1);
                break;
            case InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.WheelUp }:
                Wheel(-1);
                break;
            case InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Right } when _interaction.BookOut:
                _inspectPress = null;
                _interaction.PutBack();
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.Right } when Rig.Locked:
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.Left } button:
                if (button.Pressed)
                {
                    PointerDown(button.Position);
                }
                else
                {
                    PointerUp(button.Position);
                }

                break;
            case InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Right }:
                CancelDrag();
                Rig.Unfocus();
                break;
            case InputEventMouseMotion motion:
                PointerMove(motion.Position);
                handled = _drag is not null || _inspectPress is not null;
                break;
            case InputEventKey { Pressed: true } key:
                handled = HandleKey(key);
                break;
            default:
                handled = false;
                break;
        }

        if (handled)
        {
            GetViewport().SetInputAsHandled();
        }
    }

    /// <summary>
    /// Left press: arrows, buttons and signs first; in the overview a press on a bookcase focuses it; in the focus
    /// view a press on a book may become a drag, a press on a neighbouring bookcase focuses that one.
    /// </summary>
    public void PointerDown(Vector2 screen)
    {
        if (_interaction.Busy)
        {
            return; // animations and search trips ignore clicks (no queued actions)
        }

        if (_interaction.BookOut)
        {
            // Inspecting: the panel buttons, else a press that turns the book or (released in place) clicks away.
            if (!Pick(screen, hudOnly: true))
            {
                _inspectPress = new InspectPress(screen);
            }

            return;
        }

        ClearHover(snap: true);
        if (Pick(screen) || LocateScreen(screen) is not { } hit)
        {
            return;
        }

        if (!Rig.Focused || hit.Unit != Rig.CurrentUnit)
        {
            Rig.Focus(hit.Unit);
            return;
        }

        if (hit.Shelf is { } shelf && BookAt(hit.Unit, shelf, hit.LocalXMm, hit.YMm) is { } book)
        {
            _drag = new DragState(book, screen, book.Position - hit.Point, book.Position);
        }
    }

    public void PointerMove(Vector2 screen)
    {
        if (_inspectPress is { } press)
        {
            if (!press.Active && screen.DistanceTo(press.PressedAt) < DragThresholdPixels)
            {
                return;
            }

            press.Active = true;
            _interaction.Turn(screen - press.Last);
            press.Last = screen;
            return;
        }

        if (_drag is null)
        {
            UpdateHover(screen);
            return;
        }

        if (!_drag.Active)
        {
            if (ShelfLayout.SectionGenreIdOf(_drag.Book.Book) == VirtualGenres.ToBeReadGenreId)
            {
                return; // virtual To Be Read shelf cannot be manually reordered; plain click still pulls out
            }

            if (screen.DistanceTo(_drag.PressedAt) < DragThresholdPixels)
            {
                return;
            }

            _drag.Active = true;
            _log.LogDebug("Dragging book {Id}", _drag.Book.Book.Id);
        }

        AutoScrollAtEdge(screen);
        if (PointOnShelfPlane(screen) is not { } point)
        {
            return;
        }

        var held = point + _drag.GrabOffset;
        _drag.Book.Position = new Vector3(held.X, held.Y, _drag.Home.Z + DragLift);
        UpdateDropTarget(point);
    }

    /// <summary>Releases a drag (the book takes its new place, saved, or slides back) or completes a click.</summary>
    public void PointerUp(Vector2 screen)
    {
        if (_inspectPress is { } press)
        {
            _inspectPress = null;
            if (press.Active || _interaction.Hits(screen))
            {
                return;
            }

            // Clicking another book of this bookcase swaps books; anything else puts the book back.
            if (LocateScreen(screen) is { Shelf: { } shelf } hit && hit.Unit == Rig.CurrentUnit
                && BookAt(hit.Unit, shelf, hit.LocalXMm, hit.YMm) is { } other && other != _interaction.Current)
            {
                _interaction.ClickBook(other);
            }
            else
            {
                _interaction.PutBack();
            }

            return;
        }

        var drag = _drag;
        if (drag is null)
        {
            return;
        }

        if (drag.Active && PointOnShelfPlane(screen) is { } point)
        {
            UpdateDropTarget(point);
        }

        _drag = null;
        _dropMarker.Visible = false;
        if (drag.Active)
        {
            Drop(drag);
        }
        else
        {
            _interaction.ClickBook(drag.Book); // a plain click pulls the book out (spec §3.6)
        }
    }

    /// <summary>
    /// Ray-casts from the camera through a screen point and runs the nearest click target; with
    /// <paramref name="hudOnly"/> only camera-fixed buttons count (while a book is in hand).
    /// </summary>
    public bool Pick(Vector2 screenPosition, bool hudOnly = false)
    {
        var camera = Rig.Camera;
        var from = camera.ProjectRayOrigin(screenPosition);
        var to = from + (camera.ProjectRayNormal(screenPosition) * 50f);
        var query = PhysicsRayQueryParameters3D.Create(from, to);
        query.CollideWithAreas = true;
        query.CollideWithBodies = false;
        var hit = GetWorld3D().DirectSpaceState.IntersectRay(query);
        if (hit.Count > 0 && hit["collider"].AsGodotObject() is ClickTarget target && (!hudOnly || target.GetParent() is HudButton))
        {
            target.Clicked?.Invoke();
            return true;
        }

        return false;
    }

    /// <summary>Where a book's spine centre is on screen (screenshot scenarios drive the pointer with it).</summary>
    public Vector2 ScreenPointOf(BookNode book, float heightShare = 0.5f)
    {
        ArgumentNullException.ThrowIfNull(book);
        var height = SceneUnits.M(book.Placement.Size.HeightMm * book.Placement.Scale);
        return Rig.Camera.UnprojectPosition(book.GlobalPosition + new Vector3(0, height * heightShare, 0));
    }

    /// <summary>Screen point of a place on a shelf of a carousel unit (millimetres from the inner left).</summary>
    public Vector2 ScreenPointOf(int unit, int shelf, double localXMm, double heightMm = 120)
    {
        var x = SceneUnits.M(_carousel.CenterOf(unit) - (_spec.InnerWidthMm / 2) + localXMm);
        var y = SceneUnits.M(_spec.ShelfFloorMm(shelf) + heightMm);
        return Rig.Camera.UnprojectPosition(new Vector3(x, y, -SceneUnits.M(_spec.SpineInsetMm)));
    }

    /// <summary>Height (metres) of the middle of a shelf's clear space.</summary>
    public float ShelfMiddle(int shelf) => SceneUnits.M(_spec.ShelfFloorMm(shelf) + (_spec.ShelfClearHeightMm / 2));

    private void Wheel(int direction)
    {
        if (Rig.Locked)
        {
            return;
        }

        if (Rig.Focused)
        {
            Rig.Scroll(direction);
        }
        else
        {
            Rig.Step(direction);
        }
    }

    private bool HandleKey(InputEventKey @event)
    {
        var key = @event.Keycode;
        if ((key == Godot.Key.F && @event.CtrlPressed && !@event.AltPressed) || key == Godot.Key.Slash || @event.Unicode == '/')
        {
            OpenSearch();
            return true;
        }

        if (Rig.Locked)
        {
            if (key == Godot.Key.Escape)
            {
                _interaction.PutBack();
            }

            return true; // the carousel stays put while a book is out or a trip runs
        }

        switch (key)
        {
            case Godot.Key.Right:
                Rig.Step(1);
                return true;
            case Godot.Key.Left:
                Rig.Step(-1);
                return true;
            case Godot.Key.Down when Rig.Focused:
                Rig.Scroll(1);
                return true;
            case Godot.Key.Up when Rig.Focused:
                Rig.Scroll(-1);
                return true;
            case Godot.Key.Enter or Godot.Key.KpEnter when !Rig.Focused && _carousel.Count > 0:
                Rig.Focus(Rig.CurrentUnit);
                return true;
            case Godot.Key.Escape:
                CancelDrag();
                Rig.Unfocus();
                return true;
            default:
                return false;
        }
    }

    // ── Hover (spec §3.6) ──────────────────────────────────────────────────────────────────────────────────

    /// <summary>A press while a book is in hand: a drag turns it, a release in place is a click.</summary>
    private sealed class InspectPress(Vector2 pressedAt)
    {
        public Vector2 PressedAt { get; } = pressedAt;
        public Vector2 Last { get; set; } = pressedAt;
        public bool Active { get; set; }
    }

    /// <summary>In the focus view the book under the pointer lifts ~3 mm and glows in the mood's accent.</summary>
    private void UpdateHover(Vector2 screen)
    {
        BookNode? book = null;
        if (Rig.Focused && !Rig.Locked && !_interaction.BookOut
            && LocateScreen(screen) is { Shelf: { } shelf } hit && hit.Unit == Rig.CurrentUnit)
        {
            book = BookAt(hit.Unit, shelf, hit.LocalXMm, hit.YMm);
        }

        if (book == _hovered)
        {
            return;
        }

        ClearHover(snap: false);
        if (book is null)
        {
            return;
        }

        _hovered = book;
        book.SetGlow(new Color(Accent, 0.9f));
        HoverTo(book, HomePosition(book) + new Vector3(0, HoverLift, 0));
    }

    private void ClearHover(bool snap)
    {
        if (_hovered is not { } book)
        {
            return;
        }

        _hovered = null;
        book.SetGlow(null);
        if (snap)
        {
            KillHoverTween(book);
            book.Position = HomePosition(book);
        }
        else
        {
            HoverTo(book, HomePosition(book));
        }
    }

    private void HoverTo(BookNode book, Vector3 position)
    {
        KillHoverTween(book);
        var tween = CreateTween();
        tween.TweenProperty(book, "position", position, Timings.HoverSeconds).SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.Out);
        tween.Finished += () => _hoverTweens.Remove(book);
        _hoverTweens[book] = tween;
    }

    private void KillHoverTween(BookNode book)
    {
        if (_hoverTweens.Remove(book, out var tween))
        {
            tween.Kill();
        }
    }

    // ── Shelf host for the interaction controller ──────────────────────────────────────────────────────────

    public Transform3D HomeTransform(BookNode book)
    {
        ArgumentNullException.ThrowIfNull(book);
        return new Transform3D(Basis.Identity.Scaled(Vector3.One * (float)book.Placement.Scale), HomePosition(book));
    }

    public override void _ExitTree()
    {
        _disposed = true;
        _inspectedBackCover = null;
        _covers?.Dispose();
        _meshes?.Dispose();
        _materials?.Dispose();
        _fonts?.Dispose();
        foreach (var mesh in _bookcaseMeshes.Values)
        {
            mesh.Dispose();
        }

        _bookcaseMeshes.Clear();
        _signPlaqueMesh?.Dispose();
        _signPlaqueMesh = null;
    }

    public async Task EnsureCoverAsync(BookNode book)
    {
        ArgumentNullException.ThrowIfNull(book);
        if (_disposed || !IsInstanceValid(this))
        {
            return;
        }

        if (!book.HasSpineTexture)
        {
            await _spines.BakeAsync([book], AppServices.Settings.SpineTextDirection, (node, texture) =>
            {
                if (!_disposed && GodotObject.IsInstanceValid(node))
                {
                    node.SetSpineTexture(texture, _materials);
                }
                else
                {
                    texture.Dispose();
                }
            });
        }

        if (_disposed || !IsInstanceValid(this))
        {
            return;
        }

        if (!book.HasCoverTexture)
        {
            var textures = await _covers.GetManyAsync([book.Book]);
            if (_disposed || !IsInstanceValid(this))
            {
                return;
            }

            if (textures.Count > 0 && GodotObject.IsInstanceValid(book))
            {
                book.SetCoverTexture(textures[0], _materials);
            }
        }

        if (book.Book.Format == BookFormat.Ebook)
        {
            return;
        }

        if (_inspectedBackCover is { } previous && previous != book && GodotObject.IsInstanceValid(previous))
        {
            previous.ClearBackCoverTexture(_materials);
        }

        _inspectedBackCover = book;
        if (!book.HasBackCoverTexture)
        {
            Texture2D backTexture;
            try
            {
                backTexture = await _covers.GetBackCoverAsync(book.Book);
            }
            catch (ObjectDisposedException)
            {
                return;
            }

            if (!_disposed && IsInstanceValid(this) && _inspectedBackCover == book && GodotObject.IsInstanceValid(book))
            {
                book.SetBackCoverTexture(backTexture, _materials);
            }
        }
    }

    private void OnInteractionStateChanged(InteractionState state)
    {
        if (state == InteractionState.Idle && _inspectedBackCover is { } previous)
        {
            if (GodotObject.IsInstanceValid(previous))
            {
                previous.ClearBackCoverTexture(_materials);
            }

            _inspectedBackCover = null;
        }

        UpdateButtons();
    }

    public SummaryPage PageFor(Book book) => SummaryPage.For(book, _genres.Find(g => g.Id == book.GenreId)?.Name);

    public BookNode? BookById(long id) => _nodesById.GetValueOrDefault(id);

    // ── Search and travel (spec §3.8) ──────────────────────────────────────────────────────────────────────

    /// <summary>Opens the pop-up search box at the top-centre of the Display window.</summary>
    public void OpenSearch() => OpenSearch(null);

    /// <summary>
    /// Opens the pop-up search box at the top-centre of <paramref name="area"/> (screen pixels; default the Display
    /// window). Wallpaper mode passes its monitor, because an embedded window has no screen position of its own.
    /// </summary>
    /// <returns>False when a book animation or trip is running (no queued actions).</returns>
    public bool OpenSearch(Rect2I? area)
    {
        if (_carousel.Count == 0 || _interaction.Busy)
        {
            return false;
        }

        ClearHover(snap: false);
        var window = GetWindow();
        _search.SetAccent(Accent);
        _search.Open(area ?? new Rect2I(window.Position, window.Size));
        return true;
    }

    /// <summary>Only genres with books are on screen (including virtual To Be Read when non-empty).</summary>
    private IReadOnlyList<SearchResult> QueryLibrary(string text)
    {
        var visible = _genres.Where(g => _carousel.FirstUnitOf(g.Id) is not null).ToList();
        if (_carousel.FirstUnitOf(VirtualGenres.ToBeReadGenreId) is not null)
        {
            visible.Add(VirtualGenres.ToBeRead);
        }

        return LibrarySearch.Query(text, _bookData, visible);
    }

    private void OnSearchPicked(SearchResult result)
    {
        BookNode? book = result.Book is { } picked ? BookById(picked.Id) : null;
        var target = book?.UnitIndex ?? _carousel.FirstUnitOf(result.Genre.Id) ?? Rig.CurrentUnit;
        _log.LogInformation("Search picked {What} '{Name}' in unit {Unit}", book is null ? "genre" : "book", book?.Book.Title ?? result.Genre.Name, target);
        ClearHover(snap: true);
        CancelDrag();
        _interaction.RequestTravel(() => _ = TravelSafeAsync(target, book, result.Genre.Id));
    }

    private async Task TravelSafeAsync(int target, BookNode? book, long genreId)
    {
        try
        {
            await TravelAsync(target, book, genreId);
        }
        catch (Exception ex)
        {
            _log.LogError(ex, "Search travel to unit {Unit} failed", target);
            _interaction.Arrive(null);
        }
    }

    /// <summary>Glide or rush to the target; a book then glows and is pulled out, a genre's sign glows.</summary>
    private async Task TravelAsync(int target, BookNode? book, long genreId)
    {
        await _travel.RunAsync(target, _carousel, Rig);
        if (book is not null)
        {
            if (!Rig.Focused)
            {
                Rig.Focus(target);
            }

            Rig.ShowHeight(ShelfMiddle(book.Placement.Shelf));
            await Wait(Timings.FocusSeconds);
            book.SetGlow(new Color(Accent, 0.95f));
            await Wait(Timings.ArrivalGlowSeconds);
            book.SetGlow(null);
            _interaction.Arrive(book);
            return;
        }

        Rig.Unfocus();
        if (_signRoot.GetChildren().OfType<GenreSign>().FirstOrDefault(s => s.Genre.Id == genreId) is { } sign)
        {
            sign.Glow(Accent, Timings.SignGlowSeconds);
        }

        _interaction.Arrive(null);
    }

    private async Task Wait(double seconds) =>
        await ToSignal(GetTree().CreateTimer(seconds), SceneTreeTimer.SignalName.Timeout);

    // ── Picking (screen → shelf) ────────────────────────────────────────────────────────────────────────────

    /// <summary>A point on the plane of the spines, with the unit, shelf and position along the shelf there.</summary>
    private readonly record struct ShelfHit(Vector3 Point, int Unit, int? Shelf, double LocalXMm, double YMm);

    private Vector3? PointOnShelfPlane(Vector2 screen)
    {
        var camera = Rig.Camera;
        var from = camera.ProjectRayOrigin(screen);
        var direction = camera.ProjectRayNormal(screen);
        var planeZ = -SceneUnits.M(_spec.SpineInsetMm);
        if (Mathf.Abs(direction.Z) < 1e-5f)
        {
            return null;
        }

        var t = (planeZ - from.Z) / direction.Z;
        return t > 0 ? from + (direction * t) : null;
    }

    private ShelfHit? LocateScreen(Vector2 screen) => PointOnShelfPlane(screen) is { } point ? Locate(point) : null;

    private ShelfHit? Locate(Vector3 point)
    {
        var xMm = point.X * 1000.0;
        var yMm = point.Y * 1000.0;
        if (_carousel.UnitAt(xMm) is not { } unit || yMm < 0 || yMm > _spec.TotalHeightMm)
        {
            return null;
        }

        var local = xMm - _carousel.CenterOf(unit) + (_spec.InnerWidthMm / 2);
        return new ShelfHit(point, unit, _spec.ShelfAt(yMm), local, yMm);
    }

    private BookNode? BookAt(int unit, int shelf, double localXMm, double yMm) =>
        _books.FirstOrDefault(b =>
            b.UnitIndex == unit
            && b.Placement.Shelf == shelf
            && localXMm >= b.Placement.XMm - 1
            && localXMm <= b.Placement.XMm + b.Placement.ShelfThicknessMm + 1
            && yMm <= _spec.ShelfFloorMm(shelf) + (b.Placement.Size.HeightMm * b.Placement.Scale));

    // ── Drag and drop (spec §12.3) ──────────────────────────────────────────────────────────────────────────

    private sealed class DragState(BookNode book, Vector2 pressedAt, Vector3 grabOffset, Vector3 home)
    {
        public BookNode Book { get; } = book;
        public Vector2 PressedAt { get; } = pressedAt;
        public Vector3 GrabOffset { get; } = grabOffset;
        public Vector3 Home { get; } = home;
        public bool Active { get; set; }

        /// <summary>Carousel unit, shelf and insertion index under the pointer, or null when the book cannot go there.</summary>
        public (int Unit, int Shelf, int Index)? Target { get; set; }
    }

    /// <summary>Only shelves of the book's own genre accept it; the marker shows where it would go.</summary>
    private void UpdateDropTarget(Vector3 point)
    {
        if (_drag is null)
        {
            return;
        }

        var book = _drag.Book;
        var sectionGenreId = ShelfLayout.SectionGenreIdOf(book.Book);
        if (sectionGenreId == VirtualGenres.ToBeReadGenreId
            || Locate(point) is not { Shelf: { } shelf } hit
            || _carousel.Units[hit.Unit].GenreId != sectionGenreId)
        {
            _drag.Target = null;
            _dropMarker.Visible = false;
            return;
        }

        var shelfBooks = _books
            .Where(b => b.UnitIndex == hit.Unit && b.Placement.Shelf == shelf && b != book)
            .Select(b => b.Placement)
            .OrderBy(p => p.XMm)
            .ToList();
        var index = ManualArrangement.InsertionIndex(shelfBooks, hit.LocalXMm, book.Book.Id);
        _drag.Target = (hit.Unit, shelf, index);

        double markerX;
        if (index < shelfBooks.Count)
        {
            markerX = shelfBooks[index].XMm - 3;
        }
        else if (shelfBooks.Count > 0)
        {
            markerX = shelfBooks[^1].XMm + shelfBooks[^1].ShelfThicknessMm + 3;
        }
        else
        {
            markerX = Math.Clamp(hit.LocalXMm, 10, _spec.InnerWidthMm - 10);
        }

        _dropMarker.Position = new Vector3(
            SceneUnits.M(_carousel.CenterOf(hit.Unit) - (_spec.InnerWidthMm / 2) + markerX),
            SceneUnits.M(_spec.ShelfFloorMm(shelf) + (_spec.ShelfClearHeightMm * 0.4)),
            0.012f);
        _dropMarker.Visible = true;
    }

    private void Drop(DragState drag)
    {
        var book = drag.Book;
        var genreId = ShelfLayout.SectionGenreIdOf(book.Book);
        if (genreId == VirtualGenres.ToBeReadGenreId
            || drag.Target is not { } target
            || _sections.FirstOrDefault(s => s.Genre.Id == genreId) is not { } section)
        {
            SlideHome(book);
            return;
        }

        var current = ManualArrangement.FromPlacements(section.Placements, _spec.ShelfCount);
        var slot = ManualArrangement.SlotOf(_carousel.Units[target.Unit].UnitInGenre, target.Shelf, _spec.ShelfCount);
        var moved = ManualArrangement.Move(current, book.Book.Id, slot, target.Index);
        if (ManualArrangement.SameAs(current, moved))
        {
            SlideHome(book);
            return;
        }

        try
        {
            var repository = new ShelfOrderRepository(AppServices.Database);
            repository.SaveGenre(genreId, moved);
            _slots = repository.GetAll();
        }
        catch (Exception ex) when (ex is SqliteException or InvalidOperationException)
        {
            _log.LogError(ex, "Saving the shelf order of genre {Genre} failed", genreId);
            SlideHome(book);
            return;
        }

        SetGenreOrder(genreId, GenreOrder.Manual);
        _log.LogInformation(
            "Moved book {Id} in {Genre} to unit {Unit}, shelf {Shelf}, position {Index}; genre now in manual order",
            book.Book.Id, section.Genre.Name, _carousel.Units[target.Unit].UnitInGenre, target.Shelf, target.Index);
        Relayout(animate: true);
    }

    private void CancelDrag()
    {
        if (_drag is { } drag)
        {
            _drag = null;
            _dropMarker.Visible = false;
            if (drag.Active)
            {
                SlideHome(drag.Book);
            }
        }
    }

    private void SlideHome(BookNode book) =>
        CreateTween().TweenProperty(book, "position", HomePosition(book), Timings.ShuffleSeconds)
            .SetTrans(Tween.TransitionType.Cubic)
            .SetEase(Tween.EaseType.Out);

    /// <summary>Holding a book near the top or bottom edge scrolls the shelves (one pitch per pause).</summary>
    private void AutoScrollAtEdge(Vector2 screen)
    {
        var height = GetViewport().GetVisibleRect().Size.Y;
        var direction = screen.Y < height * DragEdgeShare ? -1 : screen.Y > height * (1 - DragEdgeShare) ? 1 : 0;
        var now = Time.GetTicksMsec();
        if (direction != 0 && now - _lastAutoScrollMs > Timings.DragAutoScrollSeconds * 1000 && Rig.Scroll(direction))
        {
            _lastAutoScrollMs = now;
        }
    }

    /// <summary>"Sort by colour": the focused genre forgets the owner's arrangement and goes back to rainbow order.</summary>
    private void SortFocusedGenreByColour()
    {
        if (_carousel.Count == 0)
        {
            return;
        }

        var genreId = _carousel.Units[Rig.CurrentUnit].GenreId;
        if (genreId == VirtualGenres.ToBeReadGenreId)
        {
            return;
        }
        try
        {
            var repository = new ShelfOrderRepository(AppServices.Database);
            repository.ResetGenre(genreId);
            _slots = repository.GetAll();
        }
        catch (Exception ex) when (ex is SqliteException or InvalidOperationException)
        {
            _log.LogError(ex, "Resetting the shelf order of genre {Genre} failed", genreId);
            return;
        }

        SetGenreOrder(genreId, GenreOrder.Rainbow);
        _log.LogInformation("Genre {Genre} back in colour order", genreId);
        Relayout(animate: true);
    }

    private void SetGenreOrder(long genreId, GenreOrder order)
    {
        var index = _genres.FindIndex(g => g.Id == genreId);
        if (index >= 0)
        {
            _genres[index] = _genres[index] with { Order = order };
        }
    }

    /// <summary>"Sort by colour" / "Reset shelf order" (focus view of a manual genre) and "Find a book…" hide while a book is out or a trip runs.</summary>
    private void UpdateButtons()
    {
        var caption = SortButtonCaption();
        if (_sortButtonCaption != caption)
        {
            var oldWidth = _sortButton.PanelSize.X;
            _sortButton.SetText(caption);
            _sortButton.Position += new Vector3((oldWidth - _sortButton.PanelSize.X) / 2, 0, 0);
            _sortButtonCaption = caption;
        }

        var genre = _carousel.Count > 0 ? _genres.Find(g => g.Id == _carousel.Units[Rig.CurrentUnit].GenreId) : null;
        _sortButton.SetShown(Rig.Focused && !Rig.Locked && genre?.Order == GenreOrder.Manual);
        _searchButton.SetShown(_carousel.Count > 0 && !Rig.Locked);
    }

    private static string SortButtonCaption() =>
        AppServices.Settings.ShelfSortOrder == ShelfSortOrder.Rainbow ? "Sort by colour" : "Reset shelf order";

    // ── Layout ──────────────────────────────────────────────────────────────────────────────────────────────

    private IReadOnlyList<GenreSection> ComputeSections() =>
        ShelfLayout.ComputeLibrary(_bookData, _genres, _spec, AppServices.Settings.ToLayoutOptions(), _slots);

    /// <summary>
    /// Recomputes the layout after the arrangement changed. Books slide to their new places; if a genre gained or
    /// lost a unit or its style changed, bookcases and signs are rebuilt and the camera stays on the same genre unit.
    /// </summary>
    private void Relayout(bool animate)
    {
        ClearHover(snap: true);
        var before = _carousel.Units.Select(u => (u.GenreId, u.UnitInGenre)).ToList();
        var beforeStyles = _sections.Select(s => (s.Genre.Id, s.ResolvedStyle)).ToList();
        CarouselUnit? current = _carousel.Count > 0 ? _carousel.Units[Rig.CurrentUnit] : null;
        _sections = ComputeSections();
        _carousel = new CarouselModel(_sections, _spec);
        var sameRow = before.SequenceEqual(_carousel.Units.Select(u => (u.GenreId, u.UnitInGenre)));
        var sameStyles = beforeStyles.SequenceEqual(_sections.Select(s => (s.Genre.Id, s.ResolvedStyle)));
        if (!sameRow || !sameStyles)
        {
            BuildBookcases();
            BuildSigns();
        }

        if (!sameRow)
        {
            var keep = current is null
                ? 0
                : _carousel.Units.FirstOrDefault(u => u.GenreId == current.GenreId && u.UnitInGenre == current.UnitInGenre)?.Index
                    ?? _carousel.FirstUnitOf(current.GenreId) ?? 0;
            Rig.SetModel(_carousel, keep);
        }

        foreach (var section in _sections)
        {
            var firstUnit = _carousel.FirstUnitOf(section.Genre.Id) ?? 0;
            foreach (var placement in section.Placements)
            {
                var node = _nodesById[placement.BookId];
                node.Relocate(placement, firstUnit + placement.UnitIndex);
                var home = HomePosition(node);
                if (node.Position.IsEqualApprox(home))
                {
                    continue;
                }

                if (animate && sameRow)
                {
                    CreateTween().TweenProperty(node, "position", home, Timings.ShuffleSeconds)
                        .SetTrans(Tween.TransitionType.Cubic)
                        .SetEase(Tween.EaseType.Out);
                }
                else
                {
                    node.Position = home;
                }
            }
        }

        BuildDecorations();
        UpdateButtons();
        _ = RefreshSpinesSafeAsync(Rig.CurrentUnit);
        _ = RefreshCoversSafeAsync(Rig.CurrentUnit);
    }

    private Vector3 HomePosition(BookNode node)
    {
        var placement = node.Placement;
        var unitX = SceneUnits.M(_carousel.CenterOf(node.UnitIndex));
        var innerLeft = -SceneUnits.M(_spec.InnerWidthMm) / 2;

        // Cosmetic only: spines are not perfectly flush on a real shelf (0–3 mm).
        var jitter = SceneUnits.M(SceneUnits.Hash(node.Book.Id) % 4);
        return new Vector3(
            unitX + innerLeft + SceneUnits.M(placement.XMm + (placement.ShelfThicknessMm / 2)),
            SceneUnits.M(_spec.ShelfFloorMm(placement.Shelf)),
            -SceneUnits.M(_spec.SpineInsetMm) - jitter);
    }

    // ── Building ────────────────────────────────────────────────────────────────────────────────────────────

    private Node3D AddRoot(string name)
    {
        var root = new Node3D { Name = name };
        AddChild(root);
        return root;
    }

    private static void Clear(Node root)
    {
        foreach (var child in root.GetChildren())
        {
            root.RemoveChild(child);
            child.QueueFree();
        }
    }

    private (WorldEnvironment Environment, DirectionalLight3D Key, DirectionalLight3D Fill, DirectionalLight3D Rim) BuildLights()
    {
        var skyMaterial = new ProceduralSkyMaterial
        {
            SkyTopColor = new Color("#1B2540"),
            SkyHorizonColor = new Color("#3A384A"),
            GroundBottomColor = new Color("#121018"),
            GroundHorizonColor = new Color("#282430"),
            SkyCurve = 0.22f,
            GroundCurve = 0.12f,
            SunAngleMax = 30f,
            SunCurve = 0.2f,
        };
        var environment = new WorldEnvironment
        {
            Name = "Environment",
            Environment = new Godot.Environment
            {
                BackgroundMode = Godot.Environment.BGMode.Color,
                Sky = new Sky { SkyMaterial = skyMaterial },
                AmbientLightSource = Godot.Environment.AmbientSource.Sky,
                AmbientLightSkyContribution = 0.72f,
                AmbientLightEnergy = 0.60f,
                ReflectedLightSource = Godot.Environment.ReflectionSource.Sky,
                TonemapMode = Godot.Environment.ToneMapper.Aces,
                TonemapExposure = 1.0f,
                GlowEnabled = true,
                GlowBloom = 0.08f,
                GlowIntensity = 0.25f,
                GlowHdrThreshold = 1.15f,
            },
        };
        AddChild(environment);

        // Warm key light from the top-left, casting the one directional shadow.
        var key = new DirectionalLight3D
        {
            Name = "KeyLight",
            LightEnergy = 1.18f,
            ShadowEnabled = true,
            ShadowBlur = 2.0f,
            ShadowBias = 0.015f,
            ShadowNormalBias = 1.2f,
            DirectionalShadowMode = DirectionalLight3D.ShadowMode.Parallel2Splits,
            DirectionalShadowBlendSplits = true,
            DirectionalShadowMaxDistance = 10f,
            Transform = new Transform3D(Basis.LookingAt(new Vector3(0.55f, -0.72f, -0.55f), Vector3.Up), Vector3.Zero),
        };
        AddChild(key);

        // Soft fill from the front-right, tinted by the mood, no shadow.
        var fill = new DirectionalLight3D
        {
            Name = "FillLight",
            LightEnergy = 0.34f,
            ShadowEnabled = false,
            Transform = new Transform3D(Basis.LookingAt(new Vector3(-0.6f, -0.25f, -0.8f), Vector3.Up), Vector3.Zero),
        };
        AddChild(fill);

        // Subtle rim light from upper-back-right to catch curved spines, bevels and bookcase mouldings.
        var rim = new DirectionalLight3D
        {
            Name = "RimLight",
            LightEnergy = 0.24f,
            ShadowEnabled = false,
            Transform = new Transform3D(Basis.LookingAt(new Vector3(-0.68f, -0.52f, 0.52f), Vector3.Up), Vector3.Zero),
        };
        AddChild(rim);
        return (environment, key, fill, rim);
    }

    private void BuildBookcases()
    {
        Clear(_bookcaseRoot);
        var styleByGenre = _sections.ToDictionary(s => s.Genre.Id, s => s.ResolvedStyle);
        IReadOnlyList<CarouselUnit> units = _carousel.Count == 0 ? [new CarouselUnit(0, 0, 0, 0)] : _carousel.Units;
        var fallbackStyle = AppServices.Settings.GlobalBookcaseStyle == BookcaseStyle.Auto
            ? BookcaseStyle.ClassicOak
            : AppServices.Settings.GlobalBookcaseStyle;
        foreach (var unit in units)
        {
            var style = styleByGenre.TryGetValue(unit.GenreId, out var resolved) ? resolved : fallbackStyle;
            var mesh = BookcaseMeshFor(style);
            var bookcase = new BookcaseNode { Position = new Vector3(SceneUnits.M(unit.CenterXMm), 0, 0) };
            bookcase.Setup(unit.Index, mesh, style, _materials);
            _bookcaseRoot.AddChild(bookcase);
        }
    }

    private Mesh BookcaseMeshFor(BookcaseStyle style)
    {
        var key = style == BookcaseStyle.Auto ? BookcaseStyle.ClassicOak : style;
        if (!_bookcaseMeshes.TryGetValue(key, out var mesh))
        {
            mesh = BookcaseNode.LoadMesh(key);
            _bookcaseMeshes[key] = mesh;
        }

        return mesh;
    }

    private void BuildSigns()
    {
        Clear(_signRoot);
        _signPlaqueMesh ??= GenreSign.LoadPlaqueMesh();
        foreach (var section in _sections)
        {
            var first = _carousel.FirstUnitOf(section.Genre.Id) ?? 0;
            var last = first + section.UnitCount - 1;
            var x = SceneUnits.M((_carousel.CenterOf(first) + _carousel.CenterOf(last)) / 2);
            var sign = new GenreSign { Position = new Vector3(x, SceneUnits.M(_spec.TotalHeightMm), -0.05f) };
            _signRoot.AddChild(sign);
            sign.Setup(section.Genre, section.ResolvedStyle, _signPlaqueMesh, _fonts.SerifBold, _materials, () => Rig.GoTo(first, animate: true));
        }
    }

    private void BuildBooks()
    {
        var byId = _bookData.ToDictionary(b => b.Id);
        foreach (var section in _sections)
        {
            var firstUnit = _carousel.FirstUnitOf(section.Genre.Id) ?? 0;
            foreach (var placement in section.Placements)
            {
                var book = byId[placement.BookId];
                var node = new BookNode { Scale = Vector3.One * (float)placement.Scale };
                node.Setup(book, placement, firstUnit + placement.UnitIndex, _meshes.Get(book.Format, placement.Size), _materials);
                node.Position = HomePosition(node);
                _bookRoot.AddChild(node);
                _books.Add(node);
                _nodesById[book.Id] = node;
            }
        }
    }

    /// <summary>Decorations from Core's plan (spec §12.2); lamps get a small warm downlight that fades out with distance.</summary>
    private void BuildDecorations()
    {
        Clear(_decorationRoot);
        var innerLeft = -SceneUnits.M(_spec.InnerWidthMm) / 2;
        foreach (var section in _sections)
        {
            var firstUnit = _carousel.FirstUnitOf(section.Genre.Id) ?? 0;
            foreach (var decoration in section.Decorations)
            {
                var model = _decorations.Get(decoration.Kind, decoration.Variant, section.ResolvedStyle);
                var depthMm = decoration.Kind == DecorationKind.Bookend ? _spec.SpineInsetMm + 68 : _spec.DepthMm * 0.45;
                var node = new MeshInstance3D
                {
                    Name = $"{decoration.Kind}{decoration.UnitIndex}-{decoration.Shelf}",
                    Mesh = model.Mesh,
                    Position = new Vector3(
                        SceneUnits.M(_carousel.CenterOf(firstUnit + decoration.UnitIndex)) + innerLeft + SceneUnits.M(decoration.XMm + (decoration.WidthMm / 2)),
                        SceneUnits.M(_spec.ShelfFloorMm(decoration.Shelf)),
                        -SceneUnits.M(depthMm)),
                    Rotation = new Vector3(0, YawOf(decoration), 0),
                };
                if (model.LightAt is { } bulb)
                {
                    // A short downlight: a warm pool on its own shelf without shining through the boards (no shadows).
                    node.AddChild(new SpotLight3D
                    {
                        Name = "Glow",
                        Position = bulb,
                        RotationDegrees = new Vector3(-90, 0, 0),
                        LightColor = new Color("#FFC98A"),
                        LightEnergy = 1.4f,
                        SpotRange = 0.3f,
                        SpotAngle = 72f,
                        SpotAttenuation = 1.2f,
                        ShadowEnabled = false,
                        DistanceFadeEnabled = true,
                        DistanceFadeBegin = 5f,
                        DistanceFadeLength = 1.5f,
                    });
                }

                _decorationRoot.AddChild(node);
            }
        }
    }

    /// <summary>A little turn so decorations do not all face dead ahead; the duck faces left or right.</summary>
    private static float YawOf(DecorationPlacement decoration) => decoration.Kind switch
    {
        DecorationKind.Bookend => 0f,
        DecorationKind.BrickDuck => decoration.Mirrored ? Mathf.Pi + 0.35f : -0.35f,
        DecorationKind.Frame or DecorationKind.BookStack => (decoration.Mirrored ? -1 : 1) * 0.12f,
        DecorationKind.Plant or DecorationKind.Succulent or DecorationKind.Candles or DecorationKind.Globe or DecorationKind.Hourglass or DecorationKind.Lamp
            => decoration.Variant * 0.8f,
        _ => (decoration.Mirrored ? -1 : 1) * (0.12f + (0.08f * decoration.Variant)),
    };

    /// <summary>Thin warm bar showing where a dragged book would go.</summary>
    private MeshInstance3D BuildDropMarker()
    {
        var marker = new MeshInstance3D
        {
            Name = "DropMarker",
            Mesh = new BoxMesh { Size = new Vector3(0.004f, SceneUnits.M(_spec.ShelfClearHeightMm * 0.75), 0.004f) },
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            MaterialOverride = new StandardMaterial3D
            {
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                AlbedoColor = new Color("#FFE6B0"),
            },
            Visible = false,
        };
        AddChild(marker);
        return marker;
    }

    private ColorRect BuildOverlay()
    {
        var layer = new CanvasLayer { Name = "Overlay", Layer = 1 };
        AddChild(layer);
        var vignette = new ColorRect { Name = "Vignette", MouseFilter = Control.MouseFilterEnum.Ignore };
        vignette.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        layer.AddChild(vignette);
        return vignette;
    }

    private void BuildEmptyState()
    {
        AddChild(new Label3D
        {
            Name = "EmptyMessage",
            Text = "Your library is empty.\nOpen the Manager to add your first book.",
            Font = _fonts.Serif,
            FontSize = 96,
            PixelSize = 0.0005f,
            Modulate = new Color("#F3E9D6"),
            OutlineModulate = new Color(0, 0, 0, 0.5f),
            OutlineSize = 12,
            Shaded = false,
            Position = new Vector3(0, SceneUnits.M(_spec.ShelfFloorMm(2)) + 0.14f, 0.02f),
            HorizontalAlignment = HorizontalAlignment.Center,
        });
    }

    private int StartUnit(LibraryOptions options)
    {
        if (options.StartToBeRead)
        {
            var tbrSection = _sections.FirstOrDefault(s => s.Genre.Id == VirtualGenres.ToBeReadGenreId);
            if (tbrSection is not null && _carousel.FirstUnitOf(VirtualGenres.ToBeReadGenreId) is { } tbrFirst)
            {
                return tbrFirst + Math.Clamp(options.StartUnitInGenre, 0, tbrSection.UnitCount - 1);
            }

            return 0;
        }

        if (options.StartGenre is { } genreName)
        {
            var section = _sections.FirstOrDefault(s => string.Equals(s.Genre.Name, genreName, StringComparison.Ordinal));
            if (section is not null && _carousel.FirstUnitOf(section.Genre.Id) is { } first)
            {
                return first + Math.Clamp(options.StartUnitInGenre, 0, section.UnitCount - 1);
            }

            _log.LogWarning("Start genre {Genre} has no books; starting at the first bookcase", genreName);
            return 0;
        }

        return options.StartUnit < 0 ? _carousel.Count + options.StartUnit : options.StartUnit;
    }

    // ── Covers ──────────────────────────────────────────────────────────────────────────────────────────────

    private void OnSettled(int unit)
    {
        UpdateButtons();
        _ = RefreshSpinesSafeAsync(unit);
        _ = RefreshCoversSafeAsync(unit);
    }

    private async Task RefreshSpinesSafeAsync(int unit)
    {
        try
        {
            await RefreshSpinesAsync(unit);
        }
        catch (Exception ex)
        {
            _log.LogError(ex, "Spine refresh failed for unit {Unit}", unit);
        }
    }

    /// <summary>
    /// Keeps baked spine textures on the active bookcase and its nearby neighbours, evicting distant units so large
    /// libraries (1,000+ books) stay flat in GPU memory while reloading instantly from the disk PNG cache on revisit.
    /// </summary>
    private async Task RefreshSpinesAsync(int unit)
    {
        if (_disposed || !IsInstanceValid(this))
        {
            return;
        }

        var request = ++_spineRequest;
        foreach (var far in _books.Where(b => b != _interaction.Current && b.HasSpineTexture && Math.Abs(b.UnitIndex - unit) > SpineEvictRadius))
        {
            far.ClearSpineTexture(_materials);
        }

        var wanted = _books
            .Where(b => !b.HasSpineTexture && Math.Abs(b.UnitIndex - unit) <= SpineLoadRadius)
            .ToList();
        if (wanted.Count == 0)
        {
            return;
        }

        await _spines.BakeAsync(wanted, AppServices.Settings.SpineTextDirection, (node, texture) =>
        {
            if (_disposed
                || !IsInstanceValid(this)
                || !GodotObject.IsInstanceValid(node)
                || (request != _spineRequest && node != _interaction.Current && Math.Abs(Rig.CurrentUnit - node.UnitIndex) > SpineEvictRadius))
            {
                texture.Dispose();
                return;
            }

            node.SetSpineTexture(texture, _materials);
        });
    }

    private async Task RefreshCoversSafeAsync(int unit)
    {
        try
        {
            await RefreshCoversAsync(unit);
        }
        catch (Exception ex)
        {
            _log.LogError(ex, "Cover refresh failed for unit {Unit}", unit);
        }
    }

    /// <summary>
    /// On a shelf with open space to the right of its books, the last book shows its front cover to it (right-aligned
    /// and full shelves show none); give those books in the centred unit and its neighbours their cover texture
    /// (others keep the plain cloth cover until pulled out, M3).
    /// </summary>
    private async Task RefreshCoversAsync(int unit)
    {
        if (_disposed || !IsInstanceValid(this))
        {
            return;
        }

        var request = ++_coverRequest;

        // Far-away books go back to the plain cover so their textures can be released.
        foreach (var far in _books.Where(b => b != _inspectedBackCover && (b.HasCoverTexture || b.HasBackCoverTexture) && Math.Abs(b.UnitIndex - unit) > 2))
        {
            far.ClearCoverTexture(_materials);
        }

        var wanted = _books
            .Where(b => Math.Abs(b.UnitIndex - unit) <= 1)
            .GroupBy(b => (b.UnitIndex, b.Placement.Shelf))
            .Select(ExposedFrontCover)
            .OfType<BookNode>()
            .Where(b => b.FrontHinge is not null && !b.HasCoverTexture)
            .ToList();
        if (wanted.Count == 0)
        {
            return;
        }

        var textures = await _covers.GetManyAsync(wanted.Select(b => b.Book).ToList());
        if (_disposed || !IsInstanceValid(this) || textures.Count != wanted.Count)
        {
            return;
        }

        if (request != _coverRequest && Math.Abs(Rig.CurrentUnit - unit) > 1)
        {
            return; // the carousel moved on; the next settle asks again
        }

        for (var i = 0; i < wanted.Count; i++)
        {
            if (GodotObject.IsInstanceValid(wanted[i]))
            {
                wanted[i].SetCoverTexture(textures[i], _materials);
            }
        }
    }

    /// <summary>The book on one shelf whose front cover faces open space, or null when none does.</summary>
    private BookNode? ExposedFrontCover(IEnumerable<BookNode> shelf) =>
        ShelfLayout.FrontCoverFacingOpenSpace(shelf.Select(b => b.Placement), _spec) is { } exposed ? _nodesById[exposed.BookId] : null;
}
