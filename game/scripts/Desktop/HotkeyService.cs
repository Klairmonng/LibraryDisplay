using System.Runtime.InteropServices;
using LibraryDisplay.Core.Infrastructure;
using LibraryDisplay.Game.Desktop.Native;

namespace LibraryDisplay.Game.Desktop;

/// <summary>
/// System-wide "find a book" shortcut (spec §3.8, T5.6): RegisterHotKey on a small message thread, so it works
/// whatever has the focus, including the desktop in wallpaper mode. Presses are counted for the main thread.
/// </summary>
public sealed class HotkeyService : IDisposable
{
    private const int HotkeyId = 0x4C44; // "LD"

    private Thread? _thread;
    private uint _threadId;
    private int _pressed;

    public Hotkey? Current { get; private set; }

    /// <summary>Registers <paramref name="hotkey"/>, replacing any earlier one. False (with a reason) if Windows refuses it.</summary>
    public bool Register(Hotkey hotkey, out string error)
    {
        ArgumentNullException.ThrowIfNull(hotkey);
        Unregister();
        error = string.Empty;
        var started = new ManualResetEventSlim();
        var ok = false;
        var failure = string.Empty;
        _thread = new Thread(() =>
        {
            _threadId = Kernel32.GetCurrentThreadId();
            ok = User32.RegisterHotKey(0, HotkeyId, (uint)hotkey.Modifiers | User32.MOD_NOREPEAT, (uint)hotkey.VirtualKey);
            if (!ok)
            {
                var code = Marshal.GetLastPInvokeError();
                failure = code == 1409 ? "already used by another program" : $"error {code}";
            }

            started.Set();
            if (!ok)
            {
                return;
            }

            while (User32.GetMessage(out var msg, 0, 0, 0) > 0)
            {
                if (msg.Message == User32.WM_HOTKEY && (int)msg.WParam == HotkeyId)
                {
                    Interlocked.Increment(ref _pressed);
                }
            }

            User32.UnregisterHotKey(0, HotkeyId);
        })
        { IsBackground = true, Name = "HotkeyService" };
        _thread.Start();
        started.Wait(TimeSpan.FromSeconds(3));
        started.Dispose();
        if (!ok)
        {
            _thread = null;
            error = failure;
            return false;
        }

        Current = hotkey;
        return true;
    }

    /// <summary>True once per press since the last call (main thread polls).</summary>
    public bool TakePress() => Interlocked.Exchange(ref _pressed, 0) > 0;

    public void Unregister()
    {
        if (_thread is null)
        {
            return;
        }

        User32.PostThreadMessage(_threadId, User32.WM_QUIT, 0, 0);
        _thread.Join(TimeSpan.FromSeconds(2));
        _thread = null;
        Current = null;
    }

    public void Dispose() => Unregister();
}
