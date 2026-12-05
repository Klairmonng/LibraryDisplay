using LibraryDisplay.Core.Infrastructure;
using LibraryDisplay.Game.Desktop.Native;

namespace LibraryDisplay.Game.Desktop;

/// <summary>
/// Gathers what the pause rules need (spec §6.2): is the session locked, does the foreground window cover the
/// Display's monitor, is the PC on battery. Cheap Win32 queries, called every 2 s on the main thread.
/// </summary>
public static unsafe class PauseSignalsReader
{
    public static PauseSignals Read(bool manual, PixelRect monitorPhysical) =>
        new(manual, IsLocked(), ForegroundCovers(monitorPhysical), OnBattery());

    /// <summary>Locked, screen saver or another user's session: the input desktop is not ours ("Default").</summary>
    public static bool IsLocked()
    {
        if (Shell32.SHQueryUserNotificationState(out var state) == 0 && state == Shell32.QUNS_NOT_PRESENT)
        {
            return true;
        }

        var desktop = User32.OpenInputDesktop(0, false, User32.DESKTOP_READOBJECTS);
        if (desktop == 0)
        {
            return true; // access denied while the Winlogon desktop is in front
        }

        try
        {
            var buffer = stackalloc char[64];
            return User32.GetUserObjectInformation(desktop, User32.UOI_NAME, buffer, 64 * sizeof(char), out _)
                && !string.Equals(new string(buffer).TrimEnd('\0'), "Default", StringComparison.OrdinalIgnoreCase);
        }
        finally
        {
            User32.CloseDesktop(desktop);
        }
    }

    public static bool ForegroundCovers(PixelRect monitorPhysical)
    {
        var hwnd = User32.GetForegroundWindow();
        if (hwnd == 0 || !User32.IsWindowVisible(hwnd) || User32.IsIconic(hwnd))
        {
            return false;
        }

        User32.GetWindowThreadProcessId(hwnd, out var pid);
        RECT rect;
        using (PhysicalPixels.Begin())
        {
            if (!User32.GetWindowRect(hwnd, out rect))
            {
                return false;
            }
        }

        return PauseRules.CoversMonitor(
            new PixelRect(rect.Left, rect.Top, rect.Right, rect.Bottom),
            monitorPhysical,
            User32.ClassNameOf(hwnd),
            ownWindow: pid == (uint)System.Environment.ProcessId);
    }

    public static bool OnBattery() => Kernel32.GetSystemPowerStatus(out var status) && status.ACLineStatus == 0;
}
