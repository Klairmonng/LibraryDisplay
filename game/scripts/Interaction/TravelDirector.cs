using Godot;
using LibraryDisplay.Core.Layout;
using LibraryDisplay.Core.Search;
using LibraryDisplay.Game.Scene;
using Microsoft.Extensions.Logging;
using LibraryDisplay.Game.App;

namespace LibraryDisplay.Game.Interaction;

/// <summary>A scene node that belongs to carousel units <paramref name="FirstUnit"/>..<paramref name="LastUnit"/> (signs span a genre).</summary>
public readonly record struct UnitBound(Node3D Node, int FirstUnit, int LastUnit);

/// <summary>
/// Plays a search trip (spec §3.8, senior-engineer T3.6): Core's <see cref="TravelPlanner"/> owns the timing and
/// geometry; this node tweens t from 0 to 1 and applies each sample — the camera x, and every unit squeezed to its
/// sliver width and shifted to its sampled centre. Original transforms are restored exactly on arrival.
/// </summary>
public partial class TravelDirector : Node
{
    private ILogger _log = null!;

    public bool Travelling { get; private set; }

    /// <summary>The kind of the trip in progress (or the last one).</summary>
    public TravelKind Kind { get; private set; }

    public override void _Ready()
    {
        Name = "Travel";
        _log = AppServices.Logger<TravelDirector>();
    }

    public async Task RunAsync(int toUnit, CarouselModel carousel, CarouselRig rig, IReadOnlyList<UnitBound> nodes)
    {
        ArgumentNullException.ThrowIfNull(carousel);
        ArgumentNullException.ThrowIfNull(rig);
        ArgumentNullException.ThrowIfNull(nodes);
        var plan = TravelPlanner.Plan(rig.CurrentUnit, toUnit, carousel);
        Kind = plan.Kind;
        _log.LogInformation("Travel {Kind} from unit {From} to {To} ({Distance} units, {Seconds:F2} s)", plan.Kind, plan.FromUnit, plan.ToUnit, plan.Distance, plan.DurationSeconds);
        if (plan.Kind == TravelKind.None)
        {
            rig.FinishTravel(plan.ToUnit);
            return;
        }

        Travelling = true;
        var originals = nodes.Select(n => n.Node.Transform).ToArray();
        var oldCenters = nodes.Select(n => (carousel.CenterOf(n.FirstUnit) + carousel.CenterOf(n.LastUnit)) / 2).ToArray();
        var done = new TaskCompletionSource();
        var tween = CreateTween();
        tween.TweenMethod(
            Callable.From<float>(t => Apply(plan, plan.Sample(t), rig, nodes, originals, oldCenters)),
            0f,
            1f,
            plan.DurationSeconds);
        tween.Finished += () => done.TrySetResult();
        await done.Task;

        for (var i = 0; i < nodes.Count; i++)
        {
            if (GodotObject.IsInstanceValid(nodes[i].Node))
            {
                nodes[i].Node.Transform = originals[i];
            }
        }

        Travelling = false;
        rig.FinishTravel(plan.ToUnit);
    }

    private static void Apply(TravelPlan plan, TravelFrame frame, CarouselRig rig, IReadOnlyList<UnitBound> nodes, Transform3D[] originals, double[] oldCenters)
    {
        rig.SetTravelX(SceneUnits.M(frame.CameraXMm));
        if (plan.Kind != TravelKind.Collapse)
        {
            return;
        }

        for (var i = 0; i < nodes.Count; i++)
        {
            var (node, first, last) = nodes[i];
            if (!GodotObject.IsInstanceValid(node))
            {
                continue;
            }

            var count = last - first + 1;
            var scale = 0.0;
            var center = 0.0;
            for (var u = first; u <= last; u++)
            {
                scale += frame.UnitScales[u];
                center += plan.CenterOf(u, frame.UnitScales);
            }

            scale /= count;
            center /= count;
            var original = originals[i];
            var s = (float)scale;
            var x = SceneUnits.M(center) + ((original.Origin.X - SceneUnits.M(oldCenters[i])) * s);
            node.Transform = new Transform3D(Basis.FromScale(new Vector3(s, 1, 1)) * original.Basis, new Vector3(x, original.Origin.Y, original.Origin.Z));
        }
    }
}
