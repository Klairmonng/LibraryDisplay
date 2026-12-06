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
public sealed class SceneMaterials
{
    private readonly Dictionary<BookcaseStyle, BookcasePalette> _palettes = [];

    public SceneMaterials()
    {
        WoodGrain = ProceduralTextures.WoodGrain();
        ClothNoise = ProceduralTextures.ClothNoise();

        Wood = Lit(new Color("#73492D"), 0.7f);
        Wood.AlbedoTexture = WoodGrain;
        WoodDark = Lit(new Color("#3E281A"), 0.85f);
        WoodDark.AlbedoTexture = WoodGrain;
        SignPaint = Lit(new Color("#D8C9AC"), 0.88f);
        SignPaint.AlbedoTexture = ClothNoise;
        Pages = Lit(new Color("#EDE3CC"), 0.92f);
        Endpaper = new StandardMaterial3D
        {
            // Faces the key light head-on when a book is open; unshaded keeps it paper-toned instead of blown white.
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            AlbedoColor = new Color("#CBBD9E"),
            AlbedoTexture = ClothNoise,
            Uv1Scale = new Vector3(6, 6, 1),
        };
        Device = Lit(new Color("#2A2B2F"), 0.38f);
        Device.Metallic = 0.1f;
        Screen = Lit(new Color("#C9C7BE"), 0.6f);
        Plastic = Lit(new Color("#C8D2DC"), 0.18f);
        Plastic.MetallicSpecular = 0.8f;
        ContactShadow = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            AlbedoColor = new Color(0, 0, 0, 0.55f),
            AlbedoTexture = ProceduralTextures.SoftShadow(),
        };
    }

    public ImageTexture WoodGrain { get; }
    public ImageTexture ClothNoise { get; }

    public StandardMaterial3D Wood { get; }
    public StandardMaterial3D WoodDark { get; }
    public StandardMaterial3D SignPaint { get; }
    public StandardMaterial3D Pages { get; }

    /// <summary>Inside of a front cover (seen only when a book is open, next to the unshaded summary page).</summary>
    public StandardMaterial3D Endpaper { get; }
    public StandardMaterial3D Device { get; }
    public StandardMaterial3D Screen { get; }
    public StandardMaterial3D Plastic { get; }

    /// <summary>Soft dark patch under furniture: grounds the bookcases without a visible floor (works see-through too).</summary>
    public StandardMaterial3D ContactShadow { get; }

    public PlaneMesh ContactShadowMesh { get; } = new() { Size = new Vector2(1.3f, 0.75f) };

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
            Accent: WoodMaterial("#5A3922", 0.75f),
            SignFrame: WoodDark,
            SignFace: SignPaint,
            SignTextColor: new Color("#3A2718")),
    };

    private BookcasePalette CreateDarkStudyPalette()
    {
        var accent = MetalMaterial("#B8913E", 0.35f, 0.72f);
        return new BookcasePalette(
            Main: WoodMaterial("#4B261B", 0.65f),
            Dark: WoodMaterial("#29140E", 0.8f),
            Accent: accent,
            SignFrame: accent,
            SignFace: ClothMaterial("#2A1812", 0.82f),
            SignTextColor: new Color("#E8CC88"));
    }

    private BookcasePalette CreateGothicPalette()
    {
        var accent = MetalMaterial("#594B3E", 0.48f, 0.55f);
        return new BookcasePalette(
            Main: WoodMaterial("#362B29", 0.76f),
            Dark: WoodMaterial("#1E1818", 0.88f),
            Accent: accent,
            SignFrame: accent,
            SignFace: ClothMaterial("#262022", 0.85f),
            SignTextColor: new Color("#E2D6C0"));
    }

    private BookcasePalette CreateSciFiPalette()
    {
        var accent = MetalMaterial("#5D7E98", 0.28f, 0.78f);
        return new BookcasePalette(
            Main: MetalMaterial("#343C47", 0.42f, 0.65f),
            Dark: MetalMaterial("#1F252E", 0.52f, 0.5f),
            Accent: accent,
            SignFrame: accent,
            SignFace: Lit(new Color("#1A222C"), 0.55f),
            SignTextColor: new Color("#CFE6F7"));
    }

    private BookcasePalette CreateModernPalette()
    {
        var dark = WoodMaterial("#B49F84", 0.8f);
        return new BookcasePalette(
            Main: WoodMaterial("#D8C8B0", 0.72f),
            Dark: dark,
            Accent: Lit(new Color("#EFE9DD"), 0.68f),
            SignFrame: dark,
            SignFace: ClothMaterial("#F4EFE5", 0.85f),
            SignTextColor: new Color("#342C26"));
    }

    private StandardMaterial3D WoodMaterial(string hex, float roughness)
    {
        var material = Lit(new Color(hex), roughness);
        material.AlbedoTexture = WoodGrain;
        return material;
    }

    private StandardMaterial3D ClothMaterial(string hex, float roughness)
    {
        var material = Lit(new Color(hex), roughness);
        material.AlbedoTexture = ClothNoise;
        return material;
    }

    private static StandardMaterial3D MetalMaterial(string hex, float roughness, float metallic)
    {
        var material = Lit(new Color(hex), roughness);
        material.Metallic = metallic;
        return material;
    }

    /// <summary>Book cloth/paper in the spine colour with a faint weave (back cover, board edges, placeholder cover).</summary>
    public StandardMaterial3D Cloth(Rgb color)
    {
        var material = Lit(color.ToColor(), 0.82f);
        material.AlbedoTexture = ClothNoise;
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
