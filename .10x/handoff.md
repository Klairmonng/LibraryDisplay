# Handoff

**From:** SDE (Phase 4, M2 Static scene) — 2026-12-04
**To:** SDE (M2 checkpoint follow-ups, then M3 Interaction)
**Feature slug:** `library-display`

## State
- M2 built on `feature/m2-scene` (commits `40157aa`, `7a2875d`); not pushed / no PR yet.
- 414 Core tests green; Godot project builds clean; 12 screenshot scenarios render (`.\tools\screenshots.ps1`).
- Build log, deviations and findings: `decisions/sde/library-display.md` (M2 section).

## Waiting on the user (checkpoint)
1. Does it look cozy? Main open question: genres with few books leave a 5-shelf unit mostly empty.
2. OK to download Sofia Sans + PT Serif (SIL OFL) into `game/assets/fonts/` (picked up automatically by `FontLibrary`).

## Next: M3 Interaction (T3.1–T3.6) after checkpoint changes
- Book picking: add collision to `BookNode` and route clicks through `LibraryScene.Pick` (same path for forwarded input).
- Front covers are hinge-ready (`BookNode.FrontHinge`, rotate about Y); e-reader screen surface is `BookRole.Screen`.
- `CoverTextureCache.GetManyAsync` for the pulled-out book; `TravelPlanner` for search travel.

## Carry-forward findings
- Vignette is 2D (CanvasLayer) → invisible see-through; move to 3D in T5.4.
- Pop-up appears in the taskbar → tool-window style in T5.6.
- `Engine.MaxFps` set from `AppSettings.MaxFpsWhileAnimating` (60) at Display start.
