using Godot;
using LibraryDisplay.Core.Infrastructure;

namespace LibraryDisplay.Game.Desktop;

/// <summary>Starts other instances of this app (the Manager) and builds the start-with-Windows command.</summary>
public static class AppLauncher
{
    /// <summary>The Godot project folder when running from the editor build (not an exported exe), else null.</summary>
    public static string? ProjectPath => OS.HasFeature("template") ? null : ProjectSettings.GlobalizePath("res://");

    /// <summary>Starts the Manager (a running one is focused by the new process, which then quits). Returns the PID or −1.</summary>
    public static int StartManager(AppArguments current, ManagerSection? section = null)
    {
        ArgumentNullException.ThrowIfNull(current);
        var args = new List<string>();
        if (ProjectPath is { } project)
        {
            args.Add("--path");
            args.Add(project.TrimEnd('/', '\\'));
        }

        args.Add("--");
        args.AddRange(current.ManagerArguments(section));
        return OS.CreateProcess(OS.GetExecutablePath(), [.. args]);
    }

    /// <summary>What Windows runs at sign-in to start the Display.</summary>
    public static string StartupCommand() =>
        StartupRegistration.Command(OS.GetExecutablePath().Replace('/', '\\'), ProjectPath?.Replace('/', '\\'));
}
