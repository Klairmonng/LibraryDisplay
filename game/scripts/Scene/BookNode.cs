using Godot;
using LibraryDisplay.Core.Domain;
using LibraryDisplay.Core.Layout;

namespace LibraryDisplay.Game.Scene;

/// <summary>One book on a shelf: body mesh plus a hinged front cover, materials by surface role.</summary>
public partial class BookNode : Node3D
{
    private StandardMaterial3D _spine = null!;
    private StandardMaterial3D _cloth = null!;
    private StandardMaterial3D _cover = null!;
    private MeshInstance3D _body = null!;
    private MeshInstance3D? _front;

    public Book Book { get; private set; } = null!;
    public BookPlacement Placement { get; private set; } = null!;
    public BookModel Model { get; private set; } = null!;

    /// <summary>Carousel unit this book stands in.</summary>
    public int UnitIndex { get; private set; }

    /// <summary>Hinge for the front cover (rotate about Y to open); null for the e-reader.</summary>
    public Node3D? FrontHinge { get; private set; }

    /// <summary>True once a cover texture (file or generated) replaced the plain cloth cover.</summary>
    public bool HasCoverTexture { get; private set; }

    public void Setup(Book book, BookPlacement placement, int unitIndex, BookModel model, SceneMaterials shared)
    {
        Book = book;
        Placement = placement;
        UnitIndex = unitIndex;
        Model = model;
        Name = $"Book{book.Id}";

        _cloth = shared.Cloth(book.SpineColor);
        _spine = _cloth; // until the baked spine arrives
        _cover = _cloth;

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
        _spine = SceneMaterials.Textured(texture, Book.Format == BookFormat.Ebook ? 0.45f : 0.8f);
        ApplyMaterials(shared);
    }

    public void SetCoverTexture(Texture2D texture, SceneMaterials shared)
    {
        _cover = SceneMaterials.Textured(texture, 0.7f);
        HasCoverTexture = true;
        ApplyMaterials(shared);
    }

    public void ClearCoverTexture(SceneMaterials shared)
    {
        _cover = _cloth;
        HasCoverTexture = false;
        ApplyMaterials(shared);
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
        BookRole.Pages => shared.Pages,
        BookRole.Device => shared.Device,
        BookRole.Screen => shared.Screen,
        BookRole.Plastic => shared.Plastic,
        _ => _cloth,
    };
}
