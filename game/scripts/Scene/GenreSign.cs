using Godot;
using LibraryDisplay.Core.Domain;

namespace LibraryDisplay.Game.Scene;

/// <summary>A painted plaque on top of a genre's bookcase(s); clicking it glides to the genre.</summary>
public partial class GenreSign : Node3D
{
    public const float PlaqueWidth = 0.44f;
    public const float PlaqueHeight = 0.095f;
    private const float PlaqueDepth = 0.018f;
    private const float FrameBorder = 0.008f;
    private const float FeetHeight = 0.028f;
    private const int FontSize = 112;
    private const float MinFitScale = 40f / FontSize;
    private const float PixelSize = 0.00042f;

    private MeshInstance3D _frame = null!;

    public Genre Genre { get; private set; } = null!;

    /// <summary>Total height above the bookcase top (for camera framing).</summary>
    public static float TotalHeight => FeetHeight + PlaqueHeight + (2 * FrameBorder);

    public void Setup(Genre genre, BookcaseStyle style, Font font, SceneMaterials materials, Action onClick)
    {
        Genre = genre;
        Name = $"Sign{genre.Id}";
        var palette = materials.PaletteFor(style);

        var frame = new MeshInstance3D
        {
            Name = "Frame",
            Mesh = new BoxMesh { Size = new Vector3(PlaqueWidth + (2 * FrameBorder), PlaqueHeight + (2 * FrameBorder), PlaqueDepth) },
            Position = new Vector3(0, FeetHeight + FrameBorder + (PlaqueHeight / 2), 0),
            MaterialOverride = palette.SignFrame,
        };
        AddChild(frame);
        _frame = frame;

        var face = new MeshInstance3D
        {
            Name = "Face",
            Mesh = new BoxMesh { Size = new Vector3(PlaqueWidth, PlaqueHeight, 0.004f) },
            Position = frame.Position + new Vector3(0, 0, (PlaqueDepth / 2) + 0.001f),
            MaterialOverride = palette.SignFace,
        };
        AddChild(face);

        foreach (var side in new[] { -1f, 1f })
        {
            AddChild(new MeshInstance3D
            {
                Name = side < 0 ? "FootL" : "FootR",
                Mesh = new BoxMesh { Size = new Vector3(0.03f, FeetHeight, PlaqueDepth * 0.8f) },
                Position = new Vector3(side * PlaqueWidth * 0.36f, FeetHeight / 2, 0),
                MaterialOverride = palette.SignFrame,
            });
        }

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
            AlphaCut = Label3D.AlphaCutMode.Discard,
            Position = face.Position + new Vector3(0, -0.002f, 0.0025f),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };
        AddChild(label);

        var target = ClickTarget.Box("Click", new Vector3(PlaqueWidth, PlaqueHeight + 0.02f, 0.06f), onClick);
        target.Position = frame.Position;
        AddChild(target);
    }

    /// <summary>A picked genre's sign glows briefly in the accent colour (spec §3.8 arrival), then fades.</summary>
    public void Glow(Color accent, double seconds)
    {
        var hull = OutlineGlow.Hull("Glow", _frame.Mesh, Vector3.Zero, 0.007f);
        _frame.AddChild(hull);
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
