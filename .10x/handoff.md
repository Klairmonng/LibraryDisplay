# Handoff

**From:** Security + SDE (Phase 5, M6 Verify) — 2026-12-06
**To:** QA (T6.1 QA pass), then SDE/Tech writer (T6.4)
**Feature slug:** `library-display`

## State
- M0–M5 merged into `dev` (PR #1–#6); v0.5.0 released (Inno Setup per-user installer).
- T6.2 security review done: `decisions/security/library-display.md`. Fixed: pre-decode image size check
  (`Core/Editing/ImageHeader`, `CoverRules.CheckHeader`), cover file name guard (`AppPaths.CoverPath`).
  Accepted: watchdog AV heuristic risk, unsigned installer, http cover addresses, same-user pipe hold.
- M0 spike harness removed; `tools/spike/*.ps1` kept as QA helpers.
- 663 Core tests green (1 explicit skip); Godot build 0 warnings.

## Next: T6.1 QA pass (PR2)
- Run every screenshot scenario (`.\tools\screenshots.ps1`) and review the contact sheet.
- Idle cost with `tools/spike/measure-idle.ps1` (window and wallpaper mode; target ≈ 0 % CPU/GPU, ~200 MB).
- Exported build smoke test from `dist\` (`tools/package.ps1`): SQLite native DLL, tray, hotkey, pipe, Manager launch.
- Write `decisions/qa/library-display.md` with results and a manual checklist for the user.

## Waiting on the user
1. M4/M5 checkpoint verdict (Manager with real EN + BG books; wallpaper mode, tray, pausing, see-through).
2. Manual checklist outside the project folder: install, Start menu shortcuts, reboot with Start with Windows,
   lock-screen pause, uninstall keeps the library, Defender reaction to the watchdog.
3. OK to download Sofia Sans + PT Serif (SIL OFL); Google Books key; `dev` → `main` promotion.

## Parked (user, after the main parts)
- Visual quality: book mesh seams/see-through cover side, back covers, varied spine fonts, Blender-made bookcase and
  decorations, per-type decoration toggles (root `todo.md` → Future).
