using System.Diagnostics;
using System.Text;

namespace LibraryDisplay.Game.Desktop;

/// <summary>
/// Puts the normal wallpaper back however the Display ends. A killed process (Ctrl+C in Godot's console launcher,
/// which runs Godot in a kill-on-close job object; debugger Stop; Stop-Process; a crash) runs no cleanup, and
/// Explorer keeps showing its last frame behind the icons. So when wallpaper mode starts, a hidden watcher process
/// is created through WMI — outside our job, so it survives us — that waits for this process to exit and then
/// re-applies the wallpaper. After a clean exit it simply repaints once more.
/// </summary>
public static class WallpaperWatchdog
{
    private static int s_started;

    /// <summary>Starts the watcher once per process, in the background. Returns at once.</summary>
    public static void Start(Action<string> log)
    {
        ArgumentNullException.ThrowIfNull(log);
        if (Interlocked.Exchange(ref s_started, 1) != 0)
        {
            return;
        }

        var pid = System.Environment.ProcessId;
        _ = Task.Run(() =>
        {
            try
            {
                using var launcher = Process.Start(new ProcessStartInfo("powershell.exe")
                {
                    ArgumentList = { "-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-EncodedCommand", Encode(LauncherScript(pid)) },
                    CreateNoWindow = true,
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                });
                if (launcher is null)
                {
                    log("could not start PowerShell");
                    return;
                }

                var output = launcher.StandardOutput.ReadToEnd().Trim();
                var errors = launcher.StandardError.ReadToEnd().Trim();
                launcher.WaitForExit(15000);
                log(output.StartsWith("watchdog ", StringComparison.Ordinal) ? output : $"failed: {output} {errors}".Trim());
            }
            catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or IOException)
            {
                log("failed: " + ex.Message);
            }
        });
    }

    /// <summary>Waits for <paramref name="pid"/>, then re-applies the current wallpaper (SPI_GET/SETDESKWALLPAPER).</summary>
    private static string WatcherScript(int pid) => $$"""
        try { Wait-Process -Id {{pid}} -ErrorAction Stop } catch { }
        Start-Sleep -Milliseconds 300
        Add-Type -Namespace LibraryDisplayWatchdog -Name Native -MemberDefinition '[DllImport("user32.dll", CharSet=CharSet.Unicode)] public static extern bool SystemParametersInfo(uint a, uint b, System.Text.StringBuilder c, uint d);'
        $path = New-Object System.Text.StringBuilder 1024
        [void][LibraryDisplayWatchdog.Native]::SystemParametersInfo(0x73, 1024, $path, 0)
        [void][LibraryDisplayWatchdog.Native]::SystemParametersInfo(0x14, 0, $path, 0)
        """;

    /// <summary>Creates the hidden watcher via WMI (Win32_Process.Create), so it is not part of our job object.</summary>
    private static string LauncherScript(int pid)
    {
        var command = "powershell.exe -NoProfile -NonInteractive -WindowStyle Hidden -ExecutionPolicy Bypass -EncodedCommand " + Encode(WatcherScript(pid));
        return $$"""
            $startup = New-CimInstance -ClassName Win32_ProcessStartup -ClientOnly -Property @{ ShowWindow = [uint16]0 }
            $r = Invoke-CimMethod -ClassName Win32_Process -MethodName Create -Arguments @{ CommandLine = '{{command}}'; ProcessStartupInformation = $startup }
            if ($r.ReturnValue -eq 0) { "watchdog pid $($r.ProcessId)" } else { "Win32_Process.Create returned $($r.ReturnValue)" }
            """;
    }

    private static string Encode(string script) => Convert.ToBase64String(Encoding.Unicode.GetBytes(script));
}
