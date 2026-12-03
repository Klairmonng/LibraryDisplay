# ADR-003: Wallpaper embedding via WorkerW, low-level mouse hook forwarding, drawn see-through, native search pop-up

**Status:** Accepted (pending M0 spike A/B confirmation)
**Date:** 2026-12-04
**Feature:** library-display
**Author:** 10x-Team (Architect + Staff Engineer)

## Context
The user wants Wallpaper-Engine-like behaviour on monitor 2 (`\\.\DISPLAY2` at (1920, 6), Windows 10 19045):
behind the desktop icons, still clickable/draggable/scrollable, with an optional see-through background, and a
search box that needs typing even though a wallpaper cannot receive keyboard focus.

## Decision
1. **Embedding:** send `0x052C` to `Progman`; find the WorkerW behind the icons (Windows 10 layout: the WorkerW
   after the top-level window that hosts `SHELLDLL_DefView`; Windows 11 24H2+ layout: the WorkerW child of
   `Progman`); `SetParent` the Godot window (handle from `DisplayServer.WindowGetNativeHandle`) into it; position
   it at the monitor rectangle mapped into the parent's client coordinates. 24H2 support is best-effort (cannot be
   verified on the user's machine).
2. **Input:** a `WH_MOUSE_LL` hook on a dedicated thread with its own message loop. When the window under the
   cursor belongs to the desktop shell and the cursor is on our monitor, events are queued (callback does nothing
   else, always `CallNextHookEx`) and injected on the Godot main thread with `Input.ParseInputEvent` in local
   coordinates. No keyboard forwarding.
3. **Window mode** = borderless window filling the monitor; automatic fallback when embedding fails.
4. **See-through:** window mode uses real per-pixel transparency (Compatibility renderer, transparent window +
   transparent viewport background). Wallpaper mode **draws the user's Windows wallpaper itself** (path + position
   mode via `IDesktopWallpaper`) under the mood tint.
5. **Search pop-up:** a separate native top-level Godot `Window` (`embed_subwindows = false`) owned by the Display
   process, plus a global hotkey (`RegisterHotKey`, default Ctrl+Alt+F). Fallback: Manager `--search` mode.
6. **Pause detection:** `SHQueryUserNotificationState` + foreground-window-covers-monitor check every 2 s; session
   lock via `Microsoft.Win32.SystemEvents.SessionSwitch`.

## Alternatives Considered
| Alternative | Pros | Cons | Why Not |
|-------------|------|------|---------|
| Raw Input (`RIDEV_INPUTSINK`) instead of the LL hook | No hook; cannot be timed out by Windows | Relative motion only; needs a target window; button state bookkeeping | LL hook is simpler for absolute position + buttons; revisit if hook timeouts appear |
| Layered child window for true see-through in wallpaper mode | "Real" transparency | Child layered windows + GL swapchain are fragile; nothing is behind a wallpaper anyway | Drawing the wallpaper is robust and cheap |
| Window mode only (no embedding) | Simple; full keyboard | Not what the user asked ("like Wallpaper Engine") | Kept as fallback only |
| Search inside the scene with on-screen keyboard | No extra window | Clumsy typing; Cyrillic input needs OS IME | Native pop-up gets OS keyboard + IME |

## Consequences
### Positive
- Wallpaper-like presence with mouse interaction; robust fallback path; see-through works in both modes.
### Negative
- Desktop icons on monitor 2 overlay the library and also receive the same clicks (e.g. a click may also deselect
  icons) — documented for the user.
- Win32 interop code (P/Invoke) must be carefully isolated and tested manually.
### Risks
- Godot swapchain/input quirks after re-parenting → M0 spike A, fallback window mode.
- Native pop-up while embedded → covered by spike A, fallback Manager `--search`.
- Windows updates changing the shell layout → layout detection + fallback + logging.

## Dependencies
- Depends on ADR-001 (Godot window handle, Compatibility renderer), ADR-002 (Display process owns tray/pipe/pop-up).
- Constrains: all scene input goes through one input path (`SceneInput`) fed by both Godot and the forwarder.
