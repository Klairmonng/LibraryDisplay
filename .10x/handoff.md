# Handoff

**From:** SDE (Phase 4, M0 spikes) — 2026-12-04
**To:** SDE (Phase 4, M1 Core)
**Feature slug:** `library-display`

## State
- M0 done: all spikes pass on the user's machine (details + evidence: `decisions/sde/library-display.md`).
- Target framework is net10.0 (ADR-005). Tests: `dotnet test --solution LibraryDisplay.sln` (Microsoft Testing Platform).
- Reusable desktop interop already in `game/scripts/Desktop/` (WallpaperHost, MouseForwarder, ForegroundHelper,
  DesktopWallpaperReader). Spike harness (`SpikeRunner`, `spike.tscn`) is temporary.

## Next: M1 Core (T1.1 → T1.10), engine-free, test-first
Order: T1.1 model/settings → T1.2 storage → T1.3 parsers/normaliser → T1.4 summary/genre → T1.5 colour →
T1.6 geometry/layout → T1.7 search/transliteration/travel → T1.8 Open Library (record fixtures) →
T1.9 Google Books (hand-built fixtures until the user provides a key) + aggregator → T1.10 IPC.

## Carry-forward findings
- See-through: 2D CanvasLayer UI invisible in transparent windows → design in-scene UI as 3D (affects T2.6/T3.3/T3.4/T5.4).
- Pop-up appears in the taskbar → tool-window style in T5.6.
- Cap `max_fps = 60` while animating (spec §6.2).
