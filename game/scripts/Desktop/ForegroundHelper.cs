using LibraryDisplay.Game.Desktop.Native;

namespace LibraryDisplay.Game.Desktop;

/// <summary>
/// Brings one of our windows to the foreground even when the desktop (Explorer) owns focus,
/// e.g. the search pop-up opened by a forwarded click (ADR-003).
/// </summary>
public static class ForegroundHelper
{
    private const byte VkMenu = 0x12;
    private const uint KeyEventFExtendedKey = 0x0001;
    private const uint KeyEventFKeyUp = 0x0002;

    /// <returns>The strategy that worked ("direct", "alt", "attach") or "failed".</returns>
    public static string Bring(nint window)
    {
        if (User32.SetForegroundWindow(window) && User32.GetForegroundWindow() == window)
        {
            return "direct";
        }

        // A synthetic Alt tap lifts the foreground lock for the calling process.
        User32.KeybdEvent(VkMenu, 0, KeyEventFExtendedKey, 0);
        User32.KeybdEvent(VkMenu, 0, KeyEventFExtendedKey | KeyEventFKeyUp, 0);
        if (User32.SetForegroundWindow(window) && User32.GetForegroundWindow() == window)
        {
            return "alt";
        }

        var foreground = User32.GetForegroundWindow();
        var foregroundThread = User32.GetWindowThreadProcessId(foreground, out _);
        var currentThread = Kernel32.GetCurrentThreadId();
        User32.AttachThreadInput(currentThread, foregroundThread, true);
        User32.BringWindowToTop(window);
        User32.SetForegroundWindow(window);
        User32.AttachThreadInput(currentThread, foregroundThread, false);
        return User32.GetForegroundWindow() == window ? "attach" : "failed";
    }
}
