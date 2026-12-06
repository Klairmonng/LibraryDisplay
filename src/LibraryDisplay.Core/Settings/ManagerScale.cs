namespace LibraryDisplay.Core.Settings;

/// <summary>
/// Size of the Manager's text and controls, in percent. The app runs system-DPI-aware and Godot does not scale its
/// interface, so on a 200 % monitor the Manager was drawn at half size; automatic follows the Windows display scale.
/// </summary>
public static class ManagerScale
{
    public const int Min = 75;
    public const int Max = 300;
    public const int Step = 25;

    /// <summary>The DPI Windows calls 100 %.</summary>
    public const int BaseDpi = 96;

    /// <summary>The sizes offered in Settings besides automatic.</summary>
    public static IReadOnlyList<int> Choices { get; } = [.. Enumerable.Range(0, ((Max - Min) / Step) + 1).Select(i => Min + (i * Step))];

    /// <summary>The nearest offered size (hand-edited settings may hold any number).</summary>
    public static int Snap(int percent) => Math.Clamp((int)Math.Round(percent / (double)Step) * Step, Min, Max);

    /// <summary>The size to use: the chosen one, or the Windows scale of the main monitor (system DPI / 96).</summary>
    public static int Resolve(int? chosen, int systemDpi) =>
        Snap(chosen ?? (int)Math.Round(systemDpi * 100.0 / BaseDpi));
}
