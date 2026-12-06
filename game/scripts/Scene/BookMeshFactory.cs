using Godot;
using LibraryDisplay.Core.Domain;
using LibraryDisplay.Core.Layout;

namespace LibraryDisplay.Game.Scene;

/// <summary>What a mesh surface shows; <see cref="BookNode"/> maps roles to materials.</summary>
public enum BookRole
{
    /// <summary>Baked spine texture (u across the thickness, v top → bottom).</summary>
    Spine,

    /// <summary>Spine colour with a faint weave: back cover, board edges.</summary>
    Cloth,

    /// <summary>Cream page edges.</summary>
    Pages,

    /// <summary>Inside of the front cover.</summary>
    Endpaper,

    /// <summary>Front cover image (u from the spine edge to the fore-edge).</summary>
    Cover,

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

/// <summary>Procedural book meshes per format (spec §3.4); identical shapes share one model.</summary>
public sealed class BookMeshFactory
{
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
            model = format switch
            {
                BookFormat.Hardcover => Hardcover(h, w, t),
                BookFormat.Paperback => SoftCover(h, w, t, coverMm: 0.4f, BookRole.Pages, BookRole.Endpaper, BookRole.Pages),
                BookFormat.MassMarket => SoftCover(h, w, t, coverMm: 0.35f, BookRole.Pages, BookRole.Endpaper, BookRole.Pages),
                BookFormat.Audiobook => SoftCover(h, w, t, coverMm: 1.4f, BookRole.Plastic, BookRole.Plastic, BookRole.Device),
                BookFormat.Ebook => EReader(h, w, t),
                _ => throw new ArgumentOutOfRangeException(nameof(format), format, null),
            };
            _cache[key] = model;
        }

        return model;
    }

    /// <summary>
    /// Paperback, mass market and the audiobook case: flush edges, flat spine, thin front cover/lid. The face under
    /// the cover (<paramref name="trayRole"/>) shows when it opens: the first page, or the case's dark tray.
    /// </summary>
    private static BookModel SoftCover(float h, float w, float t, float coverMm, BookRole edgeRole, BookRole innerRole, BookRole trayRole)
    {
        var c = SceneUnits.M(coverMm);
        const int spine = 0, cloth = 1, edges = 2, tray = 3;
        var body = new MeshBuilder { WorldUvScale = 1f };
        body.AddBox(new Vector3(-t / 2, 0, -w), new Vector3((t / 2) - c, h, 0), face => face switch
        {
            BoxFace.PosZ => (spine, UvMode.Unit),
            BoxFace.NegX => (cloth, UvMode.World),
            BoxFace.PosX => (tray, UvMode.World),
            _ => (edges, UvMode.World),
        });

        // Front cover / lid in hinge space: x 0..c, z −w..0, hinge on the spine edge.
        const int cover = 0, frontEdges = 1, inner = 2;
        var front = new MeshBuilder { WorldUvScale = 1f };
        front.AddBox(new Vector3(0, 0, -w), new Vector3(c, h, 0), face => face switch
        {
            BoxFace.PosX => (cover, UvMode.Unit),
            BoxFace.NegX => (inner, UvMode.World),
            _ => (frontEdges, UvMode.World),
        });

        var frontEdgeRole = edgeRole == BookRole.Plastic ? BookRole.Plastic : BookRole.Cloth;
        return new BookModel(
            body.Build(),
            [BookRole.Spine, BookRole.Cloth, edgeRole, trayRole],
            front.Build(),
            [BookRole.Cover, frontEdgeRole, innerRole],
            new Vector3((t / 2) - c, 0, 0),
            new Vector3(t, h, w));
    }

    /// <summary>Boards overhang the page block; the spine is slightly rounded (spec §3.4).</summary>
    private static BookModel Hardcover(float h, float w, float t)
    {
        var board = Mathf.Min(SceneUnits.M(2.6), t * 0.18f);
        var overhang = SceneUnits.M(3);
        var spineDepth = SceneUnits.M(2);
        var bulge = Mathf.Min(SceneUnits.M(2.5), t * 0.09f);
        const int spine = 0, cloth = 1, pages = 2;
        var body = new MeshBuilder { WorldUvScale = 1f };

        // Back board (whole box in cloth).
        body.AddBox(new Vector3(-t / 2, 0, -w), new Vector3((-t / 2) + board, h, -spineDepth), face => face switch
        {
            BoxFace.PosX => (-1, UvMode.World),
            BoxFace.PosZ => (-1, UvMode.World),
            _ => (cloth, UvMode.World),
        });

        // Page block, inset by the overhang at top, bottom and fore-edge.
        body.AddBox(
            new Vector3((-t / 2) + board, overhang, -(w - overhang)),
            new Vector3((t / 2) - board, h - overhang, -spineDepth),
            face => face is BoxFace.PosY or BoxFace.NegY or BoxFace.NegZ or BoxFace.PosX ? (pages, UvMode.World) : (-1, UvMode.World));

        // Rounded spine strip: z(x) = bulge × (1 − (2x/t)²), from x = −t/2 to +t/2, backed at z = −spineDepth.
        const int segments = 10;
        for (var i = 0; i < segments; i++)
        {
            var x0 = Mathf.Lerp(-t / 2, t / 2, (float)i / segments);
            var x1 = Mathf.Lerp(-t / 2, t / 2, (float)(i + 1) / segments);
            var z0 = SpineZ(x0, t, bulge);
            var z1 = SpineZ(x1, t, bulge);
            var n0 = SpineNormal(x0, t, bulge);
            var n1 = SpineNormal(x1, t, bulge);
            var u0 = (float)i / segments;
            var u1 = (float)(i + 1) / segments;
            body.AddQuad(
                spine,
                new Vector3(x0, 0, z0), new Vector3(x1, 0, z1), new Vector3(x1, h, z1), new Vector3(x0, h, z0),
                n0, n1, n1, n0,
                new Vector2(u0, 1), new Vector2(u1, 1), new Vector2(u1, 0), new Vector2(u0, 0));

            // Head and tail caps between the curve and the spine back.
            body.AddQuad(
                cloth,
                new Vector3(x0, h, z0), new Vector3(x1, h, z1), new Vector3(x1, h, -spineDepth), new Vector3(x0, h, -spineDepth),
                new Vector2(x0, z0), new Vector2(x1, z1), new Vector2(x1, -spineDepth), new Vector2(x0, -spineDepth));
            body.AddQuad(
                cloth,
                new Vector3(x0, 0, -spineDepth), new Vector3(x1, 0, -spineDepth), new Vector3(x1, 0, z1), new Vector3(x0, 0, z0),
                new Vector2(x0, -spineDepth), new Vector2(x1, -spineDepth), new Vector2(x1, z1), new Vector2(x0, z0));
        }

        // Front board in hinge space: x 0..board, z −(w − spineDepth)..0.
        const int cover = 0, frontEdges = 1, inner = 2;
        var front = new MeshBuilder { WorldUvScale = 1f };
        front.AddBox(new Vector3(0, 0, -(w - spineDepth)), new Vector3(board, h, 0), face => face switch
        {
            BoxFace.PosX => (cover, UvMode.Unit),
            BoxFace.NegX => (inner, UvMode.World),
            _ => (frontEdges, UvMode.World),
        });

        return new BookModel(
            body.Build(),
            [BookRole.Spine, BookRole.Cloth, BookRole.Pages],
            front.Build(),
            [BookRole.Cover, BookRole.Cloth, BookRole.Endpaper],
            new Vector3((t / 2) - board, 0, -spineDepth),
            new Vector3(t, h, w));
    }

    /// <summary>A slim e-reader standing on edge; the outward edge carries a title label (baked into the spine texture).</summary>
    private static BookModel EReader(float h, float w, float t)
    {
        const int spine = 0, device = 1, screen = 2;
        var body = new MeshBuilder { WorldUvScale = 1f };
        body.AddBox(new Vector3(-t / 2, 0, -w), new Vector3(t / 2, h, 0), face => face == BoxFace.PosZ ? (spine, UvMode.Unit) : (device, UvMode.World));

        // E-ink screen on the front face, inside the bezel (M3 renders the summary onto it).
        var bezel = SceneUnits.M(9);
        var chin = SceneUnits.M(20);
        var x = (t / 2) + SceneUnits.M(0.15);
        body.AddFace(BoxFace.PosX, new Vector3(x, chin, -(w - bezel)), new Vector3(x, h - bezel, -bezel), screen, UvMode.Unit);

        return new BookModel(body.Build(), [BookRole.Spine, BookRole.Device, BookRole.Screen], null, [], Vector3.Zero, new Vector3(t, h, w));
    }

    private static float SpineZ(float x, float t, float bulge)
    {
        var r = 2 * x / t;
        return bulge * (1 - (r * r));
    }

    private static Vector3 SpineNormal(float x, float t, float bulge)
    {
        var slope = -8 * bulge * x / (t * t);
        return new Vector3(-slope, 0, 1).Normalized();
    }
}
