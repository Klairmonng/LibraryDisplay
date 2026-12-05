using LibraryDisplay.Core.Layout;

namespace LibraryDisplay.Core.Search;

public enum TravelKind
{
    /// <summary>Already there.</summary>
    None,

    /// <summary>Normal carousel glide (d ≤ 2): 0.4 s + 0.15 s per unit, ease-out.</summary>
    Glide,

    /// <summary>
    /// Far trip (d ≥ 3): the camera speeds up, sweeps past the full-size bookcases and slows into the target, in the
    /// same time whatever the distance (user, 2026-12-05: bookcases keep their size; replaces the sliver collapse).
    /// </summary>
    Rush,
}

/// <summary>One animation frame: the camera x (mm, carousel coordinates).</summary>
public sealed record TravelFrame(double CameraXMm);

/// <summary>
/// Plans the trip to a search hit (spec §3.8). The scene tweens t from 0 to 1 over <see cref="TravelPlan.DurationSeconds"/>
/// and applies <see cref="TravelPlan.Sample"/>; timing and easing live here so they are testable.
/// </summary>
public static class TravelPlanner
{
    public const int RushMinDistance = 3;
    public const double GlideBaseSeconds = 0.4;
    public const double GlidePerUnitSeconds = 0.15;

    /// <summary>A far trip takes this long regardless of distance.</summary>
    public const double RushSeconds = 1.0;

    public static TravelPlan Plan(int fromUnit, int toUnit, CarouselModel carousel)
    {
        ArgumentNullException.ThrowIfNull(carousel);
        fromUnit = carousel.Clamp(fromUnit);
        toUnit = carousel.Clamp(toUnit);
        var distance = Math.Abs(toUnit - fromUnit);
        var kind = distance == 0 ? TravelKind.None : distance < RushMinDistance ? TravelKind.Glide : TravelKind.Rush;
        var duration = kind switch
        {
            TravelKind.None => 0,
            TravelKind.Glide => GlideBaseSeconds + (GlidePerUnitSeconds * distance),
            _ => RushSeconds,
        };
        return new TravelPlan(kind, fromUnit, toUnit, duration, carousel.CenterOf(fromUnit), carousel.CenterOf(toUnit));
    }
}

public sealed class TravelPlan
{
    private readonly double _fromXMm;
    private readonly double _toXMm;

    internal TravelPlan(TravelKind kind, int fromUnit, int toUnit, double durationSeconds, double fromXMm, double toXMm)
    {
        Kind = kind;
        FromUnit = fromUnit;
        ToUnit = toUnit;
        DurationSeconds = durationSeconds;
        _fromXMm = fromXMm;
        _toXMm = toXMm;
    }

    public TravelKind Kind { get; }
    public int FromUnit { get; }
    public int ToUnit { get; }
    public double DurationSeconds { get; }
    public int Distance => Math.Abs(ToUnit - FromUnit);

    /// <summary>The frame at normalised time <paramref name="t"/> (0..1, clamped).</summary>
    public TravelFrame Sample(double t)
    {
        t = Math.Clamp(t, 0, 1);
        var move = Kind switch
        {
            TravelKind.None => 1,
            TravelKind.Glide => Easing.OutCubic(t),
            _ => Easing.InOutCubic(t),
        };
        return new TravelFrame(_fromXMm + ((_toXMm - _fromXMm) * move));
    }
}

/// <summary>Standard easing curves on 0..1.</summary>
public static class Easing
{
    public static double OutCubic(double t) => 1 - Math.Pow(1 - t, 3);

    public static double InOutCubic(double t) => t < 0.5 ? 4 * t * t * t : 1 - (Math.Pow((-2 * t) + 2, 3) / 2);

    /// <summary>Ease-out with a small overshoot (springy settle).</summary>
    public static double OutBack(double t)
    {
        const double c1 = 1.70158;
        const double c3 = c1 + 1;
        return 1 + (c3 * Math.Pow(t - 1, 3)) + (c1 * Math.Pow(t - 1, 2));
    }
}
