using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;

namespace LibraryDisplay.Core.Ipc;

/// <summary>
/// Per-user names for the Display ↔ Manager pipe and single-instance mutexes (spec §2.4):
/// suffix = first 12 hex characters of SHA-256(user SID), so names never reveal the SID.
/// </summary>
public static class PipeNames
{
    public const string Prefix = "LibraryDisplay.";

    public static string SuffixFor(string userSid)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(userSid);
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(userSid.Trim()));
        return Convert.ToHexStringLower(hash)[..12];
    }

    /// <summary>Name for <c>NamedPipeServerStream</c>/<c>NamedPipeClientStream</c> (without the <c>\\.\pipe\</c> part).</summary>
    public static string PipeName(string userSid) => Prefix + SuffixFor(userSid);

    public static string PipePath(string userSid) => @"\\.\pipe\" + PipeName(userSid);

    /// <summary>Per-user pipe name listened to by the running Manager (switches active section on tray/CLI requests).</summary>
    public static string ManagerPipeName(string userSid) => Prefix + "Manager." + SuffixFor(userSid);

    /// <summary>Session-local mutex that keeps one Manager window per user.</summary>
    public static string ManagerMutexName(string userSid) => @"Local\" + Prefix + "Manager." + SuffixFor(userSid);

    /// <summary>Session-local mutex that keeps one Display per user.</summary>
    public static string DisplayMutexName(string userSid) => @"Local\" + Prefix + "Display." + SuffixFor(userSid);

    [SupportedOSPlatform("windows")]
    public static string CurrentUserSid()
    {
        using var identity = WindowsIdentity.GetCurrent();
        return identity.User?.Value ?? throw new InvalidOperationException("The current Windows user has no SID.");
    }
}
