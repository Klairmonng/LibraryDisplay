# Handoff

**From:** SDE (Phase 4, M1 Core) — 2026-12-04
**To:** SDE (Phase 4, M2 Static scene)
**Feature slug:** `library-display`

## State
- M0 + M1 done. Core is engine-free and covered by 390 tests (`dotnet test --solution LibraryDisplay.sln`).
- M1 work is on `feature/m1-core` (pushed); merge into `dev` via PR before starting M2 on a new `feature/m2-scene`.
- Build log, deviations, findings and tech debt: `decisions/sde/library-display.md` (M1 section).

## Next: M2 Static scene (T2.1 → T2.8)
Start with T2.1: `Bootstrap`/`AppServices` autoload, argument routing, file log sink, demo library seeder
(~60 books, EN + BG, every format) using `LibraryDatabase` on a temp `AppPaths` root. Replace `SpikeRunner`.
Core entry points the scene needs: `ShelfLayout.ComputeLibrary`, `CarouselModel`, `BookGeometry`, `Moods`,
`AppSettings`/`SettingsStore`, `TravelPlanner` (M3).

## Carry-forward findings
- See-through: 2D CanvasLayer UI invisible in transparent windows → build in-scene UI as 3D (T2.6/T3.3/T3.4/T5.4).
- Pop-up appears in the taskbar → tool-window style in T5.6.
- Cap `max_fps = 60` while animating (spec §6.2); `AppSettings.MaxFpsWhileAnimating`.
- Core is millimetres; convert to metres only in the scene adapter.
