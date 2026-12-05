using LibraryDisplay.Game.Desktop.Native;

namespace LibraryDisplay.Game.Desktop;

/// <summary>Which shell window layout was found when embedding (ADR-003).</summary>
public enum ShellLayout
{
    None,
    /// <summary>Windows 10 / Windows 11 before 24H2: a top-level WorkerW behind the icon host.</summary>
    TopLevelWorkerW,
    /// <summary>Windows 11 24H2+: the WorkerW is a child of Progman.</summary>
    ProgmanChildWorkerW,
}

/// <summary>
/// Embeds a window behind the desktop icons ("wallpaper mode") and restores it again.
/// Win32 interop only; callers decide the monitor rectangle.
/// </summary>
public sealed unsafe class WallpaperHost
{
    private const uint SpawnWorkerWMessage = 0x052C;

    // EnumWindows / EnumChildWindows callback state. Embedding is a rare, main-thread-only operation.
    private static nint s_foundWorkerW;
    private static List<nint>? s_children;

    private nint _window;
    private nint _originalStyle;

    public nint Parent { get; private set; }
    public ShellLayout Layout { get; private set; }
    public bool IsEmbedded => _window != 0 && Parent != 0;

    /// <summary>Embeds <paramref name="window"/> behind the icons, covering <paramref name="monitorScreenRect"/> (physical pixels).</summary>
    public bool TryEmbed(nint window, RECT monitorScreenRect, out string error)
    {
        using var physical = PhysicalPixels.Begin();
        error = string.Empty;
        var progman = User32.FindWindow("Progman", null);
        if (progman == 0)
        {
            error = "Progman window not found";
            return false;
        }

        // Ask Explorer to create the WorkerW that sits behind the desktop icons.
        User32.SendMessageTimeout(progman, SpawnWorkerWMessage, 0xD, 0x1, User32.SMTO_NORMAL, 1000, out _);
        User32.SendMessageTimeout(progman, SpawnWorkerWMessage, 0, 0, User32.SMTO_NORMAL, 1000, out _);

        var (workerW, layout) = FindWorkerW(progman);
        if (workerW == 0)
        {
            error = "WorkerW behind the desktop icons not found";
            return false;
        }

        _window = window;
        _originalStyle = User32.GetWindowLongPtr(window, User32.GWL_STYLE);
        var childStyle = (nint)(((long)_originalStyle & ~User32.WS_POPUP) | User32.WS_CHILD);
        User32.SetWindowLongPtr(window, User32.GWL_STYLE, childStyle);

        if (User32.SetParent(window, workerW) == 0)
        {
            error = $"SetParent failed (error {System.Runtime.InteropServices.Marshal.GetLastPInvokeError()})";
            User32.SetWindowLongPtr(window, User32.GWL_STYLE, _originalStyle);
            _window = 0;
            return false;
        }

        Parent = workerW;
        Layout = layout;
        return Reposition(monitorScreenRect, out error);
    }

    /// <summary>Moves the embedded window to a monitor rectangle given in screen coordinates.</summary>
    public bool Reposition(RECT monitorScreenRect, out string error)
    {
        using var physical = PhysicalPixels.Begin();
        error = string.Empty;
        if (!IsEmbedded)
        {
            error = "not embedded";
            return false;
        }

        var local = monitorScreenRect;
        User32.MapWindowPoints(0, Parent, ref local, 2);
        var ok = User32.SetWindowPos(_window, 0, local.Left, local.Top, local.Width, local.Height,
            User32.SWP_NOZORDER | User32.SWP_NOACTIVATE | User32.SWP_FRAMECHANGED | User32.SWP_SHOWWINDOW);
        if (!ok)
        {
            error = $"SetWindowPos failed (error {System.Runtime.InteropServices.Marshal.GetLastPInvokeError()})";
        }

        return ok;
    }

    /// <summary>
    /// Other apps' visible windows in the same desktop layer over <paramref name="monitorScreenRect"/> (physical
    /// pixels), e.g. Wallpaper Engine. Their layered/DirectComposition windows are composed above ours whatever the
    /// z-order, so the library would flash and vanish behind them.
    /// </summary>
    public IReadOnlyList<(string Class, uint ProcessId)> FindCompetitors(RECT monitorScreenRect)
    {
        if (!IsEmbedded)
        {
            return [];
        }

        using var physical = PhysicalPixels.Begin();
        User32.GetWindowThreadProcessId(_window, out var ownProcess);
        s_children = [];
        try
        {
            User32.EnumChildWindows(Parent, &EnumChild, 0);
            var found = new List<(string, uint)>();
            foreach (var child in s_children)
            {
                if (child == _window || User32.GetParent(child) != Parent || !User32.IsWindowVisible(child)
                    || !User32.GetWindowRect(child, out var r))
                {
                    continue;
                }

                User32.GetWindowThreadProcessId(child, out var process);
                var overlaps = r.Left < monitorScreenRect.Right && monitorScreenRect.Left < r.Right
                    && r.Top < monitorScreenRect.Bottom && monitorScreenRect.Top < r.Bottom;
                if (process != ownProcess && overlaps)
                {
                    found.Add((User32.ClassNameOf(child), process));
                }
            }

            return found;
        }
        finally
        {
            s_children = null;
        }
    }

    /// <summary>Un-parents the window and asks Windows to repaint the normal wallpaper.</summary>
    public void Restore()
    {
        if (!IsEmbedded)
        {
            return;
        }

        if (User32.IsWindow(_window))
        {
            User32.SetParent(_window, 0);
            User32.SetWindowLongPtr(_window, User32.GWL_STYLE, _originalStyle);
        }

        Parent = 0;
        _window = 0;
        RefreshDesktopWallpaper();
    }

    /// <summary>Re-applies the current wallpaper so no stale frame stays behind the icons.</summary>
    public static void RefreshDesktopWallpaper()
    {
        var buffer = stackalloc char[1024];
        if (User32.SystemParametersInfo(User32.SPI_GETDESKWALLPAPER, 1024, buffer, 0))
        {
            User32.SystemParametersInfo(User32.SPI_SETDESKWALLPAPER, 0, buffer, 0);
        }
    }

    private static (nint WorkerW, ShellLayout Layout) FindWorkerW(nint progman)
    {
        // Windows 11 24H2+ layout: WorkerW is a child of Progman.
        var child = User32.FindWindowEx(progman, 0, "WorkerW", null);
        if (child != 0)
        {
            return (child, ShellLayout.ProgmanChildWorkerW);
        }

        // Classic layout: the WorkerW that follows the top-level window hosting SHELLDLL_DefView.
        s_foundWorkerW = 0;
        User32.EnumWindows(&EnumTopLevel, 0);
        return s_foundWorkerW != 0 ? (s_foundWorkerW, ShellLayout.TopLevelWorkerW) : (0, ShellLayout.None);
    }

    [System.Runtime.InteropServices.UnmanagedCallersOnly]
    private static int EnumChild(nint child, nint lParam)
    {
        s_children?.Add(child);
        return 1;
    }

    [System.Runtime.InteropServices.UnmanagedCallersOnly]
    private static int EnumTopLevel(nint topLevel, nint lParam)
    {
        if (User32.FindWindowEx(topLevel, 0, "SHELLDLL_DefView", null) != 0)
        {
            s_foundWorkerW = User32.FindWindowEx(0, topLevel, "WorkerW", null);
        }

        return 1; // continue enumeration
    }
}
