namespace LibraryDisplay.Game.App;

/// <summary>Animation durations and easing in one place (staff-engineer conventions).</summary>
public static class Timings
{
    /// <summary>Carousel glide to a neighbouring unit (spec §3.1: ~0.4 s, ease-out, slight overshoot).</summary>
    public const double GlideSeconds = 0.45;

    /// <summary>Back-easing overshoot strength is fixed in Godot; this caps how far a long glide may overshoot.</summary>
    public const double MaxGlideSeconds = 0.9;

    /// <summary>Extra glide time per additional unit travelled (multi-unit jumps via a genre sign).</summary>
    public const double GlidePerExtraUnitSeconds = 0.08;

    /// <summary>Camera zoom into or out of the focus view (spec §12.4).</summary>
    public const double FocusSeconds = 0.55;

    /// <summary>One wheel step up or down the shelves in the focus view.</summary>
    public const double ShelfScrollSeconds = 0.3;

    /// <summary>Books sliding to their new places after a drag-and-drop or "Sort by colour".</summary>
    public const double ShuffleSeconds = 0.35;

    /// <summary>Pause between automatic shelf scrolls while a dragged book is held at the screen edge.</summary>
    public const double DragAutoScrollSeconds = 0.6;

    /// <summary>Cover textures fetched after the carousel settles on a unit.</summary>
    public const double CoverRefreshDelaySeconds = 0.05;
}
