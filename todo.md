# Todo
## Now
- M3 user checkpoint: get the verdict on `screenshots\contact-sheet.png` and a hands-on try (`--demo --windowed`: hover, click a book, drag to turn, Open/Close, Put back/Esc, Ctrl+F or /, pick a far book); apply feedback in `game/scripts/Interaction/*`, `game/scripts/Scene/*`
- Merge PR #3 (`feature/m3-interaction` → `dev`) once approved
## Next
- M4 Manager (T4.1–T4.7), incl. ShowDecorations toggle in settings UI; needs the user's Google Books key for T4.2
- Covers: pick the book whose front faces open space (right-aligned shelves) in `LibraryScene.RefreshCoversAsync`
## Later
- M5 Desktop: search pop-up from wallpaper mode (ForegroundHelper.Bring, tray "Find a book…", Ctrl+Alt+F hotkey), vignette into 3D for see-through, delete `SpikeRunner`, change watcher must ignore the Display's own `shelf_positions` writes
- M3 polish candidates: settle bounce on arrival (spec §3.8, skipped), held book a bit large/bright under Midnight key light, hover glow subtle
- Tech debt from M1: re-record Google fixtures with a real key; case-insensitive genre-name duplicate check in Manager; optional `ъ`→`u` search alternative
- Ember mood very orange (`game/scripts/Scene/MoodController.cs`)
## Blocked / needs decision
- User: M3 checkpoint verdict
- User: OK to download Sofia Sans + PT Serif (SIL OFL) into `game/assets/fonts/`
- User's free Google Books API key (needed by T4.2)
## Done (last session)
- T3.1–T3.6: hover glow, pull out/inspect/turn/open/put back (book, Kindle, audiobook), summary page, search pop-up, glide/collapse travel with auto pull-out; 479 tests; 27 screenshot scenarios; PR #3
