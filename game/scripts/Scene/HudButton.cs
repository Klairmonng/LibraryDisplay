using Godot;

namespace LibraryDisplay.Game.Scene;

/// <summary>Which screen corner a <see cref="HudButton"/> sits in.</summary>
public enum HudCorner
{
    TopLeft,
    TopRight,
}

/// <summary>
/// A small 3D button fixed to the camera (spec §12.4: "All bookcases", "Sort by colour"): text on a dark translucent
/// panel, drawn over everything, clicked through the scene's ray-cast like the arrows. Being 3D it survives
/// see-through mode. Sizes are metres at <see cref="CarouselRig"/>'s HUD depth.
/// </summary>
public partial class HudButton : Node3D
{
    private const int FontSize = 64;
    private const float PixelSize = 0.00021f;
    private const float Padding = 0.006f;

    private Label3D _label = null!;
    private ClickTarget _click = null!;

    public HudCorner Corner { get; private set; }

    /// <summary>Panel size (width, height) in metres.</summary>
    public Vector2 PanelSize { get; private set; }

    public bool Shown => Visible;

    public static HudButton Create(string name, string text, Font font, HudCorner corner, Action onClick)
    {
        ArgumentNullException.ThrowIfNull(font);
        var button = new HudButton { Name = name, Corner = corner };
        var textSize = font.GetStringSize(text, HorizontalAlignment.Left, -1, FontSize) * PixelSize;
        button.PanelSize = new Vector2(textSize.X + (4 * Padding), (font.GetHeight(FontSize) * PixelSize) + (2 * Padding));

        var panel = new MeshInstance3D
        {
            Name = "Panel",
            Mesh = new QuadMesh { Size = button.PanelSize },
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            MaterialOverride = new StandardMaterial3D
            {
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
                AlbedoColor = new Color(0.05f, 0.05f, 0.07f, 0.55f),
                NoDepthTest = true,
                RenderPriority = 9,
            },
        };
        button.AddChild(panel);

        button._label = new Label3D
        {
            Name = "Text",
            Text = text,
            Font = font,
            FontSize = FontSize,
            PixelSize = PixelSize,
            Shaded = false,
            NoDepthTest = true,
            RenderPriority = 11,
            OutlineSize = 0,
            Modulate = new Color("#F3E9D6"),
            Position = new Vector3(0, 0, 0.0005f),
        };
        button.AddChild(button._label);

        button._click = ClickTarget.Box(name + "Click", new Vector3(button.PanelSize.X, button.PanelSize.Y, 0.01f), onClick);
        button.AddChild(button._click);
        button.SetShown(false);
        return button;
    }

    public void SetShown(bool shown)
    {
        Visible = shown;
        _click.ProcessMode = shown ? ProcessModeEnum.Inherit : ProcessModeEnum.Disabled;
    }

    public void SetAccent(Color accent) => _label.Modulate = new Color(accent, 0.95f);
}
