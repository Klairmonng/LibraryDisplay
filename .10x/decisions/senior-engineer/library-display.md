# Senior Engineer — library-display (v1): implementation approach

**Date:** 2026-12-04 · **Phase:** 3 (Planning) · Task IDs refer to `decisions/engineering-manager/library-display.md`.

## Tricky parts and how to do them

**T0.1 scaffold.** `global.json` pins the .NET 10 SDK with `rollForward: latestFeature`. Core/Tests target `net8.0`
(GodotSharp 4.7.2's target). The Godot project uses `Godot.NET.Sdk/4.7.2` with a `ProjectReference` to Core. Godot's C#
build is run headless: `godot --headless --path game --build-solutions --quit`.

**T0.2 / T6.3 SQLite in Godot.** `Microsoft.Data.Sqlite` pulls `SQLitePCLRaw.bundle_e_sqlite3` (native `e_sqlite3.dll`
under `runtimes/win-x64/native`). If the editor run cannot resolve it, set `<RuntimeIdentifier>win-x64</RuntimeIdentifier>`
in the Godot csproj; the export publishes for win-x64 and must ship the DLL (checked in T6.3).

**T0.3 / T5.1 embedding.** Get the HWND with `DisplayServer.WindowGetNativeHandle(HandleType.WindowHandle)` after the first
frame. Make the window borderless at the monitor size first, then `SetParent` into the WorkerW and `SetWindowPos` with the
monitor rect mapped through `MapWindowPoints(HWND_DESKTOP, parent)`. **After embedding, never call Godot window-position
APIs** (Godot would fight the parent); all later moves go through `WallpaperHost`. Restore (un-parent) on exit so the
desktop repaints its normal wallpaper.

**T0.4 / T5.2 forwarding.** The hook thread runs `SetWindowsHookEx(WH_MOUSE_LL)` and a `GetMessage` loop. The callback:
check `WindowFromPoint` class chain (`SysListView32`/`SHELLDLL_DefView`/`WorkerW`/`Progman`) and monitor bounds, enqueue
`(type, screenPoint, button, wheelDelta, timestamp)`, `CallNextHookEx`, return — nothing else. The main thread converts
to local pixels and injects `InputEventMouseMotion` (with `Relative`), `InputEventMouseButton` (incl. wheel buttons).
`SceneInput` uses **event positions only**, never `Viewport.GetMousePosition()`, so injected and real input behave the same.

**T2.3/T2.4 book meshes.** `SurfaceTool` per part with separate material slots: spine (baked spine texture), back,
page block (paper texture), and the **front cover as its own `MeshInstance3D` under a hinge `Node3D`** placed on the
spine edge, so opening = rotating the hinge on Y. Hardcover: boards 3 mm, overhang 3 mm, spine approximated by a
6-segment arc. Kindle: rounded slab + screen quad (`screen` material switches cover ↔ summary texture). Audiobook: two
thin boxes hinged like a CD case. Cache meshes by (format, rounded size).

**T2.5 spine baking.** One reusable `SubViewport` (spine-sized, transparent off) with a rotated `Label`; fit text with
`Font.GetStringSize` (shrink to a 10 px floor, then ellipsis). Wait one frame (`RenderingServer.FramePostDraw`), copy
`GetTexture().GetImage()`, save PNG to `spines\{bookId}-{hash}.png` (hash of title/author/colour/format/direction).
Bake missing spines a few per frame at startup so start-up stays responsive. Set `Label.Language` to the book's language.

**T3.1 outline.** Inverted-hull `next_pass` material (vertex push along normal, `cull_front`, unshaded accent colour),
enabled only on the hovered/selected book — cheap and renderer-agnostic.

**T3.2 pull-out choreography (Tweens, ~0.9 s).** (1) tilt −12° around a pivot at the bottom-back edge, 0.25 s, sine-out;
(2) slide +Z out of the shelf while un-tilting, 0.3 s; (3) move to the inspection anchor (in front of the centred case,
~0.45 m from the camera) while rotating +90° Y so the front cover faces the camera, 0.35 s, cubic-out. Neighbouring books
do not move. Put back = reverse with 0.7 s total.

**T3.6 / T1.7 collapse travel.** Keep the maths in Core: `TravelPlanner.Plan(currentUnit, targetUnit, unitWidths)` returns a
plan (kind = glide/collapse, duration) and `Sample(t) → (cameraX, unitScaleX[])`; unit x-positions are prefix sums of
scaled widths. Godot's `TravelDirector` tweens one float `t` 0→1 and applies each sample. This makes the animation
deterministic and unit-testable; the scene only renders it.

**T3.4 summary page.** `PageRenderer` renders title/author/format/summary into a texture via a SubViewport with
`Label`s (plain text; PT Serif), only when a book is opened; texture freed on close.

**T4.4 image import.** Download with size cap (stream, abort > 10 MB), check `Content-Type` image/*, decode with Godot
`Image.Load*FromBuffer` by magic bytes (JPEG/PNG/WebP), reject > 4000 px, resize to ≤ 1200 px tall, save JPEG, downscale
a copy to 64×96 and pass its RGBA bytes to `SpineColorExtractor`.

**T5.4 see-through.** Window mode: `display/window/per_pixel_transparency/allowed`, window `transparent`,
`rendering/viewport/transparent_background`, background = full-screen quad with mood colour × opacity. Wallpaper mode:
`IDesktopWallpaper` COM (`GetWallpaper(monitorId)`, `GetPosition`) → load image → background quad textured with
fill/fit/stretch/centre UVs under the tint.

**T5.5 pausing.** Pause = `RenderingServer.RenderLoopEnabled = false` + `GetTree().Paused = true` (tweens set to pause
mode); resume reverses. Checks every 2 s on a timer that keeps running while paused (process mode Always).

## Code review checklist (applies to every task)
- Rules live in Core with tests; Godot code is an adapter.
- No interop outside `Desktop/`; every Win32 failure logged with the error code.
- No blocking calls on the main thread (HTTP, DB, decode) — thread pool + `CallDeferred`.
- External text rendered as plain text; SQL parameterised; no secrets in logs.
- Cyrillic test case present for anything touching text.
