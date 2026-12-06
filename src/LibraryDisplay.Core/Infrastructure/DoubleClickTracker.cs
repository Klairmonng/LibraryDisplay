namespace LibraryDisplay.Core.Infrastructure;

/// <summary>Detects a double-click from a sequence of click timestamps in milliseconds.</summary>
public sealed class DoubleClickTracker
{
    public const long DefaultThresholdMs = 500;

    private readonly long _thresholdMs;
    private long? _lastClickMs;

    public DoubleClickTracker(long thresholdMs = DefaultThresholdMs)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(thresholdMs);
        _thresholdMs = thresholdMs;
    }

    /// <summary>Returns true when this click completes a double-click; resets afterwards so triple-clicks do not re-fire.</summary>
    public bool RegisterClick(long nowMs)
    {
        if (_lastClickMs is { } previous && nowMs >= previous && nowMs - previous <= _thresholdMs)
        {
            _lastClickMs = null;
            return true;
        }

        _lastClickMs = nowMs;
        return false;
    }

    public void Reset() => _lastClickMs = null;
}
