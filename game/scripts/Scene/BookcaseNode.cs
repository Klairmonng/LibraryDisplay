using Godot;
using LibraryDisplay.Core.Layout;

namespace LibraryDisplay.Game.Scene;

/// <summary>
/// One bookcase unit (spec §3.2): painted wood, plinth, five shelves, crown on top, darker back panel.
/// Origin at floor level, horizontally centred, z = 0 at the shelves' front edge (bookcase extends to −z).
/// </summary>
public partial class BookcaseNode : Node3D
{
    public int UnitIndex { get; private set; }

    public void Setup(int unitIndex, ArrayMesh mesh, SceneMaterials materials)
    {
        UnitIndex = unitIndex;
        Name = $"Bookcase{unitIndex}";
        var instance = new MeshInstance3D { Name = "Mesh", Mesh = mesh };
        instance.SetSurfaceOverrideMaterial(0, materials.Wood);
        instance.SetSurfaceOverrideMaterial(1, materials.WoodDark);
        AddChild(instance);

        // Contact shadow, nudged right and back (away from the key light).
        AddChild(new MeshInstance3D
        {
            Name = "ContactShadow",
            Mesh = materials.ContactShadowMesh,
            Position = new Vector3(0.06f, 0.002f, -0.12f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            MaterialOverride = materials.ContactShadow,
        });
    }

    /// <summary>The unit mesh: surface 0 = wood, surface 1 = darker wood (back panel, plinth). All units share it.</summary>
    public static ArrayMesh BuildMesh(BookcaseUnitSpec spec)
    {
        ArgumentNullException.ThrowIfNull(spec);
        const int wood = 0, dark = 1;
        var inner = SceneUnits.M(spec.InnerWidthMm) / 2;
        var outer = SceneUnits.M(spec.OuterWidthMm) / 2;
        var depth = SceneUnits.M(spec.DepthMm);
        var outerDepth = SceneUnits.M(spec.OuterDepthMm);
        var total = SceneUnits.M(spec.TotalHeightMm);
        var top = SceneUnits.M(spec.TopBoardMm);
        var board = SceneUnits.M(spec.ShelfBoardMm);
        var plinth = SceneUnits.M(spec.PlinthMm);
        var lip = SceneUnits.M(6);
        var crown = SceneUnits.M(14);

        var builder = new MeshBuilder { WorldUvScale = 1.6f };

        // Side panels (full height under the crown).
        builder.AddBox(new Vector3(-outer, 0, -outerDepth), new Vector3(-inner, total - top, 0), wood);
        builder.AddBox(new Vector3(inner, 0, -outerDepth), new Vector3(outer, total - top, 0), wood);

        // Crown: slightly wider and deeper than the carcass, with a thin step under it.
        builder.AddBox(new Vector3(-outer - crown, total - top, -outerDepth - SceneUnits.M(4)), new Vector3(outer + crown, total, crown), wood);
        builder.AddBox(new Vector3(-outer - (crown / 2), total - top - SceneUnits.M(10), -outerDepth), new Vector3(outer + (crown / 2), total - top, crown / 2), dark);

        // Plinth, recessed, in darker wood.
        builder.AddBox(new Vector3(-inner, 0, -depth), new Vector3(inner, plinth, -SceneUnits.M(18)), dark);

        // Shelf boards with a small rounded-looking front lip (a thin strip set slightly forward).
        for (var shelf = 0; shelf < spec.ShelfCount; shelf++)
        {
            var floor = SceneUnits.M(spec.ShelfFloorMm(shelf));
            builder.AddBox(new Vector3(-inner, floor - board, -depth), new Vector3(inner, floor, 0), wood);
            builder.AddBox(new Vector3(-inner, floor - board + SceneUnits.M(3), 0), new Vector3(inner, floor - SceneUnits.M(3), lip), wood);
        }

        // Back panel.
        builder.AddBox(new Vector3(-inner, plinth, -outerDepth), new Vector3(inner, total - top, -depth), dark);

        return builder.Build();
    }
}
