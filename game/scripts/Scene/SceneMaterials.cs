using Godot;
using LibraryDisplay.Core.Domain;

namespace LibraryDisplay.Game.Scene;

/// <summary>Materials and sign text colour for one concrete <see cref="BookcaseStyle"/>.</summary>
public sealed record BookcasePalette(
    StandardMaterial3D Main,
    StandardMaterial3D Dark,
    StandardMaterial3D Accent,
    StandardMaterial3D SignFrame,
    StandardMaterial3D SignFace,
    Color SignTextColor);

/// <summary>Materials shared by every bookcase and book, plus factories for the per-book ones.</summary>
public sealed class SceneMaterials : IDisposable
{
    private const float WoodNormalScale = 0.10f;
    private const float ClothNormalScale = 0.12f;

    private static readonly (string Hex, float Roughness)[] PageTints =
    [
        ("#F4EFE4", 0.90f), // bright white
        ("#EDE3CC", 0.92f), // warm cream
        ("#E7DCBE", 0.92f), // soft ivory
        ("#DECFA9", 0.94f), // aged cream
        ("#D4C096", 0.95f), // vintage warm
    ];

    private static readonly int[] MassMarketPagePool = [2, 3, 3, 4, 4];
    private static readonly int[] HardcoverPagePool = [0, 1, 1, 2, 3];

    private readonly Dictionary<BookcaseStyle, BookcasePalette> _palettes = [];
    private readonly List<GodotObject> _owned = [];
    private readonly StandardMaterial3D[] _pageVariants;
    private readonly ImageTexture _softShadow;

    public SceneMaterials()
    {
        WoodGrain = Track(ProceduralTextures.WoodGrain());
        WoodNormal = Track(ProceduralTextures.WoodNormal());
        ClothNoise = Track(ProceduralTextures.ClothNoise());
        ClothNormal = Track(ProceduralTextures.ClothNormal());
        PageEdges = Track(ProceduralTextures.PageEdges());
        _softShadow = Track(ProceduralTextures.SoftShadow());

        Wood = Track(WoodMaterial("#73492D", 0.7f));
        WoodDark = Track(WoodMaterial("#3E281A", 0.85f));
        SignPaint = Track(ClothMaterial("#D8C9AC", 0.88f));

        _pageVariants = new StandardMaterial3D[PageTints.Length];
        for (var i = 0; i < PageTints.Length; i++)
        {
            var (hex, roughness) = PageTints[i];
            var page = Lit(new Color(hex), roughness);
            page.AlbedoTexture = PageEdges;
            page.Uv1Scale = new Vector3(4, 16, 1);
            _pageVariants[i] = Track(page);
        }

        Pages = _pageVariants[1];
        Endpaper = Track(new StandardMaterial3D
        {
            // Faces the key light head-on when a book is open; unshaded keeps it paper-toned instead of blown white.
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            AlbedoColor = new Color("#CBBD9E"),
            AlbedoTexture = ClothNoise,
            Uv1Scale = new Vector3(6, 6, 1),
        });
        EndpaperLit = Track(new StandardMaterial3D
        {
            AlbedoColor = new Color("#E6DCC5"),
            Roughness = 0.90f,
            AlbedoTexture = ClothNoise,
            NormalEnabled = true,
            NormalTexture = ClothNormal,
            NormalScale = 0.15f,
            Uv1Scale = new Vector3(6, 6, 1),
            TextureFilter = BaseMaterial3D.TextureFilterEnum.LinearWithMipmapsAnisotropic,
        });
        Device = Track(Lit(new Color("#2A2B2F"), 0.38f));
        Device.Metallic = 0.1f;
        Screen = Track(Lit(new Color("#C9C7BE"), 0.6f));
        Plastic = Track(Lit(new Color("#C8D2DC"), 0.18f));
        Plastic.MetallicSpecular = 0.8f;
        ContactShadow = Track(new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            AlbedoColor = new Color(0, 0, 0, 0.55f),
            AlbedoTexture = _softShadow,
        });
        ContactShadowMesh = Track(new PlaneMesh { Size = new Vector2(1.3f, 0.75f) });
    }

    public ImageTexture WoodGrain { get; }
    public ImageTexture WoodNormal { get; }
    public ImageTexture ClothNoise { get; }
    public ImageTexture ClothNormal { get; }
    public ImageTexture PageEdges { get; }

    public StandardMaterial3D Wood { get; }
    public StandardMaterial3D WoodDark { get; }
    public StandardMaterial3D SignPaint { get; }
    public StandardMaterial3D Pages { get; }

    /// <summary>Inside of a front cover (unshaded legacy material).</summary>
    public StandardMaterial3D Endpaper { get; }

    /// <summary>Lit warm cream endpaper for overhang rims, inner spine backing, and inside covers.</summary>
    public StandardMaterial3D EndpaperLit { get; }

    public StandardMaterial3D Device { get; }
    public StandardMaterial3D Screen { get; }
    public StandardMaterial3D Plastic { get; }

    /// <summary>Soft dark patch under furniture: grounds the bookcases without a visible floor (works see-through too).</summary>
    public StandardMaterial3D ContactShadow { get; }

    public PlaneMesh ContactShadowMesh { get; }

    /// <summary>Deterministic tinted/striated page material for one book, biased subtly by format.</summary>
    public StandardMaterial3D PagesFor(Book book)
    {
        ArgumentNullException.ThrowIfNull(book);
        var slot = (int)(SceneUnits.Hash(book.Id) % (uint)PageTints.Length);
        var index = book.Format switch
        {
            BookFormat.MassMarket => MassMarketPagePool[slot],
            BookFormat.Hardcover => HardcoverPagePool[slot],
            _ => slot,
        };
        return _pageVariants[index];
    }

    public void Dispose()
    {
        var freed = new HashSet<GodotObject>();
        foreach (var item in _owned)
        {
            if (freed.Add(item))
            {
                item.Dispose();
            }
        }

        _owned.Clear();
        _palettes.Clear();
    }

    /// <summary>Cached material and sign palette for a bookcase style (<see cref="BookcaseStyle.Auto"/> falls back to ClassicOak).</summary>
    public BookcasePalette PaletteFor(BookcaseStyle style)
    {
        var key = style == BookcaseStyle.Auto ? BookcaseStyle.ClassicOak : style;
        if (!_palettes.TryGetValue(key, out var palette))
        {
            palette = CreatePalette(key);
            _palettes[key] = palette;
        }

        return palette;
    }

    private BookcasePalette CreatePalette(BookcaseStyle style) => style switch
    {
        BookcaseStyle.DarkStudy => CreateDarkStudyPalette(),
        BookcaseStyle.Gothic => CreateGothicPalette(),
        BookcaseStyle.SciFi => CreateSciFiPalette(),
        BookcaseStyle.Modern => CreateModernPalette(),
        _ => new BookcasePalette(
            Main: Wood,
            Dark: WoodDark,
            Accent: Track(WoodMaterial("#5A3922", 0.75f)),
            SignFrame: WoodDark,
            SignFace: SignPaint,
            SignTextColor: new Color("#3A2718")),
    };

    private BookcasePalette CreateDarkStudyPalette()
    {
        var accent = Track(MetalMaterial("#B8913E", 0.35f, 0.72f));
        return new BookcasePalette(
            Main: Track(WoodMaterial("#4B261B", 0.65f)),
            Dark: Track(WoodMaterial("#29140E", 0.8f)),
            Accent: accent,
            SignFrame: accent,
            SignFace: Track(ClothMaterial("#2A1812", 0.82f)),
            SignTextColor: new Color("#E8CC88"));
    }

    private BookcasePalette CreateGothicPalette()
    {
        var accent = Track(MetalMaterial("#594B3E", 0.48f, 0.55f));
        return new BookcasePalette(
            Main: Track(WoodMaterial("#362B29", 0.76f)),
            Dark: Track(WoodMaterial("#1E1818", 0.88f)),
            Accent: accent,
            SignFrame: accent,
            SignFace: Track(ClothMaterial("#262022", 0.85f)),
            SignTextColor: new Color("#E2D6C0"));
    }

    private BookcasePalette CreateSciFiPalette()
    {
        var accent = Track(MetalMaterial("#5D7E98", 0.28f, 0.78f));
        return new BookcasePalette(
            Main: Track(MetalMaterial("#343C47", 0.42f, 0.65f)),
            Dark: Track(MetalMaterial("#1F252E", 0.52f, 0.5f)),
            Accent: accent,
            SignFrame: accent,
            SignFace: Track(Lit(new Color("#1A222C"), 0.55f)),
            SignTextColor: new Color("#CFE6F7"));
    }

    private BookcasePalette CreateModernPalette()
    {
        var dark = Track(WoodMaterial("#B49F84", 0.8f));
        return new BookcasePalette(
            Main: Track(WoodMaterial("#D8C8B0", 0.72f)),
            Dark: dark,
            Accent: Track(Lit(new Color("#EFE9DD"), 0.68f)),
            SignFrame: dark,
            SignFace: Track(ClothMaterial("#F4EFE5", 0.85f)),
            SignTextColor: new Color("#342C26"));
    }

    private T Track<T>(T item)
        where T : GodotObject
    {
        _owned.Add(item);
        return item;
    }

    private StandardMaterial3D WoodMaterial(string hex, float roughness)
    {
        var material = Lit(new Color(hex), roughness);
        material.AlbedoTexture = WoodGrain;
        material.NormalEnabled = true;
        material.NormalTexture = WoodNormal;
        material.NormalScale = WoodNormalScale;
        return material;
    }

    private StandardMaterial3D ClothMaterial(string hex, float roughness)
    {
        var material = Lit(new Color(hex), roughness);
        material.AlbedoTexture = ClothNoise;
        material.NormalEnabled = true;
        material.NormalTexture = ClothNormal;
        material.NormalScale = ClothNormalScale;
        return material;
    }

    private static StandardMaterial3D MetalMaterial(string hex, float roughness, float metallic)
    {
        var material = Lit(new Color(hex), roughness);
        material.Metallic = metallic;
        return material;
    }

    /// <summary>Book cloth/paper in the spine colour with a faint weave and normal bump (back cover, board edges, placeholder cover).</summary>
    public StandardMaterial3D Cloth(Rgb color)
    {
        var material = Lit(color.ToColor(), 0.82f);
        material.AlbedoTexture = ClothNoise;
        material.NormalEnabled = true;
        material.NormalTexture = ClothNormal;
        material.NormalScale = ClothNormalScale;
        material.Uv1Scale = new Vector3(8, 8, 1);
        return material;
    }

    /// <summary>A baked texture (spine or cover) shown as-is under the scene lights.</summary>
    public static StandardMaterial3D Textured(Texture2D texture, float roughness = 0.78f)
    {
        var material = Lit(Colors.White, roughness);
        material.AlbedoTexture = texture;
        return material;
    }

    /// <summary>
    /// A summary page: shown as rendered (unshaded) so the text keeps its contrast whatever the light; the slight
    /// grey keeps the paper from glowing brighter than the rest of the book.
    /// </summary>
    public static StandardMaterial3D Page(Texture2D texture)
    {
        return new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            AlbedoColor = new Color(0.9f, 0.9f, 0.9f),
            AlbedoTexture = texture,
            TextureFilter = BaseMaterial3D.TextureFilterEnum.LinearWithMipmapsAnisotropic,
        };
    }

    public static StandardMaterial3D Lit(Color color, float roughness)
    {
        return new StandardMaterial3D
        {
            AlbedoColor = color,
            Roughness = roughness,
            TextureFilter = BaseMaterial3D.TextureFilterEnum.LinearWithMipmapsAnisotropic,
        };
    }
}
