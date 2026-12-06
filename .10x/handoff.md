# Handoff

**From:** SDE (Phase 5, M6 Verify, T6.1 follow-up) — 2026-12-06
**To:** User (commit OK, manual checklist), then Tech writer (T6.4)
**Feature slug:** `library-display`

## State
- M0–M5 merged; T6.2 security merged (PR #7); `dev` → `main` (PR #8).
- T6.1 QA pass: `decisions/qa/library-display.md`. 680 tests (1 explicit skip), Godot build 0 warnings, all 44 screenshot
  scenarios OK, exported build smoke OK (SQLite native, wallpaper, hotkey, Manager, pipe, watchdog).
- Fixed: D1 mojibake titles broke 6 screenshot scenarios (+ `SourceEncodingTests`); D2 Manager unreadable at 200 %
  (new Settings → Manager → Text and button size); D4 stale Settings sentence. Merged into `dev` (PR #9).
- Follow-up (QA report §7, uncommitted): D3 memory 347–376 → 276–287 MB dev build, 260–268 MB exported (budget
  300 MB); D5 ISBN author resolved; D6 travel shot mid-rush; D7 screenshot script stops cleanly; Manager exit leaks
  gone; covers only on books whose front faces open space. 693 tests (1 explicit skip), Godot build 0 warnings.

## Next
- User runs the checklist (QA report §6) and gives the M4/M5 checkpoint verdict.
- T6.4 runbook + release notes after the verdicts.

## Waiting on the user
1. Commit/PR OK for the follow-up pass; checklist results; M4/M5 verdict.
2. OK to download Sofia Sans + PT Serif (SIL OFL); Google Books key.

## Parked (user, after the main parts)
- Visual quality: book mesh seams/see-through cover side, back covers, varied spine fonts, Blender-made bookcase and
  decorations, per-type decoration toggles (root `todo.md` → Future).
