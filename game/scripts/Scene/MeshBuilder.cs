using Godot;

namespace LibraryDisplay.Game.Scene;

public enum BoxFace
{
    PosX,
    NegX,
    PosY,
    NegY,
    PosZ,
    NegZ,
}

public enum UvMode
{
    /// <summary>0..1 across the face: u along the face's first axis, v from top (0) to bottom (1).</summary>
    Unit,

    /// <summary>Metres × scale, u along the face's longer side (wood grain follows the board).</summary>
    World,
}

/// <summary>
/// Collects triangles per surface and builds an <see cref="ArrayMesh"/>. Quads are given counter-clockwise as seen
/// from outside; they are emitted clockwise, which is Godot's front-face winding.
/// </summary>
public sealed class MeshBuilder
{
    private readonly SortedDictionary<int, SurfaceData> _surfaces = [];

    public float WorldUvScale { get; init; } = 1f;

    public void AddQuad(int surface, Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, Vector2 uv0, Vector2 uv1, Vector2 uv2, Vector2 uv3)
    {
        var normal = (p1 - p0).Cross(p3 - p0).Normalized();
        AddQuad(surface, p0, p1, p2, p3, normal, normal, normal, normal, uv0, uv1, uv2, uv3);
    }

    public void AddQuad(
        int surface,
        Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3,
        Vector3 n0, Vector3 n1, Vector3 n2, Vector3 n3,
        Vector2 uv0, Vector2 uv1, Vector2 uv2, Vector2 uv3)
    {
        if (surface < 0)
        {
            return;
        }

        if (!_surfaces.TryGetValue(surface, out var data))
        {
            data = new SurfaceData();
            _surfaces[surface] = data;
        }

        data.Add(p0, n0, uv0);
        data.Add(p2, n2, uv2);
        data.Add(p1, n1, uv1);
        data.Add(p0, n0, uv0);
        data.Add(p3, n3, uv3);
        data.Add(p2, n2, uv2);
    }

    /// <summary>Adds the six faces of an axis-aligned box; <paramref name="faceStyle"/> returns surface −1 to skip a face.</summary>
    public void AddBox(Vector3 min, Vector3 max, Func<BoxFace, (int Surface, UvMode Uv)> faceStyle)
    {
        foreach (var face in Enum.GetValues<BoxFace>())
        {
            var (surface, uv) = faceStyle(face);
            AddFace(face, min, max, surface, uv);
        }
    }

    public void AddBox(Vector3 min, Vector3 max, int surface, UvMode uv = UvMode.World) => AddBox(min, max, _ => (surface, uv));

    /// <summary>One face of the box spanned by <paramref name="min"/>..<paramref name="max"/> (min = max on the face's axis for a flat quad).</summary>
    public void AddFace(BoxFace face, Vector3 min, Vector3 max, int surface, UvMode uvMode)
    {
        if (surface < 0)
        {
            return;
        }

        var center = (min + max) / 2;
        var half = (max - min) / 2;
        var (normal, t1, t2) = Axes(face);
        var planeCenter = center + (normal * Mathf.Abs(normal.Dot(half)));
        var a = Mathf.Abs(t1.Dot(half));
        var b = Mathf.Abs(t2.Dot(half));
        var p0 = planeCenter - (t1 * a) - (t2 * b);
        var p1 = planeCenter + (t1 * a) - (t2 * b);
        var p2 = planeCenter + (t1 * a) + (t2 * b);
        var p3 = planeCenter - (t1 * a) + (t2 * b);

        Vector2 uv0, uv1, uv2, uv3;
        if (uvMode == UvMode.Unit)
        {
            (uv0, uv1, uv2, uv3) = (new(0, 1), new(1, 1), new(1, 0), new(0, 0));
        }
        else
        {
            // Offset by position so neighbouring boards do not show the same grain.
            var offset = new Vector2(center.X * 1.7f + center.Z * 0.6f, center.Y * 1.3f + center.Z * 0.9f) * WorldUvScale;
            var lenA = 2 * a * WorldUvScale;
            var lenB = 2 * b * WorldUvScale;
            if (lenB > lenA)
            {
                (uv0, uv1, uv2, uv3) = (offset + new Vector2(0, 0), offset + new Vector2(0, lenA), offset + new Vector2(lenB, lenA), offset + new Vector2(lenB, 0));
            }
            else
            {
                (uv0, uv1, uv2, uv3) = (offset + new Vector2(0, lenB), offset + new Vector2(lenA, lenB), offset + new Vector2(lenA, 0), offset);
            }
        }

        AddQuad(surface, p0, p1, p2, p3, normal, normal, normal, normal, uv0, uv1, uv2, uv3);
    }

    /// <summary>Builds the mesh; surfaces are emitted in ascending index order and must be contiguous from 0.</summary>
    public ArrayMesh Build()
    {
        var mesh = new ArrayMesh();
        var expected = 0;
        foreach (var (index, data) in _surfaces)
        {
            if (index != expected)
            {
                throw new InvalidOperationException($"Surface {expected} has no triangles (next is {index}).");
            }

            var arrays = new Godot.Collections.Array();
            arrays.Resize((int)Mesh.ArrayType.Max);
            var vertices = data.Vertices.ToArray();
            var normals = data.Normals.ToArray();
            var uvs = data.Uvs.ToArray();
            arrays[(int)Mesh.ArrayType.Vertex] = vertices;
            arrays[(int)Mesh.ArrayType.Normal] = normals;
            arrays[(int)Mesh.ArrayType.TexUV] = uvs;
            arrays[(int)Mesh.ArrayType.Tangent] = ComputeTangents(vertices, normals, uvs);
            mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
            expected++;
        }

        return mesh;
    }

    private static float[] ComputeTangents(Vector3[] vertices, Vector3[] normals, Vector2[] uvs)
    {
        var tangents = new float[vertices.Length * 4];
        for (var i = 0; i + 2 < vertices.Length; i += 3)
        {
            var e1 = vertices[i + 1] - vertices[i];
            var e2 = vertices[i + 2] - vertices[i];
            var du1 = uvs[i + 1].X - uvs[i].X;
            var dv1 = uvs[i + 1].Y - uvs[i].Y;
            var du2 = uvs[i + 2].X - uvs[i].X;
            var dv2 = uvs[i + 2].Y - uvs[i].Y;
            var det = (du1 * dv2) - (du2 * dv1);

            Vector3 rawT;
            Vector3 rawB;
            if (Mathf.Abs(det) > 1e-8f)
            {
                var inv = 1f / det;
                rawT = ((e1 * dv2) - (e2 * dv1)) * inv;
                rawB = ((e2 * du1) - (e1 * du2)) * inv;
            }
            else
            {
                rawT = Vector3.Zero;
                rawB = Vector3.Zero;
            }

            for (var k = 0; k < 3; k++)
            {
                var idx = i + k;
                var n = normals[idx];
                var t = rawT - (n * n.Dot(rawT));
                float sign;
                if (t.LengthSquared() > 1e-10f)
                {
                    t = t.Normalized();
                    sign = n.Cross(t).Dot(rawB) < 0f ? -1f : 1f;
                }
                else
                {
                    var axis = Mathf.Abs(n.Y) < 0.9f ? Vector3.Up : Vector3.Right;
                    t = axis.Cross(n).Normalized();
                    sign = 1f;
                }

                var o = idx * 4;
                tangents[o] = t.X;
                tangents[o + 1] = t.Y;
                tangents[o + 2] = t.Z;
                tangents[o + 3] = sign;
            }
        }

        return tangents;
    }

    /// <summary>Face normal and two in-plane axes with t1 × t2 = normal (t2 is "up" on side faces).</summary>
    private static (Vector3 Normal, Vector3 T1, Vector3 T2) Axes(BoxFace face) => face switch
    {
        BoxFace.PosX => (Vector3.Right, Vector3.Forward, Vector3.Up),
        BoxFace.NegX => (Vector3.Left, Vector3.Back, Vector3.Up),
        BoxFace.PosY => (Vector3.Up, Vector3.Right, Vector3.Forward),
        BoxFace.NegY => (Vector3.Down, Vector3.Right, Vector3.Back),
        BoxFace.PosZ => (Vector3.Back, Vector3.Right, Vector3.Up),
        BoxFace.NegZ => (Vector3.Forward, Vector3.Left, Vector3.Up),
        _ => throw new ArgumentOutOfRangeException(nameof(face), face, null),
    };

    private sealed class SurfaceData
    {
        public List<Vector3> Vertices { get; } = [];
        public List<Vector3> Normals { get; } = [];
        public List<Vector2> Uvs { get; } = [];

        public void Add(Vector3 position, Vector3 normal, Vector2 uv)
        {
            Vertices.Add(position);
            Normals.Add(normal);
            Uvs.Add(uv);
        }
    }
}
