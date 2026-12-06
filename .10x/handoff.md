# Handoff

**From:** QA (Phase 5, M6 Verify, T6.1) — 2026-12-06
**To:** User (manual checklist), then SDE (D3 memory) and Tech writer (T6.4)
**Feature slug:** `library-display`

## State
- M0–M5 merged; T6.2 security merged (PR #7); `dev` → `main` (PR #8).
- T6.1 QA pass: `decisions/qa/library-display.md`. 680 tests (1 explicit skip), Godot build 0 warnings, all 44 screenshot
  scenarios OK, exported build smoke OK (SQLite native, wallpaper, hotkey, Manager, pipe, watchdog).
- Fixed: D1 mojibake titles broke 6 screenshot scenarios (+ `SourceEncodingTests`); D2 Manager unreadable at 200 %
  (new Settings → Manager → Text and button size); D4 stale Settings sentence. Uncommitted, PR2 into `dev`.
- Idle: 0 % CPU / 0 % GPU in every mode; memory 347–376 MB working set, over the 300 MB budget (D3, open).

## Next
- M4/M5 checkpoints passed (user, 2026-12-06). Not yet tried: Start with Windows, lock-screen pause (checklist).
- M5 feedback: tray only has "Add or edit books…" to reach the Manager; add its own Manager/Settings item (`game/scripts/App/TrayMenu.cs`).
- PR #9 (T6.1 QA + Manager text size) open into `dev`.
- SDE: profile Display memory (D3). Small items D5–D7 in root `todo.md`.
- T6.4 runbook + release notes (verdicts in; checklist results still wanted).

## Waiting on the user
1. Merge PR #9; checklist results (Start with Windows, lock pause, installer, Defender).
2. OK to download Sofia Sans + PT Serif (SIL OFL); Google Books key.

## Parked (user, after the main parts)
- Visual quality: book mesh seams/see-through cover side, back covers, varied spine fonts, Blender-made bookcase and
  decorations, per-type decoration toggles (root `todo.md` → Future).
