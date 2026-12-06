using Godot;
using LibraryDisplay.Core.Domain;
using LibraryDisplay.Core.Layout;

namespace LibraryDisplay.Game.Scene;

/// <summary>
/// One book on a shelf: body mesh plus a hinged front cover, materials by surface role. In M3 it can glow
/// (hover, search arrival), open its cover and show a summary page (spec §3.6).
/// </summary>
public partial class BookNode : Node3D
{
    /// <summary>How far the front cover swings open (spec §3.6: ~160°).</summary>
    public const float OpenAngleDegrees = 160f;

    private const float GlowWidth = 0.003f;

    private StandardMaterial3D _spine = null!;
    private StandardMaterial3D _cloth = null!;
    private StandardMaterial3D _cover = null!;
    private StandardMaterial3D _backCover = null!;
    private StandardMaterial3D _pages = null!;
    private Texture2D? _spineTexture;
    private Material? _screenPage;
    private Material? _pageMaterial;
    private Texture2D? _pageTexture;
    private MeshInstance3D _body = null!;
    private MeshInstance3D? _front;
    private MeshInstance3D? _page;
    private MeshInstance3D? _glowBody;
    private MeshInstance3D? _glowFront;
    private SceneMaterials _shared = null!;

    public Book Book { get; private set; } = null!;
    public BookPlacement Placement { get; private set; } = null!;
    public BookModel Model { get; private set; } = null!;

    /// <summary>Carousel unit this book stands in.</summary>
    public int UnitIndex { get; private set; }

    /// <summary>Hinge for the front cover (rotate about Y to open); null for the e-reader.</summary>
    public Node3D? FrontHinge { get; private set; }

    /// <summary>True once a baked spine texture replaced the plain cloth spine.</summary>
    public bool HasSpineTexture => _spineTexture is not null;

    /// <summary>True once a cover texture (file or generated) replaced the plain cloth cover.</summary>
    public bool HasCoverTexture { get; private set; }

    /// <summary>True once an on-demand back-cover texture replaced the plain cloth back cover.</summary>
    public bool HasBackCoverTexture { get; private set; }

    public void Setup(Book book, BookPlacement placement, int unitIndex, BookModel model, SceneMaterials shared)
    {
        Book = book;
        Placement = placement;
        UnitIndex = unitIndex;
        Model = model;
        _shared = shared;
        Name = $"Book{book.Id}";

        _cloth = shared.Cloth(book.SpineColor);
        _spine = _cloth; // until the baked spine arrives
        _cover = _cloth;
        _backCover = _cloth;
        _pages = shared.PagesFor(book);

        _body = new MeshInstance3D { Name = "Body", Mesh = model.Body };
        AddChild(_body);
        if (model.Front is not null)
        {
            FrontHinge = new Node3D { Name = "FrontHinge", Position = model.HingeOrigin };
            AddChild(FrontHinge);
            _front = new MeshInstance3D { Name = "FrontCover", Mesh = model.Front };
            FrontHinge.AddChild(_front);
        }

        ApplyMaterials(shared);
    }

    /// <summary>A new place after a re-layout (drag-and-drop, sort by colour); the caller moves the node.</summary>
    public void Relocate(BookPlacement placement, int unitIndex)
    {
        Placement = placement;
        UnitIndex = unitIndex;
    }

    public void SetSpineTexture(Texture2D texture, SceneMaterials shared)
    {
        ReleaseSpineMaterial();
        _spineTexture = texture;
        _spine = SceneMaterials.Textured(texture, Book.Format == BookFormat.Ebook ? 0.45f : 0.8f);
        ApplyMaterials(shared);
    }

    public void ClearSpineTexture(SceneMaterials shared)
    {
        if (_spineTexture is null)
        {
            return;
        }

        ReleaseSpineMaterial();
        ApplyMaterials(shared);
    }

    public void SetCoverTexture(Texture2D texture, SceneMaterials shared)
    {
        ReleaseCoverMaterial();
        _cover = SceneMaterials.Textured(texture, 0.7f);
        HasCoverTexture = true;
        ApplyMaterials(shared);
    }

    public void SetBackCoverTexture(Texture2D texture, SceneMaterials shared)
    {
        ReleaseBackCoverMaterial();
        _backCover = SceneMaterials.Textured(texture, 0.75f);
        HasBackCoverTexture = true;
        ApplyMaterials(shared);
    }

    public void ClearCoverTexture(SceneMaterials shared)
    {
        ReleaseCoverMaterial();
        ReleaseBackCoverMaterial();
        ApplyMaterials(shared);
    }

    public void ClearBackCoverTexture(SceneMaterials shared)
    {
        if (!HasBackCoverTexture)
        {
            return;
        }

        ReleaseBackCoverMaterial();
        ApplyMaterials(shared);
    }

    public override void _ExitTree()
    {
        HidePage();
        ClearSurfaceOverrides();
        ReleaseSpineMaterial();
        ReleaseCoverMaterial();
        ReleaseBackCoverMaterial();
        _cloth?.Dispose();
        _cloth = null!;
    }

    /// <summary>Centre of the closed book in its own frame (metres, unscaled).</summary>
    public Vector3 LocalCenter => new(0, Model.Size.Y / 2, -Model.Size.Z / 2);

    /// <summary>Soft outline in the mood's accent colour (hover, search arrival); null removes it.</summary>
    public void SetGlow(Color? color)
    {
        if (color is not { } glow)
        {
            _glowBody?.QueueFree();
            _glowFront?.QueueFree();
            _glowBody = null;
            _glowFront = null;
            return;
        }

        if (_glowBody is null)
        {
            _glowBody = OutlineGlow.Hull("Glow", Model.Body, LocalCenter, GlowWidth);
            AddChild(_glowBody);
            if (FrontHinge is not null && Model.Front is not null)
            {
                _glowFront = OutlineGlow.Hull("Glow", Model.Front, LocalCenter - Model.HingeOrigin, GlowWidth);
                FrontHinge.AddChild(_glowFront);
            }
        }

        OutlineGlow.SetColor(_glowBody, glow);
        if (_glowFront is not null)
        {
            OutlineGlow.SetColor(_glowFront, glow);
        }
    }

    /// <summary>Front cover hinge: 0 = closed, 1 = open by <see cref="OpenAngleDegrees"/>.</summary>
    public void SetOpenAmount(float amount)
    {
        if (FrontHinge is not null)
        {
            FrontHinge.Rotation = new Vector3(0, -Mathf.DegToRad(OpenAngleDegrees) * amount, 0);
        }
    }

    /// <summary>Size in millimetres of the summary page this format shows (page block, e-ink screen or case lid).</summary>
    public Vector2 PageSizeMm
    {
        get
        {
            var (min, max, _) = PageRect();
            return new Vector2(Mathf.Abs(max.Z - min.Z), max.Y - min.Y) * 1000f;
        }
    }

    /// <summary>
    /// Shows the summary page (spec §3.6 Open): on the first page under the front cover, on the e-reader's screen,
    /// or on the inside of the audiobook case's lid. The book owns <paramref name="texture"/> from here and frees it
    /// when the page is hidden.
    /// </summary>
    public void ShowPage(Texture2D texture)
    {
        HidePage();
        var material = SceneMaterials.Page(texture);
        _pageTexture = texture;
        _pageMaterial = material;
        if (Book.Format == BookFormat.Ebook)
        {
            _screenPage = material;
            ApplyMaterials(_shared);
            return;
        }

        var (min, max, face) = PageRect();
        var builder = new MeshBuilder();
        builder.AddFace(face, min, max, 0, UvMode.Unit);
        _page = new MeshInstance3D { Name = "SummaryPage", Mesh = builder.Build(), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
        _page.SetSurfaceOverrideMaterial(0, material);
        (Book.Format == BookFormat.Audiobook && FrontHinge is not null ? FrontHinge : this).AddChild(_page);
    }

    public void HidePage()
    {
        if (_page is not null)
        {
            _page.Mesh.Dispose();
            _page.QueueFree();
            _page = null;
        }

        if (_screenPage is not null)
        {
            _screenPage = null;
            ApplyMaterials(_shared);
        }

        // Freed now rather than whenever the .NET GC runs: each page is a texture of a few MB.
        _pageMaterial?.Dispose();
        _pageMaterial = null;
        _pageTexture?.Dispose();
        _pageTexture = null;
    }

    /// <summary>Where the page goes, in the frame of the node it hangs on (book or lid hinge).</summary>
    private (Vector3 Min, Vector3 Max, BoxFace Face) PageRect()
    {
        var size = Model.Size;
        var (t, h, w) = (size.X, size.Y, size.Z);
        var mm = SceneUnits.M(1);
        switch (Book.Format)
        {
            case BookFormat.Ebook:
                // Matches the screen quad in BookMeshFactory.EReader (9 mm bezel, 20 mm chin).
                var x = (t / 2) + SceneUnits.M(0.15);
                return (new Vector3(x, 20 * mm, -(w - (9 * mm))), new Vector3(x, h - (9 * mm), -9 * mm), BoxFace.PosX);
            case BookFormat.Audiobook:
                // Inside of the lid, in hinge space; faces the viewer once the lid is open.
                var lidSpan = w + Model.HingeOrigin.Z;
                return (new Vector3(-0.2f * mm, 2 * mm, -(lidSpan - (2 * mm))), new Vector3(-0.2f * mm, h - (2 * mm), -2 * mm), BoxFace.NegX);
            default:
                var front = Model.HingeOrigin.X + (0.25f * mm);
                var spineSide = Model.HingeOrigin.Z - (1.5f * mm);
                return (new Vector3(front, 3 * mm, -(w - (3.5f * mm))), new Vector3(front, h - (3 * mm), spineSide), BoxFace.PosX);
        }
    }

    private void ApplyMaterials(SceneMaterials shared)
    {
        for (var i = 0; i < Model.BodyRoles.Count; i++)
        {
            _body.SetSurfaceOverrideMaterial(i, MaterialFor(Model.BodyRoles[i], shared));
        }

        if (_front is not null)
        {
            for (var i = 0; i < Model.FrontRoles.Count; i++)
            {
                _front.SetSurfaceOverrideMaterial(i, MaterialFor(Model.FrontRoles[i], shared));
            }
        }
    }

    private Material MaterialFor(BookRole role, SceneMaterials shared) => role switch
    {
        BookRole.Spine => _spine,
        BookRole.Cloth => _cloth,
        BookRole.Cover => _cover,
        BookRole.BackCover => _backCover,
        BookRole.Pages => _pages,
        BookRole.Endpaper => shared.Endpaper,
        BookRole.EndpaperLit => shared.EndpaperLit,
        BookRole.Device => shared.Device,
        BookRole.Screen => _screenPage ?? (HasCoverTexture ? _cover : shared.Screen),
        BookRole.Plastic => shared.Plastic,
        _ => _cloth,
    };

    private void ClearSurfaceOverrides()
    {
        if (_body is not null)
        {
            for (var i = 0; i < Model.BodyRoles.Count; i++)
            {
                _body.SetSurfaceOverrideMaterial(i, null);
            }
        }

        if (_front is not null)
        {
            for (var i = 0; i < Model.FrontRoles.Count; i++)
            {
                _front.SetSurfaceOverrideMaterial(i, null);
            }
        }
    }

    private void ReleaseSpineMaterial()
    {
        if (!ReferenceEquals(_spine, _cloth))
        {
            _spine?.Dispose();
            _spine = _cloth;
        }

        _spineTexture?.Dispose();
        _spineTexture = null;
    }

    private void ReleaseCoverMaterial()
    {
        if (!ReferenceEquals(_cover, _cloth))
        {
            _cover?.Dispose();
            _cover = _cloth;
        }

        HasCoverTexture = false;
    }

    private void ReleaseBackCoverMaterial()
    {
        if (!ReferenceEquals(_backCover, _cloth))
        {
            _backCover?.Dispose();
            _backCover = _cloth;
        }

        HasBackCoverTexture = false;
    }
}
