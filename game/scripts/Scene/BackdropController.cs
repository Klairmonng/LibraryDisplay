using Godot;
using LibraryDisplay.Core.Domain;
using LibraryDisplay.Core.Infrastructure;
using LibraryDisplay.Core.Settings;
using LibraryDisplay.Game.App;
using LibraryDisplay.Game.Desktop;
using Microsoft.Extensions.Logging;

namespace LibraryDisplay.Game.Scene;

/// <summary>
/// The background behind the bookcases (spec §3.9), per mood: solid mood colour, or see-through at the mood's
/// opacity. See-through as a window = real per-pixel window transparency with the mood colour drawn on top; as a
/// wallpaper = the user's Windows wallpaper for that monitor drawn under the mood tint (re-read every 5 minutes).
/// Drawn by a screen-filling quad far behind the scene on the camera, so 2D layers are not needed while the window
/// is transparent (they do not survive per-pixel transparency); the vignette moves into that quad then.
/// </summary>
public partial class BackdropController : Node
{
    /// <summary>Distance of the backdrop quad from the camera: behind every bookcase, inside the camera's far plane (60 m).</summary>
    private const float Distance = 50f;
    private const double WallpaperRecheckSeconds = 300;

    private const string ShaderCode = """
        shader_type spatial;
        render_mode unshaded, cull_disabled, depth_draw_never, shadows_disabled, fog_disabled;
        uniform vec4 tint : source_color = vec4(0.06, 0.1, 0.24, 1.0);
        uniform float opacity = 0.6;
        uniform bool has_image = false;
        uniform sampler2D image : source_color, filter_linear, repeat_disable;
        uniform vec4 placement = vec4(0.0, 0.0, 1.0, 1.0);
        uniform vec4 fill : source_color = vec4(0.0, 0.0, 0.0, 1.0);
        uniform float vignette = 0.0;
        uniform vec4 vignette_tint : source_color = vec4(0.0, 0.0, 0.0, 1.0);
        void fragment() {
            vec3 color;
            float alpha;
            if (has_image) {
                vec2 iuv = (UV - placement.xy) / placement.zw;
                bool inside = iuv.x >= 0.0 && iuv.x <= 1.0 && iuv.y >= 0.0 && iuv.y <= 1.0;
                vec3 picture = inside ? texture(image, iuv).rgb : fill.rgb;
                color = mix(picture, tint.rgb, opacity);
                alpha = 1.0;
            } else {
                color = tint.rgb;
                alpha = opacity;
            }
            vec2 p = UV - vec2(0.5);
            p.x *= 1.35;
            float v = smoothstep(0.32, 0.86, length(p)) * vignette;
            color = mix(color, vignette_tint.rgb, v);
            alpha = mix(alpha, 1.0, v);
            ALBEDO = color;
            ALPHA = alpha;
        }
        """;

    private ILogger _log = null!;
    private Camera3D _camera = null!;
    private WorldEnvironment _environment = null!;
    private CanvasItem _vignette2D = null!;
    private MeshInstance3D _quad = null!;
    private QuadMesh _mesh = null!;
    private ShaderMaterial _material = null!;
    private Mood? _mood;
    private WallpaperBackdrop? _wallpaper;
    private double _sinceWallpaperCheck;

    /// <summary>What is drawn now, for logs and screenshot checks: "solid", "see-through window 60 %", "see-through wallpaper 60 %".</summary>
    public string Description { get; private set; } = "solid";

    public void Setup(Camera3D camera, WorldEnvironment environment, CanvasItem vignette2D)
    {
        Name = "Backdrop";
        _log = AppServices.Logger<BackdropController>();
        _camera = camera;
        _environment = environment;
        _vignette2D = vignette2D;
        _material = new ShaderMaterial { Shader = new Shader { Code = ShaderCode } };
        _mesh = new QuadMesh { Size = Vector2.One };
        _quad = new MeshInstance3D
        {
            Name = "Backdrop",
            Mesh = _mesh,
            MaterialOverride = _material,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            Position = new Vector3(0, 0, -Distance),
            Visible = false,
        };
        _camera.AddChild(_quad);
    }

    /// <summary>Shows <paramref name="mood"/>'s background (called by <see cref="MoodController.Apply"/>).</summary>
    public void Apply(Mood mood)
    {
        _mood = mood;
        Refresh();
    }

    /// <summary>Re-applies after a placement or settings change (window ↔ wallpaper, style, opacity).</summary>
    public void Refresh()
    {
        if (_mood is null || _quad is null)
        {
            return;
        }

        var setting = AppServices.Settings.BackgroundFor(_mood.Id).Normalized();
        var opacity = setting.OpacityPercent / 100f;
        var tint = _mood.Background.ToColor();
        _material.SetShaderParameter("tint", tint);
        _material.SetShaderParameter("opacity", opacity);
        _material.SetShaderParameter("vignette_tint", tint.Darkened(0.65f));

        var description = "solid";
        if (setting.Style == BackgroundStyle.SeeThrough && AppServices.WallpaperMode)
        {
            description = ShowWallpaper(opacity) ? $"see-through wallpaper {setting.OpacityPercent} %" : "solid (wallpaper unreadable)";
        }
        else if (setting.Style == BackgroundStyle.SeeThrough)
        {
            ShowTransparentWindow();
            description = $"see-through window {setting.OpacityPercent} %";
        }
        else
        {
            ShowSolid();
        }

        if (description != Description)
        {
            _log.LogInformation("Background: {Description} ({Mood})", description, _mood.Name);
            Description = description;
        }
    }

    public override void _ExitTree() => ForgetWallpaper();

    public override void _Process(double delta)
    {
        if (_quad is null || !_quad.Visible)
        {
            return;
        }

        // Fill the view exactly; only touch the mesh when the size really changes (each change costs a redraw).
        var view = _camera.GetViewport().GetVisibleRect().Size;
        var height = 2f * Distance * Mathf.Tan(Mathf.DegToRad(_camera.Fov) / 2f);
        var size = new Vector2(height * (view.X / Math.Max(1f, view.Y)), height) * 1.02f;
        if (!size.IsEqualApprox(_mesh.Size))
        {
            _mesh.Size = size;
        }

        if (_wallpaper is not null)
        {
            _sinceWallpaperCheck += delta;
            if (_sinceWallpaperCheck >= WallpaperRecheckSeconds)
            {
                Refresh();
            }
        }
    }

    private void ShowSolid()
    {
        SetWindowTransparent(false);
        _environment.Environment.BackgroundMode = Godot.Environment.BGMode.Color;
        _quad.Visible = false;
        _vignette2D.Visible = true;
        ForgetWallpaper();
    }

    private void ShowTransparentWindow()
    {
        SetWindowTransparent(true);
        _environment.Environment.BackgroundMode = Godot.Environment.BGMode.ClearColor;
        _material.SetShaderParameter("has_image", false);
        _material.SetShaderParameter("vignette", 0.6f);
        _quad.Visible = true;
        _vignette2D.Visible = false;
        ForgetWallpaper();
    }

    private bool ShowWallpaper(float opacity)
    {
        _sinceWallpaperCheck = 0;
        var monitor = MonitorList.Resolve(AppServices.Settings, physical: true);
        WallpaperBackdrop? loaded = null;
        string? problem = "no monitor";
        if (monitor is not null)
        {
            try
            {
                var rect = PixelRect.FromSize(monitor.Bounds.Position.X, monitor.Bounds.Position.Y, monitor.Bounds.Size.X, monitor.Bounds.Size.Y);
                loaded = WallpaperImageLoader.Load(rect, _wallpaper, out problem);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Runtime.InteropServices.COMException or InvalidCastException)
            {
                problem = ex.Message;
            }
        }

        if (loaded is null)
        {
            _log.LogWarning("See-through wallpaper unavailable ({Problem}); showing the solid mood colour", problem);
            ShowSolid();
            return false;
        }

        if (!ReferenceEquals(loaded.Texture, _wallpaper?.Texture))
        {
            _log.LogInformation("See-through: wallpaper {Path} ({Mode})", loaded.Path, loaded.Mode);
            _material.SetShaderParameter("image", loaded.Texture);
            _wallpaper?.Texture.Dispose();
        }

        _wallpaper = loaded;
        _sinceWallpaperCheck = 0;
        SetWindowTransparent(false);
        _environment.Environment.BackgroundMode = Godot.Environment.BGMode.Color;
        var p = loaded.Placement;
        _material.SetShaderParameter("placement", new Vector4((float)p.X, (float)p.Y, (float)p.Width, (float)p.Height));
        _material.SetShaderParameter("fill", loaded.Fill);
        _material.SetShaderParameter("has_image", true);
        _material.SetShaderParameter("opacity", opacity);
        _material.SetShaderParameter("vignette", 0f);
        _quad.Visible = true;
        _vignette2D.Visible = true;
        return true;
    }

    /// <summary>Releases the wallpaper texture (video memory) once the background no longer draws it.</summary>
    private void ForgetWallpaper()
    {
        _material.SetShaderParameter("image", default(Variant));
        _wallpaper?.Texture.Dispose();
        _wallpaper = null;
    }

    private void SetWindowTransparent(bool transparent)
    {
        var viewport = GetViewport();
        if (viewport.TransparentBg != transparent)
        {
            viewport.TransparentBg = transparent;
        }

        if (AppServices.Arguments.Mode == AppMode.Screenshot)
        {
            return; // the screenshot keeps the alpha channel; the helper window itself stays opaque
        }

        var window = GetTree().Root;
        if (window.Transparent != transparent)
        {
            window.Transparent = transparent;
        }
    }
}
