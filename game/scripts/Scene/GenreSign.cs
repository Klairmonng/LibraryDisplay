using Godot;
using LibraryDisplay.Core.Domain;

namespace LibraryDisplay.Game.Scene;

/// <summary>A painted plaque on top of a genre's bookcase(s); clicking it glides to the genre.</summary>
public partial class GenreSign : Node3D
{
    public const float PlaqueWidth = 0.44f;
    public const float PlaqueHeight = 0.095f;
    private const float FrameBorder = 0.008f;
    private const float FeetHeight = 0.028f;
    private const float FaceFrontZ = 0.011f;
    private const int FontSize = 128;
    private const float MinFitScale = 44f / FontSize;
    private const float PixelSize = 0.000368f;
    private const string PlaqueModelPath = "res://assets/models/bookcases/sign_plaque.glb";

    private MeshInstance3D _plaque = null!;

    public Genre Genre { get; private set; } = null!;

    /// <summary>Total height above the bookcase top (for camera framing).</summary>
    public static float TotalHeight => FeetHeight + PlaqueHeight + (2 * FrameBorder);

    public static Mesh LoadPlaqueMesh() => BookcaseNode.LoadModelMesh(PlaqueModelPath);

    public void Setup(Genre genre, BookcaseStyle style, Mesh plaqueMesh, Font font, SceneMaterials materials, Action onClick)
    {
        ArgumentNullException.ThrowIfNull(genre);
        ArgumentNullException.ThrowIfNull(plaqueMesh);
        ArgumentNullException.ThrowIfNull(font);
        ArgumentNullException.ThrowIfNull(materials);
        Genre = genre;
        Name = $"Sign{genre.Id}";
        var palette = materials.PaletteFor(style);

        var plaque = new MeshInstance3D { Name = "Plaque", Mesh = plaqueMesh };
        var surfaces = plaqueMesh.GetSurfaceCount();
        for (var i = 0; i < surfaces; i++)
        {
            var matName = plaqueMesh.SurfaceGetMaterial(i)?.ResourceName;
            var material = matName == "BookcaseDark" || (matName is null && i == 1)
                ? palette.SignFace
                : palette.SignFrame;
            plaque.SetSurfaceOverrideMaterial(i, material);
        }

        AddChild(plaque);
        _plaque = plaque;

        var centreY = FeetHeight + FrameBorder + (PlaqueHeight / 2);

        // Smooth antialiased text with trilinear mipmaps + anisotropic filtering (no 1-bit AlphaCut jaggies).
        var label = new Label3D
        {
            Name = "Label",
            Text = genre.Name,
            Font = font,
            FontSize = FontSize,
            PixelSize = PixelSize * FitScale(font, genre.Name),
            Modulate = palette.SignTextColor,
            OutlineSize = 0,
            Shaded = true,
            DoubleSided = false,
            AlphaCut = Label3D.AlphaCutMode.Disabled,
            TextureFilter = BaseMaterial3D.TextureFilterEnum.LinearWithMipmapsAnisotropic,
            RenderPriority = 1,
            Position = new Vector3(0, centreY - 0.002f, FaceFrontZ + 0.0012f),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };
        AddChild(label);

        var target = ClickTarget.Box("Click", new Vector3(PlaqueWidth + (2 * FrameBorder), PlaqueHeight + 0.02f, 0.06f), onClick);
        target.Position = new Vector3(0, centreY, 0);
        AddChild(target);
    }

    /// <summary>A picked genre's sign glows briefly in the accent colour (spec §3.8 arrival), then fades.</summary>
    public void Glow(Color accent, double seconds)
    {
        var centre = new Vector3(0, FeetHeight + FrameBorder + (PlaqueHeight / 2), 0);
        var hull = OutlineGlow.Hull("Glow", _plaque.Mesh, centre, 0.007f);
        _plaque.AddChild(hull);
        var tween = CreateTween();
        tween.TweenMethod(
            Callable.From<float>(t => OutlineGlow.SetColor(hull, new Color(accent, 0.95f * Mathf.Min(1f, t * 5f) * (1f - t)))),
            0f,
            1f,
            seconds);
        tween.TweenCallback(Callable.From(hull.QueueFree));
    }

    /// <summary>
    /// Shrink factor so the text fits 88 % of the plaque width (genre names can be long or Cyrillic). Long names are
    /// scaled down instead of drawn at a smaller font size: every font size keeps its own glyph cache in memory.
    /// </summary>
    private static float FitScale(Font font, string text)
    {
        var width = font.GetStringSize(text, HorizontalAlignment.Left, -1, FontSize).X * PixelSize;
        var available = PlaqueWidth * 0.88f;
        return width <= available ? 1f : Math.Max(MinFitScale, available / width);
    }
}
