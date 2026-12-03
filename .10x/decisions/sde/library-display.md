# SDE — library-display: build log

## M0 — Toolchain + spikes (done 2026-12-04)

### Built
| Task | What | Where |
|------|------|-------|
| T0.1 | Solution, `global.json` (.NET 10 SDK + MTP runner), `Directory.Build.props` (strict for Core/tests), `.editorconfig`, `.gitattributes`; Core with `AppPaths` + 3 tests; Godot 4.7.2 project (Compatibility, low-processor, per-pixel transparency allowed, native sub-windows) referencing Core; assembly marked Windows-only | root, `src/`, `game/` |
| T0.2–T0.6 | Production-style Win32 interop + spike harness | `game/scripts/Desktop/*`, `game/scripts/Spikes/SpikeRunner.cs`, `game/scenes/spike.tscn`, `tools/spike/*.ps1` |

Desktop classes intended to evolve into M5 production code: `WallpaperHost`, `MouseForwarder`, `ForegroundHelper`,
`DesktopWallpaperReader`, `Native/Win32.cs`. `SpikeRunner` + `spike.tscn` are temporary (replaced in M2).

### Spike verdicts (all on the user's machine: Win10 19045, RTX 4060, DISPLAY2 at (1920,6))
| Spike | Result | Evidence |
|-------|--------|----------|
| D — SQLite in Godot | **Pass** | `sqlite=ok title="Под игото" version=3.53.4 journal=wal` (export check stays in T6.3) |
| A1 — embed as wallpaper | **Pass** | `embed=ok layout=TopLevelWorkerW`; scene rendered behind the taskbar on DISPLAY2 only; normal wallpaper restored on exit |
| A2 — input forwarding + pop-up | **Pass** | clicks 2, wheel 3, drag 300 px, 26 events forwarded; pop-up foreground strategy `direct`; Cyrillic typed and rendered ("Под игото") |
| B — see-through | **Pass with caveat** | wallpaper visible through a 60 % tint, 3D opaque; `IDesktopWallpaper` read both monitors (Stretch). **Caveat:** 2D CanvasLayer UI was invisible in the transparent window |
| C — idle cost | **Pass** | embedded idle: CPU 0.00 %, GPU 0.00 %, 185 MB; window idle: CPU 0.00 %, GPU 0.00 %, 198 MB. Sanity check under continuous animation: GPU 15.8 %, CPU 8.4 % (counters valid) |

### Deviations from plan
- Target framework **net10.0** instead of net8.0 → ADR-005.
- Test runner: Microsoft Testing Platform (the .NET 10 SDK refuses VSTest-mode `dotnet test` with xunit.v3);
  `xunit.runner.visualstudio` / `Microsoft.NET.Test.Sdk` removed. Run tests with `dotnet test --solution LibraryDisplay.sln`.
- `Microsoft.Data.Sqlite` 11.0.0 (latest; supports net10.0) added to Core already (planned for T1.2).

### Findings to carry forward
1. **See-through + 2D UI (T5.4):** CanvasLayer content did not appear with a transparent window. Plan: in-scene UI
   (genre signs, inspect buttons, summary page) as 3D (`Label3D`/meshes/SubViewport textures), and investigate the
   canvas blend/premultiplied-alpha path for any remaining 2D overlay.
2. **Pop-up shows a taskbar button (T5.6):** make it a tool window (`WS_EX_TOOLWINDOW`) or Godot popup flags.
3. **Animation cost:** uncapped spinning used ~16 % GPU; production caps `max_fps = 60` while animating (spec §6.2).
4. **Dev runtime:** Godot editor/CLI runs use .NET 11 (host roll-forward); exports bundle .NET 10 (ADR-005).
5. Dragging on the desktop also draws Explorer's selection rectangle (expected; documented in ADR-003).

### Tech debt
- `SpikeRunner` contains throwaway UI and arg parsing → delete when `Bootstrap` lands (T2.1).
- `WallpaperHost` uses a static field for the EnumWindows callback (main-thread only) → acceptable; document or replace with GCHandle in T5.1.
- `MouseForwarder.CapturedCount` is incremented on the hook thread without synchronisation (diagnostic only).

### How to run (for the next session)
```
dotnet test --solution LibraryDisplay.sln
dotnet build game/LibraryDisplay.csproj
<Godot console exe> --headless --path game --import
<Godot console exe> --path game -- --spike=wallpaper|window|seethrough|sqlite --seconds=30
```
Godot exe on this machine: `%LOCALAPPDATA%\Microsoft\WinGet\Packages\GodotEngine.GodotEngine.Mono_Microsoft.Winget.Source_8wekyb3d8bbwe\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64_console.exe`
