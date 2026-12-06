using System.Diagnostics;
using Godot;
using Microsoft.Extensions.Logging;

namespace LibraryDisplay.Game.App;

/// <summary>
/// Logs where the Display's memory goes, to check it against the budget (spec §6.2: working set &lt; 300 MB) and to
/// see which part grew: Godot's own allocations (counted in debug builds only), textures and buffers (video memory:
/// measured, they barely add to the working set) or the .NET heap.
/// </summary>
public static class MemoryReport
{
    private const double BytesPerMb = 1024 * 1024;

    public static void Log(ILogger log)
    {
        using var process = Process.GetCurrentProcess();
        var godotStatic = OS.IsDebugBuild() ? $"{Performance.GetMonitor(Performance.Monitor.MemoryStatic) / BytesPerMb:0} MB" : "not counted in release builds";
        log.LogInformation(
            "Memory after the scene build: working set {WorkingSet:0} MB, commit {Commit:0} MB; Godot static {Static}, textures {Textures:0} MB, buffers {Buffers:0} MB; .NET heap {Heap:0} MB; {Objects} objects",
            process.WorkingSet64 / BytesPerMb,
            process.PrivateMemorySize64 / BytesPerMb,
            godotStatic,
            Performance.GetMonitor(Performance.Monitor.RenderTextureMemUsed) / BytesPerMb,
            Performance.GetMonitor(Performance.Monitor.RenderBufferMemUsed) / BytesPerMb,
            GC.GetTotalMemory(false) / BytesPerMb,
            Performance.GetMonitor(Performance.Monitor.ObjectCount));
    }
}
