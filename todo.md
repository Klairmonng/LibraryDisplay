# Todo
## Now
- M4 user checkpoint: add real EN + BG books in the Manager (`--manager`), edit/change cover/delete, change settings; Display must follow live; apply feedback in `game/scripts/Manager/*`
- Merge the M4 PR (`feature/m4-manager` → `dev`) once approved
## Next
- M5 Desktop (see Later)
- Covers: pick the book whose front faces open space (right-aligned shelves) in `LibraryScene.RefreshCoversAsync`
## Later
- M5 Desktop: search pop-up from wallpaper mode (ForegroundHelper.Bring, tray "Find a book…", Ctrl+Alt+F hotkey), vignette into 3D for see-through, delete `SpikeRunner`, change watcher must ignore the Display's own `shelf_positions` writes
- M3 polish candidates: settle bounce on arrival (spec §3.8, skipped), held book a bit large/bright under Midnight key light, hover glow subtle
- Tech debt from M1: re-record Google fixtures with a real key; case-insensitive genre-name duplicate check in Manager; optional `ъ`→`u` search alternative
- Ember mood very orange (`game/scripts/Scene/MoodController.cs`)
## Blocked / needs decision
- User: M4 checkpoint verdict
- User: OK to download Sofia Sans + PT Serif (SIL OFL) into `game/assets/fonts/`
- User's free Google Books API key (Settings page field; Open Library only until then)
## Done (last session)
- T4.1–T4.7: Manager window (search, format & cover, confirm, manual entry, library list, genres, settings), Core `Editing/*`, pipe server + `DisplayLink` live reload, monitor placement; 557 tests; Manager screenshot scenarios
