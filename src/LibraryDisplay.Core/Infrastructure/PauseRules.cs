namespace LibraryDisplay.Core.Infrastructure;

/// <summary>Why the Display is fully paused (spec §6.2); <see cref="None"/> = running.</summary>
public enum PauseReason
{
    None,

    /// <summary>Tray → Pause.</summary>
    Manual,

    /// <summary>Session locked, screen saver or another user's session in front.</summary>
    Locked,

    /// <summary>A full-screen app or game (or any window) covers the Display's monitor.</summary>
    FullScreen,

    /// <summary>On battery with Settings → Pause on battery on.</summary>
    Battery,
}

/// <summary>What the pause monitor observed in one check (every 2 s).</summary>
public sealed record PauseSignals(bool Manual, bool Locked, bool FullScreen, bool OnBattery);

/// <summary>
/// The pause rules of spec §6.2: rendering stops while nobody can see the library (locked, covered by a full-screen
/// window), when the user asks, and optionally on battery. Pure, so the Godot layer only gathers signals.
/// </summary>
public static class PauseRules
{
    /// <summary>Windows of the desktop shell: the desktop itself and the taskbars never count as covering the monitor.</summary>
    private static readonly HashSet<string> ShellClasses = new(StringComparer.Ordinal)
    {
        "Progman",
        "WorkerW",
        "SHELLDLL_DefView",
        "SysListView32",
        "Shell_TrayWnd",
        "Shell_SecondaryTrayWnd",
    };

    /// <summary>The reason to pause, most specific first (manual beats locked beats full-screen beats battery).</summary>
    public static PauseReason Decide(PauseSignals signals, bool pauseOnBattery)
    {
        ArgumentNullException.ThrowIfNull(signals);
        if (signals.Manual)
        {
            return PauseReason.Manual;
        }

        if (signals.Locked)
        {
            return PauseReason.Locked;
        }

        if (signals.FullScreen)
        {
            return PauseReason.FullScreen;
        }

        return pauseOnBattery && signals.OnBattery ? PauseReason.Battery : PauseReason.None;
    }

    /// <summary>
    /// True when the foreground window hides the Display's monitor completely: it covers the monitor rectangle and is
    /// neither one of ours nor part of the desktop shell. A maximised window on that monitor counts too, because the
    /// library is not visible behind it either.
    /// </summary>
    public static bool CoversMonitor(PixelRect foreground, PixelRect monitor, string? windowClass, bool ownWindow)
    {
        if (ownWindow || monitor.IsEmpty || (windowClass is not null && ShellClasses.Contains(windowClass)))
        {
            return false;
        }

        // A few pixels of slack: maximised windows hang their invisible borders over the edges, some games leave a 1 px gap.
        return foreground.Covers(monitor, tolerance: 2);
    }
}
