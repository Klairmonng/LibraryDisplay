using Godot;
using LibraryDisplay.Core.Domain;
using LibraryDisplay.Core.Layout;
using LibraryDisplay.Core.Storage;
using LibraryDisplay.Game.App;
using Microsoft.Extensions.Logging;

namespace LibraryDisplay.Game.Scene;

/// <summary>
/// The 3D library (architect data flow 1): loads books and genres, asks Core for the layout and carousel, builds
/// bookcases, signs and books, then bakes spines. Godot code here renders Core's answers; it sets no rules.
/// </summary>
public partial class LibraryScene : Node3D
{
    private readonly List<BookNode> _books = [];
    private ILogger _log = null!;
    private SceneMaterials _materials = null!;
    private FontLibrary _fonts = null!;
    private BookMeshFactory _meshes = null!;
    private CanvasBaker _baker = null!;
    private SpineBaker _spines = null!;
    private CoverTextureCache _covers = null!;
    private CarouselModel _carousel = null!;
    private Node3D _bookRoot = null!;
    private bool _built;
    private int _coverRequest;

    public CarouselRig Rig { get; private set; } = null!;
    public MoodController Mood { get; private set; } = null!;
    public int BookCount => _books.Count;
    public int UnitCount => _carousel?.Count ?? 0;
    public IReadOnlyList<BookNode> Books => _books;
    public int SpinesBaked => _spines?.Baked ?? 0;
    public int SpinesFromCache => _spines?.CacheHits ?? 0;

    /// <summary>Builds the whole scene; completes when spines and nearby covers are on the books.</summary>
    public async Task BuildAsync(LibraryOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        _log = AppServices.Logger<LibraryScene>();
        var started = System.Diagnostics.Stopwatch.StartNew();
        var spec = AppServices.UnitSpec;
        var database = AppServices.Database;

        var (books, genres) = await Task.Run(() => (new BookRepository(database).GetAll(), new GenreRepository(database).GetAll()));
        var sections = ShelfLayout.ComputeLibrary(books, genres, spec);
        _carousel = new CarouselModel(sections, spec);
        foreach (var section in sections.Where(s => s.Placements.Any(p => p.Scale < 1)))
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
        _baker = new CanvasBaker { Name = "CanvasBaker" };
        AddChild(_baker);
        _spines = new SpineBaker(_baker, _fonts, _materials.ClothNoise, AppServices.Paths.Spines, _log);
        _covers = new CoverTextureCache(_baker, _fonts, _materials.ClothNoise, AppServices.Paths, _log);

        var (environment, key, fill) = BuildLights();
        BuildBookcases(spec);
        BuildSigns(sections, spec);
        _bookRoot = new Node3D { Name = "Books" };
        AddChild(_bookRoot);
        BuildBooks(sections, books, spec);

        Rig = new CarouselRig();
        AddChild(Rig);
        var top = SceneUnits.M(spec.TotalHeightMm) + GenreSign.TotalHeight;
        Rig.Setup(_carousel, bottom: -0.02f, top: top, _fonts.Serif);
        if (options.Closeup)
        {
            Rig.UseCloseup(SceneUnits.M(spec.ShelfFloorMm(0) + (spec.ShelfClearHeightMm / 2)), visibleHeight: 0.42f);
        }

        var vignette = BuildOverlay();
        Mood = new MoodController(environment, key, fill, vignette, Rig);
        Mood.Apply(options.Mood is { } moodId
            ? Moods.Resolve(moodId, AppServices.Settings.CustomColor)
            : AppServices.Settings.ResolveMood());

        if (_carousel.Count == 0)
        {
            BuildEmptyState(spec);
        }

        Rig.GoTo(StartUnit(options, sections), animate: false);

        await _spines.BakeAsync(_books, AppServices.Settings.SpineTextDirection, (node, texture) => node.SetSpineTexture(texture, _materials));
        await RefreshCoversAsync(Rig.CurrentUnit);
        Rig.Settled += OnSettled;
        _built = true;
        _log.LogInformation(
            "Scene built in {Ms} ms: {Books} books, {Units} units, {Models} book meshes, spines baked {Baked} / cached {Cached}",
            started.ElapsedMilliseconds, _books.Count, _carousel.Count, _meshes.CachedModels, _spines.Baked, _spines.CacheHits);
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (!_built)
        {
            return;
        }

        switch (@event)
        {
            case InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.WheelDown }:
                Rig.Step(1);
                break;
            case InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.WheelUp }:
                Rig.Step(-1);
                break;
            case InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left } click:
                Pick(click.Position);
                break;
            case InputEventKey { Pressed: true, Keycode: Key.Right }:
                Rig.Step(1);
                break;
            case InputEventKey { Pressed: true, Keycode: Key.Left }:
                Rig.Step(-1);
                break;
            default:
                return;
        }

        GetViewport().SetInputAsHandled();
    }

    /// <summary>Ray-casts from the camera through a screen point and runs the nearest click target.</summary>
    public bool Pick(Vector2 screenPosition)
    {
        var camera = Rig.Camera;
        var from = camera.ProjectRayOrigin(screenPosition);
        var to = from + (camera.ProjectRayNormal(screenPosition) * 50f);
        var query = PhysicsRayQueryParameters3D.Create(from, to);
        query.CollideWithAreas = true;
        query.CollideWithBodies = false;
        var hit = GetWorld3D().DirectSpaceState.IntersectRay(query);
        if (hit.Count > 0 && hit["collider"].AsGodotObject() is ClickTarget target)
        {
            target.Clicked?.Invoke();
            return true;
        }

        return false;
    }

    private (WorldEnvironment Environment, DirectionalLight3D Key, DirectionalLight3D Fill) BuildLights()
    {
        var environment = new WorldEnvironment
        {
            Name = "Environment",
            Environment = new Godot.Environment
            {
                BackgroundMode = Godot.Environment.BGMode.Color,
                AmbientLightSource = Godot.Environment.AmbientSource.Color,
                AmbientLightEnergy = 0.55f,
                TonemapMode = Godot.Environment.ToneMapper.Filmic,
                TonemapExposure = 1.05f,
            },
        };
        AddChild(environment);

        // Warm key light from the top-left, casting the one directional shadow.
        var key = new DirectionalLight3D
        {
            Name = "KeyLight",
            LightEnergy = 1.25f,
            ShadowEnabled = true,
            ShadowBlur = 1.6f,
            DirectionalShadowMode = DirectionalLight3D.ShadowMode.Parallel2Splits,
            DirectionalShadowMaxDistance = 9f,
            Transform = new Transform3D(Basis.LookingAt(new Vector3(0.55f, -0.72f, -0.55f), Vector3.Up), Vector3.Zero),
        };
        AddChild(key);

        // Soft fill from the front-right, tinted by the mood, no shadow.
        var fill = new DirectionalLight3D
        {
            Name = "FillLight",
            LightEnergy = 0.38f,
            ShadowEnabled = false,
            Transform = new Transform3D(Basis.LookingAt(new Vector3(-0.6f, -0.25f, -0.8f), Vector3.Up), Vector3.Zero),
        };
        AddChild(fill);
        return (environment, key, fill);
    }

    private void BuildBookcases(BookcaseUnitSpec spec)
    {
        var root = new Node3D { Name = "Bookcases" };
        AddChild(root);
        var mesh = BookcaseNode.BuildMesh(spec);
        IReadOnlyList<CarouselUnit> units = _carousel.Count == 0 ? [new CarouselUnit(0, 0, 0, 0)] : _carousel.Units;
        foreach (var unit in units)
        {
            var bookcase = new BookcaseNode { Position = new Vector3(SceneUnits.M(unit.CenterXMm), 0, 0) };
            bookcase.Setup(unit.Index, mesh, _materials);
            root.AddChild(bookcase);
        }
    }

    private void BuildSigns(IReadOnlyList<GenreSection> sections, BookcaseUnitSpec spec)
    {
        var root = new Node3D { Name = "Signs" };
        AddChild(root);
        foreach (var section in sections)
        {
            var first = _carousel.FirstUnitOf(section.Genre.Id) ?? 0;
            var last = first + section.UnitCount - 1;
            var x = SceneUnits.M((_carousel.CenterOf(first) + _carousel.CenterOf(last)) / 2);
            var sign = new GenreSign { Position = new Vector3(x, SceneUnits.M(spec.TotalHeightMm), -0.05f) };
            root.AddChild(sign);
            sign.Setup(section.Genre, _fonts.SerifBold, _materials, () => Rig.GoTo(first, animate: true));
        }
    }

    private void BuildBooks(IReadOnlyList<GenreSection> sections, IReadOnlyList<Book> books, BookcaseUnitSpec spec)
    {
        var byId = books.ToDictionary(b => b.Id);
        var innerLeft = -SceneUnits.M(spec.InnerWidthMm) / 2;
        foreach (var section in sections)
        {
            var firstUnit = _carousel.FirstUnitOf(section.Genre.Id) ?? 0;
            foreach (var placement in section.Placements)
            {
                var book = byId[placement.BookId];
                var unitIndex = firstUnit + placement.UnitIndex;
                var unitX = SceneUnits.M(_carousel.CenterOf(unitIndex));

                // Cosmetic only: spines are not perfectly flush on a real shelf (0–3 mm).
                var jitter = SceneUnits.M(SceneUnits.Hash(book.Id) % 4);
                var node = new BookNode
                {
                    Position = new Vector3(
                        unitX + innerLeft + SceneUnits.M(placement.XMm + (placement.ShelfThicknessMm / 2)),
                        SceneUnits.M(spec.ShelfFloorMm(placement.Shelf)),
                        -SceneUnits.M(spec.SpineInsetMm) - jitter),
                    Scale = Vector3.One * (float)placement.Scale,
                };
                node.Setup(book, placement, unitIndex, _meshes.Get(book.Format, placement.Size), _materials);
                _bookRoot.AddChild(node);
                _books.Add(node);
            }
        }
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

    private void BuildEmptyState(BookcaseUnitSpec spec)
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
            Position = new Vector3(0, SceneUnits.M(spec.ShelfFloorMm(2)) + 0.14f, 0.02f),
            HorizontalAlignment = HorizontalAlignment.Center,
        });
    }

    private int StartUnit(LibraryOptions options, IReadOnlyList<GenreSection> sections)
    {
        if (options.StartGenre is { } genreName)
        {
            var section = sections.FirstOrDefault(s => string.Equals(s.Genre.Name, genreName, StringComparison.Ordinal));
            if (section is not null && _carousel.FirstUnitOf(section.Genre.Id) is { } first)
            {
                return first + Math.Clamp(options.StartUnitInGenre, 0, section.UnitCount - 1);
            }

            _log.LogWarning("Start genre {Genre} has no books; starting at the first bookcase", genreName);
            return 0;
        }

        return options.StartUnit < 0 ? _carousel.Count + options.StartUnit : options.StartUnit;
    }

    private void OnSettled(int unit) => _ = RefreshCoversSafeAsync(unit);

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
    /// The last book on each shelf shows its front cover to the open shelf space; give those books in the
    /// centred unit and its neighbours their cover texture (others keep the plain cloth cover until pulled out, M3).
    /// </summary>
    private async Task RefreshCoversAsync(int unit)
    {
        var request = ++_coverRequest;

        // Far-away books go back to the plain cover so their textures can be released.
        foreach (var far in _books.Where(b => b.HasCoverTexture && Math.Abs(b.UnitIndex - unit) > 2))
        {
            far.ClearCoverTexture(_materials);
        }

        var wanted = _books
            .Where(b => b.FrontHinge is not null && !b.HasCoverTexture && Math.Abs(b.UnitIndex - unit) <= 1)
            .GroupBy(b => (b.UnitIndex, b.Placement.Shelf))
            .Select(g => g.MaxBy(b => b.Placement.XMm)!)
            .ToList();
        if (wanted.Count == 0)
        {
            return;
        }

        var textures = await _covers.GetManyAsync(wanted.Select(b => b.Book).ToList());
        if (request != _coverRequest && Math.Abs(Rig.CurrentUnit - unit) > 1)
        {
            return; // the carousel moved on; the next settle asks again
        }

        for (var i = 0; i < wanted.Count; i++)
        {
            wanted[i].SetCoverTexture(textures[i], _materials);
        }
    }
}
