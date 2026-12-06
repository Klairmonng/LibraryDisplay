using Godot;
using LibraryDisplay.Core.Domain;
using LibraryDisplay.Core.Layout;

namespace LibraryDisplay.Game.Scene;

/// <summary>A decoration's mesh plus, for lamps, where the bulb is (the scene hangs a small warm downlight there).</summary>
public sealed record DecorationModel(ArrayMesh Mesh, Vector3? LightAt);

/// <summary>
/// Procedural shelf decorations (spec §12.2) built from primitives: one mesh per kind and variant (variant picks
/// colours), origin at the bottom centre of the footprint, front facing +z, sizes matching
/// <see cref="DecorationCatalog"/>. Brick figures are generic toy-brick builds on an 8 mm stud grid.
/// </summary>
public sealed class DecorationModels(SceneMaterials shared)
{
    private const float Stud = 8f;
    private const float BrickH = 9.6f;
    private const float PlateH = 3.2f;

    /// <summary>Brick figures are built on the real 8 mm grid and shown 1.5× so they read at bookcase distance.</summary>
    private const float BrickScale = 1.5f;

    private static readonly string[] PotColors = ["#B5603B", "#E8E2D6", "#8FA58A", "#2E4566"];
    private static readonly string[] CandleColors = ["#EFE3C8", "#7A2632", "#A3B597", "#F4F1EA"];
    private static readonly string[] ShadeColors = ["#EADBC0", "#A8B89A", "#C99A93", "#D1A440"];
    private static readonly string[] BookColors = ["#7A2E2E", "#2E4A6B", "#3E5E3A", "#8A6A2F", "#4B3B5C", "#A0522D", "#264653", "#6B4226"];
    private static readonly string[] ScarfColors = ["#C4281C", "#237841", "#0D69AB", "#F2CD37"];
    private static readonly string[] RobotColors = ["#0D69AB", "#C4281C", "#237841", "#DA8540"];

    private readonly Dictionary<(DecorationKind, int, BookcaseStyle), DecorationModel> _cache = [];
    private readonly Dictionary<string, StandardMaterial3D> _materials = [];

    public int CachedModels => _cache.Count;

    public DecorationModel Get(DecorationKind kind, int variant, BookcaseStyle style = BookcaseStyle.ClassicOak)
    {
        variant = Math.Abs(variant) % 4;
        var resolvedStyle = style == BookcaseStyle.Auto ? BookcaseStyle.ClassicOak : style;
        var keyStyle = kind == DecorationKind.Bookend ? resolvedStyle : BookcaseStyle.ClassicOak;
        if (_cache.TryGetValue((kind, variant, keyStyle), out var cached))
        {
            return cached;
        }

        var parts = new Parts { Scale = kind is DecorationKind.BrickSnowman or DecorationKind.BrickTree or DecorationKind.BrickRobot or DecorationKind.BrickDuck ? BrickScale : 1f };
        Vector3? light = null;
        switch (kind)
        {
            case DecorationKind.Bookend: Bookend(parts, variant, keyStyle); break;
            case DecorationKind.Plant: Plant(parts, variant); break;
            case DecorationKind.Succulent: Succulent(parts, variant); break;
            case DecorationKind.Candles: Candles(parts, variant); break;
            case DecorationKind.Lamp: light = Lamp(parts, variant); break;
            case DecorationKind.Globe: Globe(parts); break;
            case DecorationKind.Hourglass: Hourglass(parts); break;
            case DecorationKind.Frame: Frame(parts, variant); break;
            case DecorationKind.BookStack: BookStack(parts, variant); break;
            case DecorationKind.BrickSnowman: Snowman(parts, variant); break;
            case DecorationKind.BrickTree: Tree(parts); break;
            case DecorationKind.BrickRobot: Robot(parts, variant); break;
            case DecorationKind.BrickDuck: Duck(parts, variant); break;
            default: throw new ArgumentOutOfRangeException(nameof(kind), kind, null);
        }

        var model = new DecorationModel(parts.Build(), light);
        _cache[(kind, variant, keyStyle)] = model;
        return model;
    }

    // ── Models ──────────────────────────────────────────────────────────────────────────────────────────────

    private void Bookend(Parts p, int variant, BookcaseStyle style)
    {
        switch (style)
        {
            case BookcaseStyle.DarkStudy:
                DarkStudyBookend(p, variant);
                break;
            case BookcaseStyle.Gothic:
                GothicBookend(p, variant);
                break;
            case BookcaseStyle.SciFi:
                SciFiBookend(p, variant);
                break;
            case BookcaseStyle.Modern:
                ModernBookend(p, variant);
                break;
            default:
                ClassicBookend(p, variant);
                break;
        }
    }

    private void ClassicBookend(Parts p, int variant)
    {
        if (variant % 2 == 0)
        {
            // Dark iron plate with a brass knob.
            var iron = Metal("#2B2B2E", 0.5f);
            Box(p, iron, 12, 150, 115, 0, 75, 0);
            Box(p, iron, 14, 6, 120, 0, 3, 0);
            Sphere(p, Metal("#B8913E", 0.35f), 9, 0, 156, 0);
        }
        else
        {
            // Wooden block with a rounded top.
            Box(p, shared.WoodDark, 14, 120, 110, 0, 60, 0);
            Cylinder(p, shared.WoodDark, 55, 55, 14, new Vector3(0, 120, 0), Basis.FromEuler(new Vector3(0, 0, Mathf.Pi / 2)), 20);
        }
    }

    private void DarkStudyBookend(Parts p, int variant)
    {
        var palette = shared.PaletteFor(BookcaseStyle.DarkStudy);
        if (variant % 2 == 0)
        {
            // Mahogany upright with dark stepped plinth, brass top trim and side medallion.
            Box(p, palette.Dark, 14, 10, 118, 0, 5, 0);
            Box(p, palette.Main, 12, 138, 112, 0, 79, 0);
            Box(p, palette.Accent, 13, 5, 114, 0, 150.5f, 0);
            Cylinder(p, palette.Accent, 18, 18, 14, new Vector3(0, 86, 0), Basis.FromEuler(new Vector3(0, 0, Mathf.Pi / 2)), 20);
        }
        else
        {
            // Mahogany column on a brass base topped with a brass finial.
            Box(p, palette.Accent, 14, 6, 116, 0, 3, 0);
            Box(p, palette.Main, 12, 130, 110, 0, 71, 0);
            Cylinder(p, palette.Accent, 6, 6, 8, new Vector3(0, 140, 0), segments: 12);
            Sphere(p, palette.Accent, 10, 0, 150, 0);
        }
    }

    private void GothicBookend(Parts p, int variant)
    {
        var palette = shared.PaletteFor(BookcaseStyle.Gothic);
        var iron = Metal("#252124", 0.52f);
        if (variant % 2 == 0)
        {
            // Dark iron gothic lancet silhouette with aged bronze collar and spire tip.
            Box(p, iron, 14, 8, 118, 0, 4, 0);
            Box(p, iron, 11, 116, 108, 0, 66, 0);
            Box(p, iron, 11, 26, 74, 0, 137, 0);
            Box(p, palette.Accent, 13, 5, 46, 0, 152.5f, 0);
            Box(p, iron, 10, 18, 36, 0, 164, 0);
            Box(p, palette.Accent, 7, 14, 14, 0, 180, 0);
        }
        else
        {
            // Iron buttress pillar banded with bronze straps and a stepped finial.
            Box(p, iron, 14, 10, 114, 0, 5, 0);
            Box(p, iron, 12, 130, 104, 0, 75, 0);
            Box(p, palette.Accent, 13.5f, 5, 108, 0, 46, 0);
            Box(p, palette.Accent, 13.5f, 5, 108, 0, 112, 0);
            Box(p, palette.Accent, 10, 16, 58, 0, 148, 0);
            Box(p, palette.Accent, 8, 16, 24, 0, 164, 0);
        }
    }

    private void SciFiBookend(Parts p, int variant)
    {
        var palette = shared.PaletteFor(BookcaseStyle.SciFi);
        if (variant % 2 == 0)
        {
            // Sleek gunmetal L-bracket with steel-cyan front vertical rib and base rail.
            Box(p, palette.Dark, 14, 6, 118, 0, 3, 0);
            Box(p, palette.Main, 10, 144, 112, 0, 78, 0);
            Box(p, palette.Dark, 11, 8, 86, 0, 154, 0);
            Box(p, palette.Accent, 12, 136, 7, 0, 76, 54);
            Box(p, palette.Accent, 13, 4, 116, 0, 8, 0);
        }
        else
        {
            // Gunmetal tech strut with twin steel-cyan vertical ribs and top rail.
            Box(p, palette.Dark, 14, 6, 116, 0, 3, 0);
            Box(p, palette.Main, 11, 136, 108, 0, 74, 0);
            Box(p, palette.Accent, 13, 128, 6, 0, 74, 44);
            Box(p, palette.Accent, 13, 128, 6, 0, 74, -44);
            Box(p, palette.Accent, 12, 5, 96, 0, 144.5f, 0);
        }
    }

    private void ModernBookend(Parts p, int variant)
    {
        var palette = shared.PaletteFor(BookcaseStyle.Modern);
        if (variant % 2 == 0)
        {
            // Minimalist Nordic birch upright with matte off-white base and top block.
            Box(p, palette.Accent, 14, 10, 116, 0, 5, 0);
            Box(p, palette.Main, 12, 114, 110, 0, 67, 0);
            Box(p, palette.Accent, 12.5f, 22, 110, 0, 135, 0);
        }
        else
        {
            // Matte off-white minimalist geometric L-block with warm birch lower band.
            Box(p, palette.Accent, 14, 8, 114, 0, 4, 0);
            Box(p, palette.Accent, 12, 132, 108, 0, 74, 0);
            Box(p, palette.Main, 13, 44, 110, 0, 30, 0);
        }
    }

    private void Plant(Parts p, int variant)
    {
        var pot = Glazed(PotColors[variant], variant == 0 ? 0.85f : 0.4f);
        Cylinder(p, pot, 38, 46, 80, new Vector3(0, 40, 0));
        Cylinder(p, pot, 49, 49, 12, new Vector3(0, 80, 0));
        Cylinder(p, Matte("#3A2A1E"), 44, 44, 4, new Vector3(0, 84, 0));

        var leafA = Matte("#3F7A3A", 0.6f);
        var leafB = Matte("#5E9A48", 0.6f);
        for (var i = 0; i < 9; i++)
        {
            var angle = (i * Mathf.Tau / 9) + (variant * 0.3f);
            var tilt = 0.35f + (0.12f * (i % 3));
            var length = 70f + (12f * ((i * 7) % 3));
            Leaf(p, i % 2 == 0 ? leafA : leafB, new Vector3(0, 84, 0), angle, tilt, length, width: 26, thickness: 7);
        }

        Leaf(p, leafB, new Vector3(0, 84, 0), 0.4f, 0.05f, 95, 24, 7);
    }

    private void Succulent(Parts p, int variant)
    {
        var pot = Glazed(PotColors[(variant + 1) % 4], 0.45f);
        Cylinder(p, pot, 26, 31, 50, new Vector3(0, 25, 0));
        Cylinder(p, Matte("#3A2A1E"), 28, 28, 3, new Vector3(0, 50, 0));
        var green = Matte(variant % 2 == 0 ? "#7FA88A" : "#9AB873", 0.55f);
        var inner = Matte(variant % 2 == 0 ? "#A3C4A8" : "#B9CF8E", 0.55f);
        for (var i = 0; i < 8; i++)
        {
            Leaf(p, green, new Vector3(0, 52, 0), i * Mathf.Tau / 8, 1.05f, 30, 16, 9);
        }

        for (var i = 0; i < 5; i++)
        {
            Leaf(p, inner, new Vector3(0, 53, 0), (i * Mathf.Tau / 5) + 0.3f, 0.6f, 22, 13, 8);
        }

        Sphere(p, inner, 7, 0, 58, 0);
    }

    private void Candles(Parts p, int variant)
    {
        var wax = Matte(CandleColors[variant], 0.6f);
        var brass = Metal("#B8913E", 0.35f);
        var wick = Matte("#222222");
        var flame = Glow("#FFB347", 2.2f);
        Cylinder(p, brass, 42, 40, 6, new Vector3(0, 3, 0));
        foreach (var (x, z, r, h) in new[] { (-17f, -8f, 15f, 95f), (18f, -6f, 13f, 65f), (2f, 17f, 11f, 42f) })
        {
            Cylinder(p, wax, r, r, h, new Vector3(x, 6 + (h / 2), z));
            Cylinder(p, wick, 1, 1, 6, new Vector3(x, 6 + h + 3, z), segments: 6);
            Ellipsoid(p, flame, new Vector3(x, 6 + h + 10, z), new Vector3(4.5f, 10, 4.5f));
        }
    }

    private Vector3 Lamp(Parts p, int variant)
    {
        var brass = Metal("#B8913E", 0.3f);
        Cylinder(p, brass, 42, 38, 14, new Vector3(0, 7, 0));
        Cylinder(p, brass, 10, 6, 10, new Vector3(0, 19, 0));
        Cylinder(p, brass, 5, 5, 140, new Vector3(0, 94, 0), segments: 10);
        // A lit shade glows the same from every side: unshaded, its colour warmed by the bulb behind it.
        var shade = Cached($"shade{variant}", () => new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            AlbedoColor = new Color(ShadeColors[variant]).Lerp(new Color("#FFD28F"), 0.45f),
            CullMode = BaseMaterial3D.CullModeEnum.Disabled,
        });
        p.Add(
            new CylinderMesh { BottomRadius = SceneUnits.M(60), TopRadius = SceneUnits.M(38), Height = SceneUnits.M(85), RadialSegments = 28, Rings = 1, CapTop = false, CapBottom = false },
            shade,
            new Transform3D(Basis.Identity, Mm(new Vector3(0, 200, 0))));
        Sphere(p, Glow("#FFE2A8", 1.6f), 15, 0, 160, 0);
        return new Vector3(0, SceneUnits.M(160), 0);
    }

    private void Globe(Parts p)
    {
        var brass = Metal("#B8913E", 0.35f);
        Cylinder(p, shared.WoodDark, 46, 42, 14, new Vector3(0, 7, 0));
        Cylinder(p, brass, 5, 5, 40, new Vector3(0, 34, 0), segments: 10);
        var globe = new StandardMaterial3D { AlbedoTexture = GlobeTexture(), Roughness = 0.45f, TextureFilter = BaseMaterial3D.TextureFilterEnum.LinearWithMipmaps };
        var tilt = Basis.FromEuler(new Vector3(0, 0, -0.41f));
        var centre = new Vector3(0, 104, 0);
        p.Add(new SphereMesh { Radius = SceneUnits.M(50), Height = SceneUnits.M(100), RadialSegments = 32, Rings = 16 }, globe, new Transform3D(tilt * new Basis(Vector3.Up, 1.2f), Mm(centre)));
        var meridian = tilt * new Basis(Vector3.Up, 0.6f) * Basis.FromEuler(new Vector3(Mathf.Pi / 2, 0, 0));
        p.Add(new TorusMesh { InnerRadius = SceneUnits.M(53), OuterRadius = SceneUnits.M(57), Rings = 40, RingSegments = 6 }, brass, new Transform3D(meridian, Mm(centre)));
    }

    private void Hourglass(Parts p)
    {
        var wood = shared.WoodDark;
        var glass = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.86f, 0.93f, 0.96f, 0.28f),
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            Roughness = 0.05f,
            MetallicSpecular = 0.9f,
        };
        var sand = Matte("#D8B878", 0.9f);
        Cylinder(p, wood, 29, 29, 9, new Vector3(0, 4.5f, 0));
        Cylinder(p, wood, 29, 29, 9, new Vector3(0, 135.5f, 0));
        foreach (var angle in new[] { 0.5f, 2.6f, 4.7f })
        {
            Cylinder(p, wood, 3, 3, 122, new Vector3(23 * Mathf.Cos(angle), 70, 23 * Mathf.Sin(angle)), segments: 8);
        }

        Cylinder(p, sand, 18, 5, 22, new Vector3(0, 20, 0));
        Cylinder(p, sand, 3, 11, 14, new Vector3(0, 82, 0));
        Cylinder(p, glass, 21, 3, 61, new Vector3(0, 39.5f, 0));
        Cylinder(p, glass, 3, 21, 61, new Vector3(0, 100.5f, 0));
    }

    private void Frame(Parts p, int variant)
    {
        var lean = Basis.FromEuler(new Vector3(-0.2f, 0, 0));
        var frame = variant % 2 == 0 ? Metal("#B8913E", 0.4f) : (Material)shared.WoodDark;
        var picture = new StandardMaterial3D { AlbedoTexture = PictureTexture(variant), Roughness = 0.7f, TextureFilter = BaseMaterial3D.TextureFilterEnum.LinearWithMipmaps };
        var origin = new Vector3(0, 0, 10);
        void Part(Material m, Vector3 size, Vector3 centre) =>
            p.Add(new BoxMesh { Size = Mm(size) }, m, new Transform3D(lean, Mm(origin + (lean * centre))));

        Part(frame, new Vector3(130, 14, 12), new Vector3(0, 7, 0));
        Part(frame, new Vector3(130, 14, 12), new Vector3(0, 163, 0));
        Part(frame, new Vector3(14, 170, 12), new Vector3(-58, 85, 0));
        Part(frame, new Vector3(14, 170, 12), new Vector3(58, 85, 0));
        Part(Matte("#F1EADB"), new Vector3(104, 144, 6), new Vector3(0, 85, -2));

        // The picture: a quad slightly in front of the mat, UV-mapped whole.
        var quad = new QuadMesh { Size = Mm(new Vector2(86, 120)) };
        p.Add(quad, picture, new Transform3D(lean, Mm(origin + (lean * new Vector3(0, 85, 1.2f)))));

        // Stand behind.
        p.Add(new BoxMesh { Size = Mm(new Vector3(10, 120, 4)) }, frame, new Transform3D(Basis.FromEuler(new Vector3(0.35f, 0, 0)), Mm(new Vector3(0, 58, -22))));
    }

    private void BookStack(Parts p, int variant)
    {
        var y = 0f;
        var sizes = new[] { (190f, 32f, 140f), (176f, 26f, 128f), (160f, 22f, 118f) };
        var count = 2 + (variant % 2);
        for (var i = 0; i < count; i++)
        {
            var (w, t, d) = sizes[i];
            var color = Matte(BookColors[((variant * 3) + i) % BookColors.Length], 0.8f);
            var yaw = new Basis(Vector3.Up, (((i * 5) + variant) % 3 - 1) * 0.05f);
            var shiftX = (((i * 3) + variant) % 3 - 1) * 6f;
            void Part(Material m, Vector3 size, Vector3 centre) =>
                p.Add(new BoxMesh { Size = Mm(size) }, m, new Transform3D(yaw, Mm(new Vector3(shiftX, y, 0) + (yaw * centre))));

            Part(color, new Vector3(w, 2.5f, d), new Vector3(0, 1.25f, 0));
            Part(color, new Vector3(w, 2.5f, d), new Vector3(0, t - 1.25f, 0));
            Part(color, new Vector3(w, t, 3), new Vector3(0, t / 2, (d / 2) - 1.5f));
            Part(shared.Pages, new Vector3(w - 6, t - 5, d - 6), new Vector3(0, t / 2, -1));
            y += t;
        }
    }

    private void Snowman(Parts p, int variant)
    {
        var white = Plastic("#F2F2F0");
        var black = Plastic("#1B2A34");
        var bricks = new List<BrickPart>
        {
            new(-3, -2, 3, 2, 0, 2 * BrickH, white),
            new(-2, -2, 2, 2, 2 * BrickH, 4 * BrickH, white),
            new(-2, -2, 2, 2, 4 * BrickH, (4 * BrickH) + PlateH, Plastic(ScarfColors[variant])),
            new(-2, -2, 2, 2, (4 * BrickH) + PlateH, (5 * BrickH) + (3 * PlateH), white),
            new(-2, -2, 2, 2, (5 * BrickH) + (3 * PlateH), (5 * BrickH) + (4 * PlateH), black),
            new(-1, -1, 1, 1, (5 * BrickH) + (4 * PlateH), (7 * BrickH) + (4 * PlateH), black),
        };
        Bricks(p, bricks);
        var front = 2 * Stud;
        var headMid = (4 * BrickH) + PlateH + 10;
        Box(p, black, 4, 4, 1.2f, -5, headMid + 3, front + 0.6f);
        Box(p, black, 4, 4, 1.2f, 5, headMid + 3, front + 0.6f);
        Cylinder(p, Plastic("#DA8540"), 2.6f, 0.6f, 12, new Vector3(0, headMid - 2, front + 6), Basis.FromEuler(new Vector3(Mathf.Pi / 2, 0, 0)), 8);
        foreach (var by in new[] { 26f, 34f })
        {
            Box(p, black, 3.5f, 3.5f, 1.2f, 0, by, front + 0.6f);
        }
    }

    private void Tree(Parts p)
    {
        var green = Plastic("#237841");
        var dark = Plastic("#184632");
        var bricks = new List<BrickPart>
        {
            new(-1, -1, 1, 1, 0, 2 * BrickH, Plastic("#583927")),
            new(-3, -3, 3, 3, 2 * BrickH, 3 * BrickH, green),
            new(-2, -2, 2, 2, 3 * BrickH, 4 * BrickH, dark),
            new(-1, -1, 1, 1, 4 * BrickH, 5 * BrickH, green),
            new(0, 0, 1, 1, 5 * BrickH, (5 * BrickH) + (2 * PlateH), Plastic("#F2CD37")),
        };
        Bricks(p, bricks);
        var red = Plastic("#C4281C");
        foreach (var (x, y, z) in new[] { (-20f, 3 * BrickH, 20f), (20f, 3 * BrickH, 4f), (-4f, 3 * BrickH, 20f), (12f, 4 * BrickH, 12f) })
        {
            Sphere(p, red, 2.8f, x, y + 2.6f, z);
        }
    }

    private void Robot(Parts p, int variant)
    {
        var grey = Plastic("#A0A5A9");
        var dark = Plastic("#6C6E68");
        var body = Plastic(RobotColors[variant]);
        var bricks = new List<BrickPart>
        {
            new(-2, -1, -1, 1, 0, 2 * BrickH, dark),
            new(1, -1, 2, 1, 0, 2 * BrickH, dark),
            new(-2, -1, 2, 1, 2 * BrickH, (2 * BrickH) + PlateH, grey),
            new(-2, -1, 2, 1, (2 * BrickH) + PlateH, (4 * BrickH) + PlateH, body),
            new(-3, -1, -2, 1, (2 * BrickH) + (2 * PlateH), (4 * BrickH) + PlateH, grey),
            new(2, -1, 3, 1, (2 * BrickH) + (2 * PlateH), (4 * BrickH) + PlateH, grey),
            new(-1, -1, 1, 1, (4 * BrickH) + PlateH, (4 * BrickH) + (2 * PlateH), dark),
            new(-2, -1, 2, 1, (4 * BrickH) + (2 * PlateH), (5 * BrickH) + (3 * PlateH), Plastic("#D7DADC")),
        };
        Bricks(p, bricks);
        var front = Stud;
        var headMid = (4 * BrickH) + (2 * PlateH) + 8;
        var eye = Glow("#5FE3F0", 1.2f);
        Box(p, eye, 5, 5, 1.2f, -6, headMid + 1, front + 0.6f);
        Box(p, eye, 5, 5, 1.2f, 6, headMid + 1, front + 0.6f);
        Box(p, Plastic("#1B2A34"), 12, 1.6f, 1.2f, 0, headMid - 5, front + 0.6f);
        Box(p, Plastic("#F2CD37"), 8, 8, 1.2f, 0, (3 * BrickH) + PlateH, front + 0.6f);
        var top = (5 * BrickH) + (3 * PlateH) + 1.7f;
        Cylinder(p, dark, 0.9f, 0.9f, 12, new Vector3(-4, top + 6, 0), segments: 6);
        Sphere(p, Plastic("#C4281C"), 2.6f, -4, top + 13, 0);
    }

    private void Duck(Parts p, int variant)
    {
        var yellow = Plastic(variant % 2 == 0 ? "#F2CD37" : "#F2F2F0");
        var bricks = new List<BrickPart>
        {
            new(-3, -2, 3, 2, 0, BrickH, yellow),
            new(-3, -2, 1, 2, BrickH, BrickH + (2 * PlateH), yellow),
            new(-4, -1, -3, 1, BrickH + PlateH, BrickH + (2 * PlateH), yellow),
            new(-4, -1, -2, 1, BrickH + (2 * PlateH), BrickH + (3 * PlateH), yellow),
            new(1, -1, 3, 1, BrickH, 3 * BrickH, yellow),
        };
        Bricks(p, bricks);
        var orange = Plastic("#DA8540");
        Box(p, orange, 12, 4, 10, 28, 19, 0);
        Box(p, orange, 10, 2.4f, 9, 27, 15.6f, 0);
        var black = Plastic("#1B2A34");
        Box(p, black, 3, 3, 1.2f, 19, 23.5f, Stud + 0.6f);
        Box(p, black, 3, 3, 1.2f, 19, 23.5f, -Stud - 0.6f);
    }

    // ── Brick helper ────────────────────────────────────────────────────────────────────────────────────────

    /// <summary>A brick on the stud grid: x/z in studs (end exclusive), heights in mm.</summary>
    private readonly record struct BrickPart(int X0, int Z0, int X1, int Z1, float Y0, float Y1, Material Material);

    /// <summary>Emits the bricks and the studs on their tops that no other brick covers.</summary>
    private static void Bricks(Parts p, IReadOnlyList<BrickPart> bricks)
    {
        foreach (var b in bricks)
        {
            var size = new Vector3(((b.X1 - b.X0) * Stud) - 0.2f, b.Y1 - b.Y0, ((b.Z1 - b.Z0) * Stud) - 0.2f);
            var centre = new Vector3((b.X0 + b.X1) * Stud / 2, (b.Y0 + b.Y1) / 2, (b.Z0 + b.Z1) * Stud / 2);
            p.Add(new BoxMesh { Size = Mm(size) }, b.Material, new Transform3D(Basis.Identity, Mm(centre)));

            for (var x = b.X0; x < b.X1; x++)
            {
                for (var z = b.Z0; z < b.Z1; z++)
                {
                    var covered = bricks.Any(o => Math.Abs(o.Y0 - b.Y1) < 0.01f && x >= o.X0 && x < o.X1 && z >= o.Z0 && z < o.Z1);
                    if (!covered)
                    {
                        Cylinder(p, b.Material, 2.4f, 2.4f, 1.7f, new Vector3((x + 0.5f) * Stud, b.Y1 + 0.85f, (z + 0.5f) * Stud), segments: 12);
                    }
                }
            }
        }
    }

    // ── Primitive helpers (millimetres in, metres out) ─────────────────────────────────────────────────────

    private static Vector3 Mm(Vector3 v) => new(SceneUnits.M(v.X), SceneUnits.M(v.Y), SceneUnits.M(v.Z));

    private static Vector2 Mm(Vector2 v) => new(SceneUnits.M(v.X), SceneUnits.M(v.Y));

    private static void Box(Parts p, Material m, float sx, float sy, float sz, float x, float y, float z) =>
        p.Add(new BoxMesh { Size = Mm(new Vector3(sx, sy, sz)) }, m, new Transform3D(Basis.Identity, Mm(new Vector3(x, y, z))));

    private static void Cylinder(Parts p, Material m, float rBottom, float rTop, float height, Vector3 centre, Basis? basis = null, int segments = 24) =>
        p.Add(
            new CylinderMesh { BottomRadius = SceneUnits.M(rBottom), TopRadius = SceneUnits.M(rTop), Height = SceneUnits.M(height), RadialSegments = segments, Rings = 1 },
            m,
            new Transform3D(basis ?? Basis.Identity, Mm(centre)));

    private static void Sphere(Parts p, Material m, float radius, float x, float y, float z) =>
        p.Add(new SphereMesh { Radius = SceneUnits.M(radius), Height = SceneUnits.M(2 * radius), RadialSegments = 16, Rings = 8 }, m, new Transform3D(Basis.Identity, Mm(new Vector3(x, y, z))));

    private static void Ellipsoid(Parts p, Material m, Vector3 centre, Vector3 radii) =>
        p.Add(new SphereMesh { Radius = 0.5f, Height = 1f, RadialSegments = 12, Rings = 6 }, m, new Transform3D(Basis.FromScale(Mm(radii * 2)), Mm(centre)));

    /// <summary>A leaf: flattened ellipsoid leaning outward by <paramref name="tilt"/> towards <paramref name="angle"/>.</summary>
    private static void Leaf(Parts p, Material m, Vector3 root, float angle, float tilt, float length, float width, float thickness)
    {
        var basis = new Basis(Vector3.Up, angle) * new Basis(Vector3.Back, -tilt) * Basis.FromScale(Mm(new Vector3(thickness, length, width)));
        var direction = new Basis(Vector3.Up, angle) * new Vector3(Mathf.Sin(tilt), Mathf.Cos(tilt), 0);
        p.Add(new SphereMesh { Radius = 0.5f, Height = 1f, RadialSegments = 10, Rings = 6 }, m, new Transform3D(basis, Mm(root + (direction * length * 0.45f))));
    }

    // ── Materials ───────────────────────────────────────────────────────────────────────────────────────────

    private StandardMaterial3D Cached(string key, Func<StandardMaterial3D> create)
    {
        if (!_materials.TryGetValue(key, out var material))
        {
            material = create();
            _materials[key] = material;
        }

        return material;
    }

    private StandardMaterial3D Matte(string color, float roughness = 0.85f) =>
        Cached($"matte{color}{roughness}", () => SceneMaterials.Lit(new Color(color), roughness));

    private StandardMaterial3D Glazed(string color, float roughness) =>
        Cached($"glazed{color}{roughness}", () =>
        {
            var material = SceneMaterials.Lit(new Color(color), roughness);
            material.MetallicSpecular = 0.65f;
            return material;
        });

    private StandardMaterial3D Metal(string color, float roughness) =>
        Cached($"metal{color}{roughness}", () =>
        {
            var material = SceneMaterials.Lit(new Color(color), roughness);
            material.Metallic = 0.75f;
            return material;
        });

    private StandardMaterial3D Plastic(string color) =>
        Cached($"plastic{color}", () =>
        {
            var material = SceneMaterials.Lit(new Color(color), 0.28f);
            material.MetallicSpecular = 0.7f;
            return material;
        });

    private StandardMaterial3D Glow(string color, float energy) =>
        Cached($"glow{color}{energy}", () => new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            AlbedoColor = new Color(new Color(color).R * energy, new Color(color).G * energy, new Color(color).B * energy),
        });

    // ── Textures ────────────────────────────────────────────────────────────────────────────────────────────

    private ImageTexture? _globe;

    /// <summary>Antique globe: tan-and-green land on a muted sea, from 3D noise on the sphere (no seam).</summary>
    private ImageTexture GlobeTexture()
    {
        if (_globe is not null)
        {
            return _globe;
        }

        using var noise = new FastNoiseLite { Seed = 5, Frequency = 1.4f, FractalOctaves = 4, NoiseType = FastNoiseLite.NoiseTypeEnum.Simplex };
        const int width = 256, height = 128;
        using var image = Image.CreateEmpty(width, height, false, Image.Format.Rgb8);
        var sea = new Color("#4F7F95");
        var deep = new Color("#3C6478");
        var sand = new Color("#C9B27C");
        var green = new Color("#8FA46A");
        for (var y = 0; y < height; y++)
        {
            var lat = (0.5f - ((y + 0.5f) / height)) * Mathf.Pi;
            for (var x = 0; x < width; x++)
            {
                var lon = (x + 0.5f) / width * Mathf.Tau;
                var n = noise.GetNoise3D(Mathf.Cos(lat) * Mathf.Cos(lon), Mathf.Sin(lat), Mathf.Cos(lat) * Mathf.Sin(lon));
                Color c;
                if (Mathf.Abs(Mathf.Sin(lat)) > 0.94f)
                {
                    c = new Color("#E9E4D6");
                }
                else if (n > 0.1f)
                {
                    c = sand.Lerp(green, Mathf.Clamp((n - 0.1f) * 3f, 0, 1));
                }
                else
                {
                    c = deep.Lerp(sea, Mathf.Clamp((n + 0.5f) * 1.6f, 0, 1));
                }

                image.SetPixel(x, y, c);
            }
        }

        image.GenerateMipmaps();
        _globe = ImageTexture.CreateFromImage(image);
        return _globe;
    }

    /// <summary>A tiny landscape painting: sky gradient, sun or moon, two rows of hills; palette by variant.</summary>
    private static ImageTexture PictureTexture(int variant)
    {
        var palettes = new[]
        {
            ("#F2B880", "#F7E1BD", "#FFF1D6", "#7C8F5E", "#4F6545"), // dusk
            ("#8DB7D9", "#DDEBF2", "#FFFFFF", "#86A76A", "#55744A"), // day
            ("#22304F", "#4A5A7E", "#F3EBC8", "#3B4A5E", "#232D3C"), // night
            ("#E9C8A8", "#F4E6D2", "#C8553D", "#B98B5F", "#7D5A3C"), // desert
        };
        var (skyTop, skyLow, sun, hillFar, hillNear) = palettes[variant % palettes.Length];
        const int width = 64, height = 90;
        using var image = Image.CreateEmpty(width, height, false, Image.Format.Rgb8);
        var top = new Color(skyTop);
        var low = new Color(skyLow);
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var t = (float)y / height;
                var c = top.Lerp(low, Mathf.Clamp(t * 1.6f, 0, 1));
                var dx = x - 42;
                var dy = y - 30;
                if ((dx * dx) + (dy * dy) < 64)
                {
                    c = new Color(sun);
                }

                var far = 52 + (6 * Mathf.Sin((x * 0.11f) + variant));
                var near = 64 + (8 * Mathf.Sin((x * 0.07f) + 2 + variant));
                if (y > near)
                {
                    c = new Color(hillNear);
                }
                else if (y > far)
                {
                    c = new Color(hillFar);
                }

                image.SetPixel(x, y, c);
            }
        }

        image.GenerateMipmaps();
        return ImageTexture.CreateFromImage(image);
    }

    /// <summary>Collects primitives into one surface per material.</summary>
    private sealed class Parts
    {
        private readonly Dictionary<Material, SurfaceTool> _tools = [];
        private readonly List<Material> _order = [];

        /// <summary>Uniform scale applied to everything added (brick figures are built at stud scale, shown larger).</summary>
        public float Scale { get; set; } = 1f;

        /// <summary>Appends a copy of <paramref name="mesh"/> and frees it: callers pass throwaway primitives.</summary>
        public void Add(Mesh mesh, Material material, Transform3D transform)
        {
            if (!Mathf.IsEqualApprox(Scale, 1f))
            {
                transform = new Transform3D(Basis.FromScale(Vector3.One * Scale), Vector3.Zero) * transform;
            }

            if (!_tools.TryGetValue(material, out var tool))
            {
                tool = new SurfaceTool();
                tool.Begin(Mesh.PrimitiveType.Triangles);
                _tools[material] = tool;
                _order.Add(material);
            }

            tool.AppendFrom(mesh, 0, transform);
            mesh.Dispose();
        }

        public ArrayMesh Build()
        {
            var mesh = new ArrayMesh();
            foreach (var material in _order)
            {
                using var tool = _tools[material];
                tool.Commit(mesh);
                mesh.SurfaceSetMaterial(mesh.GetSurfaceCount() - 1, material);
            }

            _tools.Clear();

            return mesh;
        }
    }
}
