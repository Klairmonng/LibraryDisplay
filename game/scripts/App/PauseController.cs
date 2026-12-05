using Godot;
using LibraryDisplay.Core.Infrastructure;
using LibraryDisplay.Game.Desktop;
using Microsoft.Extensions.Logging;

namespace LibraryDisplay.Game.App;

/// <summary>
/// Fully pauses the Display (spec §6.2) while nobody can see it: session locked, a full-screen app or game (or any
/// window) covering its monitor, tray → Pause, or on battery when Settings ask for it. Paused = scene tree paused
/// (tweens, animations, input), render loop off and the idle loop slowed to ten checks a second.
/// </summary>
public partial class PauseController : Node
{
    private const double CheckSeconds = 2.0;
    private const int PausedSleepUsec = 100_000;

    private ILogger _log = null!;
    private double _sinceCheck = CheckSeconds;
    private int _runningSleepUsec;
    private bool _manual;

    /// <summary>Raised on the main thread whenever <see cref="Reason"/> changes.</summary>
    public event Action<PauseReason>? Changed;

    public PauseReason Reason { get; private set; } = PauseReason.None;

    public bool Paused => Reason != PauseReason.None;

    /// <summary>Tray → Pause / Resume.</summary>
    public bool Manual
    {
        get => _manual;
        set
        {
            _manual = value;
            Check();
        }
    }

    public override void _Ready()
    {
        Name = "PauseController";
        ProcessMode = ProcessModeEnum.Always;
        _log = AppServices.Logger<PauseController>();
        _runningSleepUsec = OS.LowProcessorUsageModeSleepUsec;
    }

    public override void _Process(double delta)
    {
        _sinceCheck += delta;
        if (_sinceCheck >= CheckSeconds)
        {
            Check();
        }
    }

    public override void _ExitTree() => Apply(PauseReason.None);

    /// <summary>Reads the signals now and pauses or resumes.</summary>
    public void Check()
    {
        _sinceCheck = 0;
        PauseSignals signals;
        try
        {
            var monitor = MonitorList.Resolve(AppServices.Settings, physical: true);
            var rect = monitor is null
                ? default
                : PixelRect.FromSize(monitor.Bounds.Position.X, monitor.Bounds.Position.Y, monitor.Bounds.Size.X, monitor.Bounds.Size.Y);
            signals = PauseSignalsReader.Read(_manual, rect);
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException or InvalidOperationException)
        {
            _log.LogWarning(ex, "Pause signals unavailable; only tray → Pause works");
            signals = new PauseSignals(_manual, Locked: false, FullScreen: false, OnBattery: false);
        }

        var reason = PauseRules.Decide(signals, AppServices.Settings.PauseOnBattery);
        if (reason != Reason)
        {
            Apply(reason);
        }
    }

    private void Apply(PauseReason reason)
    {
        var was = Reason;
        Reason = reason;
        var paused = reason != PauseReason.None;
        if (IsInsideTree())
        {
            GetTree().Paused = paused;
        }

        RenderingServer.RenderLoopEnabled = !paused;
        OS.LowProcessorUsageModeSleepUsec = paused ? PausedSleepUsec : _runningSleepUsec;
        if (was != reason)
        {
            _log?.LogInformation(paused ? "Paused ({Reason})" : "Resumed (was {Reason})", paused ? reason : was);
            Changed?.Invoke(reason);
        }
    }
}
