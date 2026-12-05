using LibraryDisplay.Core.Settings;

namespace LibraryDisplay.Core.Infrastructure;

/// <summary>How the Display window is shown (spec §6.1).</summary>
public enum WindowPlacement
{
    /// <summary>A normal 1600×900 window (<c>--windowed</c>, development).</summary>
    Windowed,

    /// <summary>Borderless over the chosen monitor, on top of the desktop icons.</summary>
    Borderless,

    /// <summary>Embedded behind the desktop icons on the chosen monitor.</summary>
    Wallpaper,
}

public static class DisplayPlacement
{
    /// <summary><c>--windowed</c> wins, then <c>--wallpaper</c>, then the Settings mode.</summary>
    public static WindowPlacement Choose(AppArguments arguments, AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        ArgumentNullException.ThrowIfNull(settings);
        if (arguments.Windowed)
        {
            return WindowPlacement.Windowed;
        }

        return arguments.Wallpaper || settings.Mode == DisplayMode.Wallpaper ? WindowPlacement.Wallpaper : WindowPlacement.Borderless;
    }
}
