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

    /// <summary>Hover lift in and out (spec §3.6: the book lifts ~3 mm).</summary>
    public const double HoverSeconds = 0.12;

    /// <summary>Pull-out (spec §3.6 ~0.9 s): tip out from the top, slide out of the shelf, float to the reader.</summary>
    public const double TipSeconds = 0.25;
    public const double SlideSeconds = 0.3;
    public const double FloatSeconds = 0.35;

    /// <summary>Put back: the pull-out in reverse (spec §3.6 ~0.7 s); the quick version before a search trip (§3.8).</summary>
    public const double PutBackSeconds = 0.7;
    public const double QuickPutBackSeconds = 0.3;

    /// <summary>Front cover hinge or lid opening/closing; the e-reader's screen refresh.</summary>
    public const double OpenSeconds = 0.6;
    public const double ScreenRefreshSeconds = 0.25;

    /// <summary>How long a book found by search glows before it is pulled out (spec §3.8 arrival).</summary>
    public const double ArrivalGlowSeconds = 0.45;

    /// <summary>A picked genre's sign glows this long on arrival.</summary>
    public const double SignGlowSeconds = 0.9;
}
