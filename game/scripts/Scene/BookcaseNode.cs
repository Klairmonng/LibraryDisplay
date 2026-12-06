using Godot;
using LibraryDisplay.Core.Domain;

namespace LibraryDisplay.Game.Scene;

/// <summary>
/// One bookcase unit (spec §3.2): Blender-authored GLB mesh (classic oak, dark study, gothic, sci-fi, modern)
/// matching <see cref="LibraryDisplay.Core.Layout.BookcaseUnitSpec.Default"/> dimensions.
/// Origin at floor level, horizontally centred, z = 0 at the shelves' front edge (bookcase extends to −z).
/// </summary>
public partial class BookcaseNode : Node3D
{
    private const string ModelDirectory = "res://assets/models/bookcases";
    private const string MainMaterialName = "BookcaseMain";
    private const string DarkMaterialName = "BookcaseDark";
    private const string AccentMaterialName = "BookcaseAccent";

    public int UnitIndex { get; private set; }

    public void Setup(int unitIndex, Mesh mesh, BookcaseStyle style, SceneMaterials materials)
    {
        ArgumentNullException.ThrowIfNull(mesh);
        ArgumentNullException.ThrowIfNull(materials);
        UnitIndex = unitIndex;
        Name = $"Bookcase{unitIndex}";
        var palette = materials.PaletteFor(style);
        var instance = new MeshInstance3D { Name = "Mesh", Mesh = mesh };
        var surfaces = mesh.GetSurfaceCount();
        for (var i = 0; i < surfaces; i++)
        {
            instance.SetSurfaceOverrideMaterial(i, MaterialForSurface(mesh, i, palette));
        }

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

    /// <summary>
    /// Loads the Blender-exported GLB mesh for <paramref name="style"/>. Uses Godot's imported
    /// <see cref="PackedScene"/> when available (exported builds and imported projects), or reads the GLB file
    /// directly via <see cref="GltfDocument"/> in un-imported dev worktrees.
    /// </summary>
    public static Mesh LoadMesh(BookcaseStyle style)
    {
        var resolved = style == BookcaseStyle.Auto ? BookcaseStyle.ClassicOak : style;
        return LoadModelMesh($"{ModelDirectory}/{resolved.ToDbValue()}.glb");
    }

    /// <summary>Loads a Blender-exported GLB mesh (imported <see cref="PackedScene"/> or direct <see cref="GltfDocument"/>).</summary>
    public static Mesh LoadModelMesh(string resPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(resPath);
        if (TryLoadImportedMesh(resPath) is { } imported)
        {
            return imported;
        }

        var diskPath = ProjectSettings.GlobalizePath(resPath);
        if (File.Exists(diskPath) && TryLoadGltfMesh(diskPath) is { } gltf)
        {
            return gltf;
        }

        throw new InvalidOperationException($"Model '{resPath}' could not be loaded (run tools/blender/build_bookcases.py).");
    }

    private static Mesh? TryLoadImportedMesh(string resPath)
    {
        if (!ResourceLoader.Exists(resPath))
        {
            return null;
        }

        var packed = ResourceLoader.Load<PackedScene>(resPath);
        if (packed is null)
        {
            return null;
        }

        var root = packed.Instantiate();
        try
        {
            return FindMesh(root);
        }
        finally
        {
            root.Free();
        }
    }

    private static Mesh? TryLoadGltfMesh(string diskPath)
    {
        using var document = new GltfDocument();
        using var state = new GltfState();
        if (document.AppendFromFile(diskPath, state) != Error.Ok)
        {
            return null;
        }

        var root = document.GenerateScene(state);
        if (root is null)
        {
            return null;
        }

        try
        {
            return FindMesh(root);
        }
        finally
        {
            root.Free();
        }
    }

    private static Mesh? FindMesh(Node node)
    {
        if (node is MeshInstance3D { Mesh: { } mesh })
        {
            return mesh;
        }

        foreach (var child in node.GetChildren())
        {
            if (FindMesh(child) is { } found)
            {
                return found;
            }
        }

        return null;
    }

    private static StandardMaterial3D MaterialForSurface(Mesh mesh, int index, BookcasePalette palette)
    {
        var name = mesh.SurfaceGetMaterial(index)?.ResourceName;
        return name switch
        {
            MainMaterialName => palette.Main,
            DarkMaterialName => palette.Dark,
            AccentMaterialName => palette.Accent,
            _ => index switch
            {
                1 => palette.Dark,
                2 => palette.Accent,
                _ => palette.Main,
            },
        };
    }
}
