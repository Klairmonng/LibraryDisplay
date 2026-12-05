using Godot;
using LibraryDisplay.Core.Domain;

namespace LibraryDisplay.Game.Scene;

/// <summary>Materials shared by every bookcase and book, plus factories for the per-book ones.</summary>
public sealed class SceneMaterials
{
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
