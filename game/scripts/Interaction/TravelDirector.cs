using Godot;
using LibraryDisplay.Core.Layout;
using LibraryDisplay.Core.Search;
using LibraryDisplay.Game.App;
using LibraryDisplay.Game.Scene;
using Microsoft.Extensions.Logging;

namespace LibraryDisplay.Game.Interaction;

/// <summary>
/// Plays a search trip (spec §3.8): Core's <see cref="TravelPlanner"/> owns the timing and easing (a glide for
/// nearby units, a fixed-time rush past full-size bookcases for far ones); this node tweens t from 0 to 1 and moves
/// the camera to each sample.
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

    public async Task RunAsync(int toUnit, CarouselModel carousel, CarouselRig rig)
    {
        ArgumentNullException.ThrowIfNull(carousel);
        ArgumentNullException.ThrowIfNull(rig);
        var plan = TravelPlanner.Plan(rig.CurrentUnit, toUnit, carousel);
        Kind = plan.Kind;
        _log.LogInformation("Travel {Kind} from unit {From} to {To} ({Distance} units, {Seconds:F2} s)", plan.Kind, plan.FromUnit, plan.ToUnit, plan.Distance, plan.DurationSeconds);
        if (plan.Kind != TravelKind.None)
        {
            Travelling = true;
            var done = new TaskCompletionSource();
            var tween = CreateTween();
            tween.TweenMethod(Callable.From<float>(t => rig.SetTravelX(SceneUnits.M(plan.Sample(t).CameraXMm))), 0f, 1f, plan.DurationSeconds);
            tween.Finished += () => done.TrySetResult();
            await done.Task;
            Travelling = false;
        }

        rig.FinishTravel(plan.ToUnit);
    }
}
