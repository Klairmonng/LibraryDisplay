# ADR-001: Godot 4.7.2 (.NET) with the Compatibility renderer as the 3D runtime

**Status:** Accepted
**Date:** 2026-12-04
**Feature:** library-display
**Author:** 10x-Team (Architect + Staff Engineer)

## Context
The app needs a genuinely 3D, cozy-stylized scene: lit bookcases with soft shadows, ~100–2000 procedurally
built book meshes, mouse picking, a highlight outline, choreographed animations (pull out, turn, hinge open,
carousel glide, collapse travel), text with full Cyrillic on 3D surfaces, per-pixel window transparency, multi-monitor
placement, a tray icon, plus form-style UI for the Manager. Constraints from the user: C# or C++, Windows desktop,
low GPU use. The user's GPU (RTX 4060) is not a constraint; idle cost is.

## Decision
- Use **Godot 4.7.2, .NET build**, all app code in **C#**.
- Renderer: **Compatibility (OpenGL 3.3)** — lightest, and the renderer reported to make per-pixel window
  transparency reliable on Windows (Forward+/Mobile reported flaky).
- Install the **.NET 10 SDK** (current LTS). GodotSharp 4.7.2 targets `net8.0`; our Godot project and Core target
  `net8.0` and run on the installed .NET 10 runtime (roll-forward). .NET 8 is out of support (Nov 2026), so it is only
  installed if the M0 spike proves it necessary.
- Upgrade to **Godot 4.8 + `net10.0`** when 4.8 is stable (4.8 requires .NET 10); expected to be a small migration.
- Idle efficiency: `OS.low_processor_usage_mode = true`, `Engine.max_fps = 60`, rendering loop disabled when paused.
- Versions pinned in `global.json` (SDK) and the Godot project file; the Godot editor path is configured per machine.

## Alternatives Considered
| Alternative | Pros | Cons | Why Not |
|-------------|------|------|---------|
| C# + raylib (Raylib-cs) + Avalonia manager | Tiny (~30 MB), full control of the loop | Hand-written lighting/shadows/outline/animation/text-to-texture; second UI framework | ~2x effort to reach the same polish |
| C++ + Direct3D 11 + C# manager | Lowest overhead on paper | Same practical GPU use (tiny scene, render on demand); two languages; slow to build | Cost without benefit |
| Web wallpaper (three.js in Wallpaper Engine/Lively) | Wallpaper plumbing done for us | Chromium overhead, not C#/C++, awkward data/API story | Against user constraints |
| Godot Forward+ / Mobile renderer | Better lighting features | Transparency unreliable on Windows; heavier | Not needed for a stylized look |
| Unity | Mature 3D | Heavy runtime and editor, licensing churn | Overkill for a wallpaper app |

## Consequences
### Positive
- Lighting, shadows, materials, tweens, raycast picking, Cyrillic-capable text, multi-window, tray (`StatusIndicator`)
  and UI controls come built in; effort goes into the library experience.
- Room to grow (camera angles, a room) without a rewrite.
### Negative
- ~150 MB on disk, ~150–250 MB RAM for the Display process; Godot editor needed to work on scenes.
- Compatibility renderer limits (no SDFGI/volumetrics) — acceptable for the stylized look.
- `net8.0` target on a .NET 10 runtime until the 4.8 upgrade.
### Risks
- Re-parenting a Godot window under WorkerW (see ADR-003) → M0 spike A.
- Idle cost above budget → M0 spike C; kill/pivot criterion in the CTO decision file.

## Dependencies
- Depends on: user installing Godot 4.7.2 .NET + .NET 10 SDK.
- Constrains: all scene/UI code is Godot C#; Core must stay engine-free (ADR-002) so it is unaffected by engine upgrades.
