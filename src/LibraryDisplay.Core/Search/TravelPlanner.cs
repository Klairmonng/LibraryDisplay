using LibraryDisplay.Core.Layout;

namespace LibraryDisplay.Core.Search;

public enum TravelKind
{
    /// <summary>Already there.</summary>
    None,

    /// <summary>Normal carousel glide (d ≤ 2).</summary>
    Glide,

    /// <summary>Units in between collapse into slivers, the row whooshes past, slivers spring back (d ≥ 3).</summary>
    Collapse,
}

/// <summary>One animation frame: camera x (mm, carousel coordinates) and each unit's horizontal scale.</summary>
public sealed record TravelFrame(double CameraXMm, IReadOnlyList<double> UnitScales);

/// <summary>
/// Plans the trip to a search hit (spec §3.8). The scene tweens t from 0 to 1 over <see cref="TravelPlan.DurationSeconds"/>
/// and applies <see cref="TravelPlan.Sample"/>; all timing and geometry live here so they are testable.
/// </summary>
public static class TravelPlanner
{
    public const int CollapseMinDistance = 3;
    public const double GlideBaseSeconds = 0.4;
    public const double GlidePerUnitSeconds = 0.15;
    public const double SliverScale = 0.08;

    /// <summary>Collapse wave + whoosh, regardless of distance.</summary>
    public const double CollapseTravelSeconds = 1.0;

    /// <summary>Of the travel time, the staggered collapse wave takes this long before the row moves.</summary>
    public const double CollapseWaveSeconds = 0.3;

    public const double SpringBackSeconds = 0.35;

    public static TravelPlan Plan(int fromUnit, int toUnit, CarouselModel carousel)
    {
        ArgumentNullException.ThrowIfNull(carousel);
        fromUnit = carousel.Clamp(fromUnit);
        toUnit = carousel.Clamp(toUnit);
        var distance = Math.Abs(toUnit - fromUnit);
        var kind = distance == 0 ? TravelKind.None : distance < CollapseMinDistance ? TravelKind.Glide : TravelKind.Collapse;
        var duration = kind switch
        {
            TravelKind.None => 0,
            TravelKind.Glide => GlideBaseSeconds + (GlidePerUnitSeconds * distance),
            _ => CollapseTravelSeconds + SpringBackSeconds,
        };
        return new TravelPlan(kind, fromUnit, toUnit, duration, carousel);
    }
}

public sealed class TravelPlan
{
    private readonly CarouselModel _carousel;
    private readonly int _low;
    private readonly int _high;

    internal TravelPlan(TravelKind kind, int fromUnit, int toUnit, double durationSeconds, CarouselModel carousel)
    {
        Kind = kind;
        FromUnit = fromUnit;
        ToUnit = toUnit;
        DurationSeconds = durationSeconds;
        _carousel = carousel;
        _low = Math.Min(fromUnit, toUnit);
        _high = Math.Max(fromUnit, toUnit);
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
        var scales = new double[_carousel.Count];
        Array.Fill(scales, 1.0);

        double move;
        if (Kind == TravelKind.Collapse)
        {
            var seconds = t * DurationSeconds;
            ApplyCollapse(scales, seconds);
            move = Easing.InOutCubic(Phase(seconds, TravelPlanner.CollapseWaveSeconds, TravelPlanner.CollapseTravelSeconds));
        }
        else
        {
            move = Kind == TravelKind.None ? 1 : Easing.OutCubic(t);
        }

        var from = CenterOf(FromUnit, scales);
        var to = CenterOf(ToUnit, scales);
        return new TravelFrame(from + ((to - from) * move), scales);
    }

    /// <summary>Centre of a unit when units have the given scales (unit 0 at full width is centred at 0).</summary>
    public double CenterOf(int unit, IReadOnlyList<double> scales)
    {
        ArgumentNullException.ThrowIfNull(scales);
        var width = _carousel.UnitWidthMm;
        var left = 0.0;
        for (var i = 0; i < unit; i++)
        {
            left += width * scales[i];
            left += _carousel.GapBefore(i + 1) * scales[i + 1];
        }

        return left + (width * scales[unit] / 2) - (width / 2);
    }

    private void ApplyCollapse(double[] scales, double seconds)
    {
        var between = _high - _low - 1;
        if (between <= 0)
        {
            return;
        }

        var shrinkSeconds = TravelPlanner.CollapseWaveSeconds / 2;
        var staggerSeconds = TravelPlanner.CollapseWaveSeconds - shrinkSeconds;
        var springStart = TravelPlanner.CollapseTravelSeconds;
        for (var k = 0; k < between; k++)
        {
            // The wave runs from the current unit towards the target.
            var unit = FromUnit < ToUnit ? FromUnit + 1 + k : FromUnit - 1 - k;
            var delay = between == 1 ? 0 : staggerSeconds * k / (between - 1);
            double scale;
            if (seconds < springStart)
            {
                var shrink = Easing.InOutCubic(Phase(seconds, delay, delay + shrinkSeconds));
                scale = 1 - ((1 - TravelPlanner.SliverScale) * shrink);
            }
            else
            {
                var grow = Easing.OutBack(Phase(seconds, springStart, springStart + TravelPlanner.SpringBackSeconds));
                scale = TravelPlanner.SliverScale + ((1 - TravelPlanner.SliverScale) * grow);
            }

            scales[unit] = Math.Max(scale, 0.01);
        }
    }

    private static double Phase(double value, double start, double end) =>
        end <= start ? (value >= end ? 1 : 0) : Math.Clamp((value - start) / (end - start), 0, 1);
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
