using Godot;

namespace LibraryDisplay.Game.Scene;

/// <summary>
/// Hover / arrival glow (spec §3.6, senior-engineer T3.1): an inverted hull drawn behind the book in the mood's
/// accent colour. Book meshes are boxy, so the hull grows each vertex away from the book's centre along every
/// axis (a uniform rim) instead of along split normals (which would crack at the corners). Only the glowing book
/// carries the extra mesh, so it costs nothing at rest.
/// </summary>
public static class OutlineGlow
{
    private static readonly Shader HullShader = new()
    {
        Code = """
            shader_type spatial;
            render_mode unshaded, cull_front, depth_draw_never, shadows_disabled;
            uniform vec4 glow : source_color = vec4(0.56, 0.72, 1.0, 0.85);
            uniform vec3 center;
            uniform float width = 0.002;
            void vertex() {
                VERTEX += sign(VERTEX - center) * width;
            }
            void fragment() {
                ALBEDO = glow.rgb;
                ALPHA = glow.a;
            }
            """,
    };

    public static MeshInstance3D Hull(string name, Mesh mesh, Vector3 center, float width)
    {
        var material = new ShaderMaterial { Shader = HullShader };
        material.SetShaderParameter("center", center);
        material.SetShaderParameter("width", width);
        return new MeshInstance3D
        {
            Name = name,
            Mesh = mesh,
            MaterialOverride = material,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
    }

    public static void SetColor(MeshInstance3D hull, Color color)
    {
        ArgumentNullException.ThrowIfNull(hull);
        ((ShaderMaterial)hull.MaterialOverride).SetShaderParameter("glow", color);
    }
}
