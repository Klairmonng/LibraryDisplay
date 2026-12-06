using Godot;
using LibraryDisplay.Core.Domain;
using LibraryDisplay.Core.Layout;

namespace LibraryDisplay.Game.Scene;

/// <summary>What a mesh surface shows; <see cref="BookNode"/> maps roles to materials.</summary>
public enum BookRole
{
    /// <summary>Baked spine texture (u across the thickness, v top → bottom).</summary>
    Spine,

    /// <summary>Spine colour with a faint weave: board edges, spine caps and side walls.</summary>
    Cloth,

    /// <summary>Cream page edges.</summary>
    Pages,

    /// <summary>Inside of the front cover (unshaded paper cream so it never blows out under the key light).</summary>
    Endpaper,

    /// <summary>Lit cream endpaper for overhang rims, headbands/tailbands, and inner spine backing.</summary>
    EndpaperLit,

    /// <summary>Front cover image (u from the spine edge to the fore-edge).</summary>
    Cover,

    /// <summary>Back cover image (defaults to cloth on shelves; populated on demand when inspected).</summary>
    BackCover,

    Device,
    Screen,
    Plastic,
}

/// <summary>
/// A book model in its own frame: origin at the bottom centre of the spine face, spine facing +Z, height along +Y,
/// thickness along X, front cover on +X (reads top-to-bottom on the shelf). The front cover is a separate mesh
/// on a hinge at <see cref="HingeOrigin"/> (rotate about Y to open, M3); null for the e-reader.
/// </summary>
public sealed record BookModel(
    ArrayMesh Body,
    IReadOnlyList<BookRole> BodyRoles,
    ArrayMesh? Front,
    IReadOnlyList<BookRole> FrontRoles,
    Vector3 HingeOrigin,
    Vector3 Size);

/// <summary>
/// Loads Blender-authored GLB book templates (<c>res://assets/models/books/*.glb</c>) for all 5 formats and fits
/// each book's exact (thickness, height, width) via 3-zone (9-slice) vertex fitting so bevels, board thickness,
/// overhangs, headbands, and bezels stay crisp at any size. Identical half-millimetre buckets share one model.
/// </summary>
public sealed class BookMeshFactory : IDisposable
{
    private const string ModelDirectory = "res://assets/models/books";

    // Canonical template dimensions (metres) — kept in sync with tools/blender/build_books.py.
    private const float HardcoverRefT = 0.032f, HardcoverRefH = 0.220f, HardcoverRefW = 0.145f;
    private const float HardcoverRefBoard = 0.0026f, HardcoverRefOverhang = 0.0030f, HardcoverRefSpineDepth = 0.0020f, HardcoverRefBulge = 0.0025f;

    private const float PaperbackRefT = 0.022f, PaperbackRefH = 0.205f, PaperbackRefW = 0.135f;
    private const float PaperbackRefCover = 0.0005f, PaperbackRefBulge = 0.0009f;

    private const float MassMarketRefT = 0.026f, MassMarketRefH = 0.175f, MassMarketRefW = 0.108f;
    private const float MassMarketRefCover = 0.0004f, MassMarketRefBulge = 0.0012f;

    private const float EbookRefT = 0.011f, EbookRefH = 0.175f, EbookRefW = 0.125f;
    private const float EbookRefBezel = 0.009f, EbookRefChin = 0.020f;

    private const float AudiobookRefT = 0.016f, AudiobookRefH = 0.142f, AudiobookRefW = 0.142f;
    private const float AudiobookRefLid = 0.0014f, AudiobookRefKnuckleBand = 0.025f;

    private readonly Dictionary<BookFormat, BookTemplate> _templates = [];
    private readonly Dictionary<(BookFormat, int, int, int), BookModel> _cache = [];

    public int CachedModels => _cache.Count;

    public BookModel Get(BookFormat format, BookSize size)
    {
        // Half-millimetre buckets: visually identical books share meshes.
        var key = (format, (int)Math.Round(size.HeightMm * 2), (int)Math.Round(size.WidthMm * 2), (int)Math.Round(size.ThicknessMm * 2));
        if (!_cache.TryGetValue(key, out var model))
        {
            var h = SceneUnits.M(key.Item2 / 2.0);
            var w = SceneUnits.M(key.Item3 / 2.0);
            var t = SceneUnits.M(key.Item4 / 2.0);
            model = BuildFittedModel(format, h, w, t);
            _cache[key] = model;
        }

        return model;
    }

    public void Dispose()
    {
        foreach (var model in _cache.Values)
        {
            model.Body.Dispose();
            model.Front?.Dispose();
        }

        _cache.Clear();
        _templates.Clear();
    }

    private BookModel BuildFittedModel(BookFormat format, float h, float w, float t)
    {
        var template = GetTemplate(format);
        return format switch
        {
            BookFormat.Hardcover => FitHardcover(template, h, w, t),
            BookFormat.Paperback => FitSoftCover(template, h, w, t, PaperbackRefT, PaperbackRefH, PaperbackRefW, PaperbackRefCover, PaperbackRefBulge, coverMm: 0.5f, bulgeMm: 0.9f),
            BookFormat.MassMarket => FitSoftCover(template, h, w, t, MassMarketRefT, MassMarketRefH, MassMarketRefW, MassMarketRefCover, MassMarketRefBulge, coverMm: 0.4f, bulgeMm: 1.2f),
            BookFormat.Ebook => FitEbook(template, h, w, t),
            BookFormat.Audiobook => FitAudiobook(template, h, w, t),
            _ => throw new ArgumentOutOfRangeException(nameof(format), format, null),
        };
    }

    private static BookModel FitHardcover(BookTemplate template, float h, float w, float t)
    {
        var board = Mathf.Min(SceneUnits.M(2.6), t * 0.18f);
        var ov = Mathf.Min(SceneUnits.M(3.0), Mathf.Min(h, w) * 0.12f);
        var sd = SceneUnits.M(2.0);
        var bulge = Mathf.Min(SceneUnits.M(2.5), t * 0.09f);

        var bodyX = new AxisFit(
            [-HardcoverRefT / 2f, (-HardcoverRefT / 2f) + HardcoverRefBoard, (HardcoverRefT / 2f) - HardcoverRefBoard, HardcoverRefT / 2f],
            [-t / 2f, (-t / 2f) + board, (t / 2f) - board, t / 2f]);
        var bodyY = new AxisFit(
            [0f, HardcoverRefOverhang, HardcoverRefH - HardcoverRefOverhang, HardcoverRefH],
            [0f, ov, h - ov, h]);
        var bodyZ = new AxisFit(
            [-HardcoverRefW, -(HardcoverRefW - HardcoverRefOverhang), -HardcoverRefSpineDepth, 0f, HardcoverRefBulge],
            [-w, -(w - ov), -sd, 0f, bulge]);

        var frontX = new AxisFit([0f, HardcoverRefBoard], [0f, board]);
        var frontZ = new AxisFit(
            [-(HardcoverRefW - HardcoverRefSpineDepth), -(HardcoverRefW - HardcoverRefSpineDepth - HardcoverRefOverhang), 0f],
            [-(w - sd), -(w - sd - ov), 0f]);

        return new BookModel(
            FitMesh(template.Body, bodyX, bodyY, bodyZ),
            template.BodyRoles,
            template.Front is not null ? FitMesh(template.Front, frontX, bodyY, frontZ) : null,
            template.FrontRoles,
            new Vector3((t / 2f) - board, 0f, -sd),
            new Vector3(t, h, w));
    }

    private static BookModel FitSoftCover(
        BookTemplate template,
        float h,
        float w,
        float t,
        float refT,
        float refH,
        float refW,
        float refCover,
        float refBulge,
        float coverMm,
        float bulgeMm)
    {
        var c = Mathf.Min(SceneUnits.M(coverMm), t * 0.12f);
        var bulge = Mathf.Min(SceneUnits.M(bulgeMm), t * 0.055f);

        var bodyX = new AxisFit(
            [-refT / 2f, (refT / 2f) - refCover, refT / 2f],
            [-t / 2f, (t / 2f) - c, t / 2f]);
        var bodyY = new AxisFit([0f, refH], [0f, h]);
        var bodyZ = new AxisFit(
            [-refW, -refCover, 0f, refBulge],
            [-w, -c, 0f, bulge]);

        var frontX = new AxisFit([0f, refCover], [0f, c]);
        var frontZ = new AxisFit([-(refW - refCover), 0f], [-(w - c), 0f]);

        return new BookModel(
            FitMesh(template.Body, bodyX, bodyY, bodyZ),
            template.BodyRoles,
            template.Front is not null ? FitMesh(template.Front, frontX, bodyY, frontZ) : null,
            template.FrontRoles,
            new Vector3((t / 2f) - c, 0f, -c),
            new Vector3(t, h, w));
    }

    private static BookModel FitEbook(BookTemplate template, float h, float w, float t)
    {
        var bezel = Mathf.Min(SceneUnits.M(9.0), Mathf.Min(h, w) * 0.15f);
        var chin = Mathf.Min(SceneUnits.M(20.0), h * 0.25f);

        var x = new AxisFit([-EbookRefT / 2f, EbookRefT / 2f], [-t / 2f, t / 2f]);
        var y = new AxisFit(
            [0f, EbookRefChin, EbookRefH - EbookRefBezel, EbookRefH],
            [0f, chin, h - bezel, h]);
        var z = new AxisFit(
            [-EbookRefW, -(EbookRefW - EbookRefBezel), -EbookRefBezel, 0f],
            [-w, -(w - bezel), -bezel, 0f]);

        return new BookModel(
            FitMesh(template.Body, x, y, z),
            template.BodyRoles,
            null,
            [],
            Vector3.Zero,
            new Vector3(t, h, w));
    }

    private static BookModel FitAudiobook(BookTemplate template, float h, float w, float t)
    {
        var lid = Mathf.Min(SceneUnits.M(1.4), t * 0.20f);
        var band = Mathf.Min(AudiobookRefKnuckleBand, h * 0.35f);

        var bodyX = new AxisFit(
            [-AudiobookRefT / 2f, (AudiobookRefT / 2f) - AudiobookRefLid, AudiobookRefT / 2f],
            [-t / 2f, (t / 2f) - lid, t / 2f]);
        var bodyY = new AxisFit(
            [0f, AudiobookRefKnuckleBand, AudiobookRefH - AudiobookRefKnuckleBand, AudiobookRefH],
            [0f, band, h - band, h]);
        var bodyZ = new AxisFit(
            [-AudiobookRefW, -AudiobookRefLid, 0f],
            [-w, -lid, 0f]);

        var frontX = new AxisFit([0f, AudiobookRefLid], [0f, lid]);
        var frontY = new AxisFit([0f, AudiobookRefH], [0f, h]);
        var frontZ = new AxisFit([-(AudiobookRefW - AudiobookRefLid), 0f], [-(w - lid), 0f]);

        return new BookModel(
            FitMesh(template.Body, bodyX, bodyY, bodyZ),
            template.BodyRoles,
            template.Front is not null ? FitMesh(template.Front, frontX, frontY, frontZ) : null,
            template.FrontRoles,
            new Vector3((t / 2f) - lid, 0f, -lid),
            new Vector3(t, h, w));
    }

    private static ArrayMesh FitMesh(IReadOnlyList<SurfaceTemplate> surfaces, AxisFit fitX, AxisFit fitY, AxisFit fitZ)
    {
        var mesh = new ArrayMesh();
        foreach (var surface in surfaces)
        {
            var count = surface.Vertices.Length;
            var verts = new Vector3[count];
            var norms = new Vector3[count];
            var tangents = surface.Tangents is not null ? new float[count * 4] : null;

            for (var i = 0; i < count; i++)
            {
                var v = surface.Vertices[i];
                var sx = fitX.ScaleAt(v.X);
                var sy = fitY.ScaleAt(v.Y);
                var sz = fitZ.ScaleAt(v.Z);

                verts[i] = new Vector3(fitX.Map(v.X), fitY.Map(v.Y), fitZ.Map(v.Z));

                var n = surface.Normals[i];
                var scaledNormal = new Vector3(n.X / sx, n.Y / sy, n.Z / sz);
                norms[i] = scaledNormal.LengthSquared() > 1e-10f ? scaledNormal.Normalized() : n;

                if (tangents is not null && surface.Tangents is not null)
                {
                    var b = i * 4;
                    var tg = new Vector3(surface.Tangents[b] * sx, surface.Tangents[b + 1] * sy, surface.Tangents[b + 2] * sz);
                    var unitTg = tg.LengthSquared() > 1e-10f ? tg.Normalized() : new Vector3(surface.Tangents[b], surface.Tangents[b + 1], surface.Tangents[b + 2]);
                    tangents[b] = unitTg.X;
                    tangents[b + 1] = unitTg.Y;
                    tangents[b + 2] = unitTg.Z;
                    tangents[b + 3] = surface.Tangents[b + 3];
                }
            }

            var arrays = new Godot.Collections.Array();
            arrays.Resize((int)Mesh.ArrayType.Max);
            arrays[(int)Mesh.ArrayType.Vertex] = verts;
            arrays[(int)Mesh.ArrayType.Normal] = norms;
            arrays[(int)Mesh.ArrayType.TexUV] = surface.Uvs;
            if (tangents is not null)
            {
                arrays[(int)Mesh.ArrayType.Tangent] = tangents;
            }

            if (surface.Indices is not null)
            {
                arrays[(int)Mesh.ArrayType.Index] = surface.Indices;
            }

            mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        }

        return mesh;
    }

    private BookTemplate GetTemplate(BookFormat format)
    {
        if (!_templates.TryGetValue(format, out var template))
        {
            template = LoadTemplate(format);
            _templates[format] = template;
        }

        return template;
    }

    private static BookTemplate LoadTemplate(BookFormat format)
    {
        var resPath = $"{ModelDirectory}/{format.ToDbValue()}.glb";
        var root = TryInstantiateImported(resPath) ?? TryInstantiateGltf(ProjectSettings.GlobalizePath(resPath))
            ?? throw new InvalidOperationException($"Book model '{resPath}' could not be loaded (run tools/blender/build_books.py).");

        try
        {
            var meshes = new Dictionary<string, Mesh>(StringComparer.OrdinalIgnoreCase);
            CollectMeshes(root, meshes);
            if (!meshes.TryGetValue("Body", out var bodyMesh))
            {
                throw new InvalidOperationException($"Book model '{resPath}' is missing required 'Body' mesh.");
            }

            var (bodySurfaces, bodyRoles) = ExtractSurfaces(bodyMesh);
            IReadOnlyList<SurfaceTemplate>? frontSurfaces = null;
            IReadOnlyList<BookRole> frontRoles = [];
            if (meshes.TryGetValue("Front", out var frontMesh))
            {
                (frontSurfaces, frontRoles) = ExtractSurfaces(frontMesh);
            }

            return new BookTemplate(bodySurfaces, bodyRoles, frontSurfaces, frontRoles);
        }
        finally
        {
            root.Free();
        }
    }

    private static Node? TryInstantiateImported(string resPath)
    {
        if (!ResourceLoader.Exists(resPath))
        {
            return null;
        }

        return ResourceLoader.Load<PackedScene>(resPath)?.Instantiate();
    }

    private static Node? TryInstantiateGltf(string diskPath)
    {
        if (!File.Exists(diskPath))
        {
            return null;
        }

        using var document = new GltfDocument();
        using var state = new GltfState();
        return document.AppendFromFile(diskPath, state) == Error.Ok ? document.GenerateScene(state) : null;
    }

    private static void CollectMeshes(Node node, Dictionary<string, Mesh> found)
    {
        if (node is MeshInstance3D { Mesh: { } mesh })
        {
            found[node.Name] = mesh;
        }

        foreach (var child in node.GetChildren())
        {
            CollectMeshes(child, found);
        }
    }

    private static (IReadOnlyList<SurfaceTemplate> Surfaces, IReadOnlyList<BookRole> Roles) ExtractSurfaces(Mesh mesh)
    {
        var count = mesh.GetSurfaceCount();
        var surfaces = new List<SurfaceTemplate>(count);
        var roles = new List<BookRole>(count);
        for (var i = 0; i < count; i++)
        {
            var arrays = mesh.SurfaceGetArrays(i);
            var verts = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
            var norms = arrays[(int)Mesh.ArrayType.Normal].AsVector3Array();
            var uvs = arrays[(int)Mesh.ArrayType.TexUV].AsVector2Array();
            var tangents = arrays[(int)Mesh.ArrayType.Tangent].VariantType != Variant.Type.Nil
                ? arrays[(int)Mesh.ArrayType.Tangent].AsFloat32Array()
                : null;
            var indices = arrays[(int)Mesh.ArrayType.Index].VariantType != Variant.Type.Nil
                ? arrays[(int)Mesh.ArrayType.Index].AsInt32Array()
                : null;

            surfaces.Add(new SurfaceTemplate(verts, norms, uvs, tangents, indices));
            roles.Add(RoleFromMaterial(mesh.SurfaceGetMaterial(i)?.ResourceName));
        }

        return (surfaces, roles);
    }

    private static BookRole RoleFromMaterial(string? name) => name switch
    {
        "BookSpine" => BookRole.Spine,
        "BookCloth" => BookRole.Cloth,
        "BookPages" => BookRole.Pages,
        "BookEndpaper" => BookRole.Endpaper,
        "BookEndpaperLit" => BookRole.EndpaperLit,
        "BookCover" => BookRole.Cover,
        "BookBackCover" => BookRole.BackCover,
        "BookDevice" => BookRole.Device,
        "BookScreen" => BookRole.Screen,
        "BookPlastic" => BookRole.Plastic,
        _ => BookRole.Cloth,
    };

    private sealed record SurfaceTemplate(
        Vector3[] Vertices,
        Vector3[] Normals,
        Vector2[] Uvs,
        float[]? Tangents,
        int[]? Indices);

    private sealed record BookTemplate(
        IReadOnlyList<SurfaceTemplate> Body,
        IReadOnlyList<BookRole> BodyRoles,
        IReadOnlyList<SurfaceTemplate>? Front,
        IReadOnlyList<BookRole> FrontRoles);

    private readonly struct AxisFit(float[] src, float[] dst)
    {
        public float Map(float value)
        {
            if (value <= src[0])
            {
                return dst[0] + ((value - src[0]) * ScaleOf(0));
            }

            for (var i = 0; i < src.Length - 1; i++)
            {
                if (value <= src[i + 1])
                {
                    var span = src[i + 1] - src[i];
                    var u = span > 1e-7f ? (value - src[i]) / span : 0f;
                    return Mathf.Lerp(dst[i], dst[i + 1], u);
                }
            }

            var last = src.Length - 2;
            return dst[^1] + ((value - src[^1]) * ScaleOf(last));
        }

        public float ScaleAt(float value)
        {
            for (var i = 0; i < src.Length - 1; i++)
            {
                if (value <= src[i + 1] || i == src.Length - 2)
                {
                    return ScaleOf(i);
                }
            }

            return 1f;
        }

        private float ScaleOf(int segment)
        {
            var span = src[segment + 1] - src[segment];
            return span > 1e-7f ? MathF.Max(1e-4f, (dst[segment + 1] - dst[segment]) / span) : 1f;
        }
    }
}
