using LibraryDisplay.Core.Ipc;
using LibraryDisplay.Game.Desktop.Native;

namespace LibraryDisplay.Game.Desktop;

/// <summary>
/// One Manager per user (spec §2.1): a named mutex; a second launch brings the existing window to the front and exits.
/// </summary>
public static class ManagerInstance
{
    public const string WindowTitle = "Library Display — Manager";

    private static Mutex? s_mutex;

    /// <summary>True when this process is the Manager (keeps the mutex until exit).</summary>
    public static bool TryAcquire()
    {
        var mutex = new Mutex(initiallyOwned: true, PipeNames.ManagerMutexName(PipeNames.CurrentUserSid()), out var created);
        if (!created)
        {
            mutex.Dispose();
            return false;
        }

        s_mutex = mutex;
        return true;
    }

    /// <summary>Brings the running Manager forward; false when its window was not found.</summary>
    public static bool FocusExisting()
    {
        var window = User32.FindWindow(null, WindowTitle);
        if (window == 0)
        {
            return false;
        }

        ForegroundHelper.Bring(window);
        return true;
    }

    public static void Release()
    {
        s_mutex?.ReleaseMutex();
        s_mutex?.Dispose();
        s_mutex = null;
    }
}
