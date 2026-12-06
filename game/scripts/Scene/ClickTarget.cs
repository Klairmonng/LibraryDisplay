using Godot;

namespace LibraryDisplay.Game.Scene;

/// <summary>
/// A clickable region (genre sign, carousel arrow). The scene ray-casts against these itself, so the same path
/// will serve forwarded wallpaper input in M3/M5.
/// </summary>
public partial class ClickTarget : Area3D
{
    public Action? Clicked { get; set; }

    public static ClickTarget Box(string name, Vector3 size, Action onClick)
    {
        var target = new ClickTarget { Name = name, Clicked = onClick, InputRayPickable = false, Monitoring = false };
        target.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = size } });
        return target;
    }
}
