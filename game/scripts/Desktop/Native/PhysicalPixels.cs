namespace LibraryDisplay.Game.Desktop.Native;

/// <summary>
/// Switches the calling thread to per-monitor DPI awareness until disposed. Godot runs system-DPI-aware, so with
/// monitors at different scales (e.g. 4K at 200 % beside 1080p at 100 %) Windows reports other monitors scaled;
/// embedding into Explorer's WorkerW and the low-level mouse hook need real (physical) pixels.
/// </summary>
internal readonly struct PhysicalPixels : IDisposable
{
    private readonly nint _previous;

    private PhysicalPixels(nint previous) => _previous = previous;

    public static PhysicalPixels Begin() => new(User32.SetThreadDpiAwarenessContext(User32.DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2));

    public void Dispose()
    {
        if (_previous != 0)
        {
            User32.SetThreadDpiAwarenessContext(_previous);
        }
    }
}
