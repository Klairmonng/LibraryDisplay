using LibraryDisplay.Core.Infrastructure;
using LibraryDisplay.Core.Settings;
using Microsoft.Extensions.Logging;

namespace LibraryDisplay.Game.Desktop;

/// <summary>Keeps "Start with Windows" (HKCU Run) in step with Settings; run by the Display at start and by both processes on a settings change.</summary>
public static class StartupSync
{
    /// <param name="skip">True for the sample library or a custom data folder: those runs never touch the registry.</param>
    public static void Apply(AppSettings settings, bool skip, ILogger log)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(log);
        if (skip)
        {
            return;
        }

        try
        {
            var command = AppLauncher.StartupCommand();
            var change = StartupRegistration.Sync(new RegistryRunKey(), settings.StartWithWindows, command);
            if (change != StartupChange.None)
            {
                log.LogInformation("Start with Windows: {Change} ({Command})", change, change == StartupChange.Removed ? "-" : command);
            }
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or System.Security.SecurityException)
        {
            log.LogWarning(ex, "Start with Windows could not be updated");
        }
    }
}
