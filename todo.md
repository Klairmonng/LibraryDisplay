# Todo
## Now
- M4 user checkpoint: add real EN + BG books in the Manager (`--manager`), edit/change cover/delete, change settings; Display must follow live (also in `--wallpaper`); apply feedback in `game/scripts/Manager/*`
- Merge PR #4 (`feature/m4-manager` → `dev`) once approved
## Next
- M5 remaining: tray icon (quit, Find a book…, Manager), see-through background, pause on full-screen/lock/battery, startup registration, backups on start
- Optional: draw above Wallpaper Engine on the same monitor (layered window) if the user wants both
- Covers: pick the book whose front faces open space (right-aligned shelves) in `LibraryScene.RefreshCoversAsync`
## Later
- M5 Desktop: vignette into 3D for see-through, delete `SpikeRunner`, change watcher must ignore the Display's own `shelf_positions` writes
- M3 polish candidates: settle bounce on arrival (spec §3.8, skipped), held book a bit large/bright under Midnight key light, hover glow subtle
- Tech debt from M1: re-record Google fixtures with a real key; case-insensitive genre-name duplicate check in Manager; optional `ъ`→`u` search alternative
- Ember mood very orange (`game/scripts/Scene/MoodController.cs`)
## Blocked / needs decision
- User: M4 checkpoint verdict
- User: OK to download Sofia Sans + PT Serif (SIL OFL) into `game/assets/fonts/`
- User's free Google Books API key (Settings page field; Open Library only until then)
## Done (last session)
- T4.1–T4.7: Manager window (search, format & cover, confirm, manual entry, library list, genres, settings), Core `Editing/*`, pipe server + `DisplayLink` live reload, monitor placement; 557 tests; Manager screenshot scenarios
- Docs: README (Google Books key) + `docs/setup.md`, `docs/google-books-key.md`, `docs/commands.md`
- Early M5: wallpaper mode (`--wallpaper` / Settings → Show as), mixed-DPI fix, Wallpaper Engine warning, global Ctrl+Alt+F hotkey, wallpaper restore watchdog; 577 tests
