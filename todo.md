# Todo
## Now
- Second M2 checkpoint: get the user's verdict on `screenshots\contact-sheet.png` (focus, drag, decorations, spine text) and their hands-on try (`--demo --windowed`); apply feedback in `game/scripts/Scene/*` / `src/LibraryDisplay.Core/Layout/*`
- If approved: download Sofia Sans + PT Serif (SIL OFL) into `game/assets/fonts/` with licence texts (`SofiaSans-{Regular,Bold}.ttf`, `PTSerif-{Regular,Bold}.ttf`)
- Push `feature/m2-scene`, PR into `dev`
## Next
- M3 interaction (T3.1–T3.6) in the focus view: plain click on a book → pull-out/inspect/open (`BookNode.FrontHinge`, `LibraryScene.PointerUp` has the hook), PageRenderer, search pop-up + TravelPlanner
- Covers: pick the book whose front faces open space (right-aligned shelves) in `LibraryScene.RefreshCoversAsync`
## Later
- M4 Manager (ShowDecorations toggle in settings UI), M5 Desktop integration (vignette into 3D for see-through; delete `SpikeRunner`; change watcher must ignore the Display's own `shelf_positions` writes), M6 verify + package
- Tech debt from M1: re-record Google fixtures with a real key; case-insensitive genre-name duplicate check in Manager; optional `ъ`→`u` search alternative
- Ember mood very orange (`game/scripts/Scene/MoodController.cs`)
## Blocked / needs decision
- User: second M2 checkpoint verdict
- User: OK to download the two OFL font families
- User's free Google Books API key (needed by T4.2)
## Done (last session)
- T2.9–T2.12: spread over shelves, decorations, manual order (drag + "Sort by colour"), focus view, bigger spine titles; 456 tests; all 17 screenshot scenarios render
