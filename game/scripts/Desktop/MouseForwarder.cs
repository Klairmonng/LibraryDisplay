using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using LibraryDisplay.Game.Desktop.Native;

namespace LibraryDisplay.Game.Desktop;

public enum ForwardedMouseKind
{
    Move,
    LeftDown,
    LeftUp,
    RightDown,
    RightUp,
    MiddleDown,
    MiddleUp,
    Wheel,
}

/// <summary>A mouse event captured over the desktop, in physical pixels local to the wallpaper monitor.</summary>
public readonly record struct ForwardedMouseEvent(ForwardedMouseKind Kind, int X, int Y, int WheelDelta);

/// <summary>
/// Low-level mouse hook (ADR-003). While the cursor is over the desktop shell on our monitor, events are
/// queued for the Godot main thread. The callback never swallows input and does nothing slow.
/// </summary>
public sealed unsafe class MouseForwarder : IDisposable
{
    private static MouseForwarder? s_active;

    private readonly ConcurrentQueue<ForwardedMouseEvent> _queue = new();
    private readonly ManualResetEventSlim _started = new();
    private RECT _monitor;
    private nint _ownWindow;
    private Thread? _thread;
    private uint _threadId;
    private nint _hook;

    public int CapturedCount { get; private set; }
    public string LastError { get; private set; } = string.Empty;

    /// <summary>Starts the hook thread. <paramref name="ownWindow"/> is excluded (it receives input itself).</summary>
    public bool Start(RECT monitorScreenRect, nint ownWindow)
    {
        if (_thread is not null)
        {
            return true;
        }

        _monitor = monitorScreenRect;
        _ownWindow = ownWindow;
        s_active = this;
        _thread = new Thread(HookThread) { IsBackground = true, Name = "MouseForwarder" };
        _thread.Start();
        _started.Wait(TimeSpan.FromSeconds(3));
        return _hook != 0;
    }

    public void UpdateMonitor(RECT monitorScreenRect) => _monitor = monitorScreenRect;

    public bool TryDequeue(out ForwardedMouseEvent mouseEvent) => _queue.TryDequeue(out mouseEvent);

    public void Stop()
    {
        if (_thread is null)
        {
            return;
        }

        User32.PostThreadMessage(_threadId, User32.WM_QUIT, 0, 0);
        _thread.Join(TimeSpan.FromSeconds(2));
        _thread = null;
        if (ReferenceEquals(s_active, this))
        {
            s_active = null;
        }
    }

    public void Dispose()
    {
        Stop();
        _started.Dispose();
    }

    private void HookThread()
    {
        _threadId = Kernel32.GetCurrentThreadId();
        User32.SetThreadDpiAwarenessContext(User32.DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2); // hook points are physical
        _hook = User32.SetWindowsHookEx(User32.WH_MOUSE_LL, &HookProc, Kernel32.GetModuleHandle(null), 0);
        if (_hook == 0)
        {
            LastError = $"SetWindowsHookEx failed (error {Marshal.GetLastPInvokeError()})";
        }

        _started.Set();
        if (_hook == 0)
        {
            return;
        }

        while (User32.GetMessage(out _, 0, 0, 0) > 0)
        {
            // A low-level hook only needs the thread to pump messages.
        }

        User32.UnhookWindowsHookEx(_hook);
        _hook = 0;
    }

    [UnmanagedCallersOnly]
    private static nint HookProc(int code, nint wParam, nint lParam)
    {
        try
        {
            if (code >= 0 && s_active is { } self)
            {
                self.OnMouse((uint)wParam, *(MSLLHOOKSTRUCT*)lParam);
            }
        }
        catch
        {
            // Never let an exception escape into the OS hook chain.
        }

        return User32.CallNextHookEx(0, code, wParam, lParam);
    }

    private void OnMouse(uint message, MSLLHOOKSTRUCT info)
    {
        if (!_monitor.Contains(info.Pt))
        {
            return;
        }

        ForwardedMouseKind kind;
        switch (message)
        {
            case User32.WM_MOUSEMOVE: kind = ForwardedMouseKind.Move; break;
            case User32.WM_LBUTTONDOWN: kind = ForwardedMouseKind.LeftDown; break;
            case User32.WM_LBUTTONUP: kind = ForwardedMouseKind.LeftUp; break;
            case User32.WM_RBUTTONDOWN: kind = ForwardedMouseKind.RightDown; break;
            case User32.WM_RBUTTONUP: kind = ForwardedMouseKind.RightUp; break;
            case User32.WM_MBUTTONDOWN: kind = ForwardedMouseKind.MiddleDown; break;
            case User32.WM_MBUTTONUP: kind = ForwardedMouseKind.MiddleUp; break;
            case User32.WM_MOUSEWHEEL: kind = ForwardedMouseKind.Wheel; break;
            default: return;
        }

        if (!IsDesktopShellAt(info.Pt))
        {
            return;
        }

        var wheel = kind == ForwardedMouseKind.Wheel ? (short)(info.MouseData >> 16) : 0;
        _queue.Enqueue(new ForwardedMouseEvent(kind, info.Pt.X - _monitor.Left, info.Pt.Y - _monitor.Top, wheel));
        CapturedCount++;
    }

    private bool IsDesktopShellAt(POINT point)
    {
        var hwnd = User32.WindowFromPoint(point);
        for (var depth = 0; hwnd != 0 && depth < 4; depth++)
        {
            if (hwnd == _ownWindow)
            {
                return false; // our window gets real input itself
            }

            var cls = User32.ClassNameOf(hwnd);
            if (cls is "SysListView32" or "SHELLDLL_DefView" or "WorkerW" or "Progman")
            {
                return true;
            }

            hwnd = User32.GetParent(hwnd);
        }

        return false;
    }
}
