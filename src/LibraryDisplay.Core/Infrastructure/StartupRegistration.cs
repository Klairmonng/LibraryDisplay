using System.Runtime.Versioning;
using Microsoft.Win32;

namespace LibraryDisplay.Core.Infrastructure;

/// <summary>The per-user Run key (<c>HKCU\…\CurrentVersion\Run</c>), behind an interface so the rules are testable.</summary>
public interface IRunKey
{
    string? Read(string name);

    void Write(string name, string command);

    void Remove(string name);
}

public enum StartupChange
{
    None,
    Added,
    Updated,
    Removed,
}

/// <summary>"Start with Windows" (spec §6.3): keeps the Run value in step with the setting and the current exe path.</summary>
public static class StartupRegistration
{
    public const string ValueName = "LibraryDisplay";
    public const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";

    /// <summary>
    /// The command Windows runs at sign-in: the exe, plus <c>--path</c> to the Godot project when not running an
    /// exported build. Starts the Display (no options).
    /// </summary>
    public static string Command(string executablePath, string? projectPath = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(executablePath);
        var command = Quote(executablePath);
        return string.IsNullOrWhiteSpace(projectPath) ? command : $"{command} --path {Quote(projectPath)}";
    }

    /// <summary>Adds, updates (exe moved) or removes the Run value so it matches <paramref name="enabled"/>.</summary>
    public static StartupChange Sync(IRunKey key, bool enabled, string command)
    {
        ArgumentNullException.ThrowIfNull(key);
        ArgumentException.ThrowIfNullOrWhiteSpace(command);
        var current = key.Read(ValueName);
        if (!enabled)
        {
            if (current is null)
            {
                return StartupChange.None;
            }

            key.Remove(ValueName);
            return StartupChange.Removed;
        }

        if (string.Equals(current, command, StringComparison.OrdinalIgnoreCase))
        {
            return StartupChange.None;
        }

        key.Write(ValueName, command);
        return current is null ? StartupChange.Added : StartupChange.Updated;
    }

    /// <summary>Quotes a path for a Windows command line; a trailing backslash would escape the closing quote, so it is dropped.</summary>
    private static string Quote(string path) => "\"" + path.Trim().TrimEnd('\\', '/') + "\"";
}

/// <summary>The real Run key of the current user.</summary>
[SupportedOSPlatform("windows")]
public sealed class RegistryRunKey : IRunKey
{
    public string? Read(string name)
    {
        using var key = Registry.CurrentUser.OpenSubKey(StartupRegistration.RunKeyPath);
        return key?.GetValue(name) as string;
    }

    public void Write(string name, string command)
    {
        using var key = Registry.CurrentUser.CreateSubKey(StartupRegistration.RunKeyPath);
        key.SetValue(name, command, RegistryValueKind.String);
    }

    public void Remove(string name)
    {
        using var key = Registry.CurrentUser.OpenSubKey(StartupRegistration.RunKeyPath, writable: true);
        key?.DeleteValue(name, throwOnMissingValue: false);
    }
}
