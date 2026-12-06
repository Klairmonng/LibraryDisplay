using Godot;
using LibraryDisplay.Core.Domain;

namespace LibraryDisplay.Game.Scene;

/// <summary>
/// Applies a mood (spec §3.9): background colour, accent (arrows, later the glow), light warmth and a vignette
/// tinted by the mood. The background style (solid or see-through, per mood) is drawn by <see cref="BackdropController"/>.
/// </summary>
public sealed class MoodController
{
    private const string VignetteShader = """
        shader_type canvas_item;
        uniform vec4 tint : source_color = vec4(0.0, 0.0, 0.0, 1.0);
        uniform float strength = 0.22;
        void fragment() {
            vec2 p = UV - vec2(0.5);
            p.x *= 1.35;
            float d = length(p);
            float v = smoothstep(0.32, 0.86, d);
            COLOR = vec4(tint.rgb, v * strength);
        }
        """;

    private readonly WorldEnvironment _environment;
    private readonly DirectionalLight3D _key;
    private readonly DirectionalLight3D _fill;
    private readonly DirectionalLight3D _rim;
    private readonly ShaderMaterial _vignette;
    private readonly CarouselRig _rig;
    private readonly BackdropController _backdrop;

    public MoodController(
        WorldEnvironment environment,
        DirectionalLight3D key,
        DirectionalLight3D fill,
        DirectionalLight3D rim,
        ColorRect vignette,
        CarouselRig rig,
        BackdropController backdrop)
    {
        _backdrop = backdrop;
        _environment = environment;
        _key = key;
        _fill = fill;
        _rim = rim;
        _rig = rig;
        _vignette = new ShaderMaterial { Shader = new Shader { Code = VignetteShader } };
        vignette.Material = _vignette;
    }

    public Mood Current { get; private set; } = Moods.Resolve(Moods.DefaultId, Rgb.NeutralGrey);

    public void Apply(Mood mood)
    {
        ArgumentNullException.ThrowIfNull(mood);
        Current = mood;
        var background = mood.Background.ToColor();
        var accent = mood.Accent.ToColor();
        var warm = Warmth(mood.Id);

        var isEmber = mood.Id == MoodId.Ember;
        var env = _environment.Environment;
        env.BackgroundColor = background;
        env.AmbientLightColor = isEmber
            ? background.Lerp(accent, 0.22f).Lerp(Colors.White, 0.48f)
            : background.Lerp(accent, 0.35f).Lerp(Colors.White, 0.35f);

        if (env.Sky?.SkyMaterial is ProceduralSkyMaterial sky)
        {
            sky.SkyTopColor = background.Lerp(accent, 0.28f).Lerp(Colors.White, 0.14f);
            sky.SkyHorizonColor = background.Lerp(warm, 0.34f).Lerp(Colors.White, isEmber ? 0.22f : 0.18f);
            sky.GroundHorizonColor = background.Lerp(accent, 0.16f).Darkened(0.20f);
            sky.GroundBottomColor = background.Darkened(0.62f);
        }

        _key.LightColor = warm;
        _key.LightEnergy = isEmber ? 1.10f : 1.18f;
        _fill.LightColor = accent.Lerp(Colors.White, isEmber ? 0.65f : 0.45f);
        _fill.LightEnergy = isEmber ? 0.30f : 0.35f;
        _rim.LightColor = warm.Lerp(accent, 0.35f);
        _rim.LightEnergy = isEmber ? 0.22f : 0.26f;

        _vignette.SetShaderParameter("tint", background.Darkened(0.65f));
        _rig.SetAccent(accent);
        _backdrop.Apply(mood);
    }

    /// <summary>Key-light colour per mood: always warm, gentlest glow for Ember, most neutral for Slate.</summary>
    private static Color Warmth(MoodId mood) => mood switch
    {
        MoodId.Dusk => new Color("#FFDCC8"),
        MoodId.Forest => new Color("#FFE7BE"),
        MoodId.Ember => new Color("#FFE1BC"),
        MoodId.Slate => new Color("#FFF0DE"),
        _ => new Color("#FFE2BC"),
    };
}
