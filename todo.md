# Todo
## Now
- User: review and merge PR #9 (`claude/m6-qa-8ee8b1` → `dev`, T6.1 QA + Manager text size); check CI first
- M5 feedback: tray menu reaches the Manager only via "Add or edit books…"; replace with three items: "Add a book…" (Manager on Add page), "Manager…" (Library page), "Settings…" (Settings page); Manager needs a start-page launch argument (parse in Core + tests; `game/scripts/App/TrayMenu.cs`, `AppLauncher`, `ManagerRoot.ShowSection`)
- Pick next code task with the user: D3 memory (recommended) or D5 author fix (both under Next)
- User: manual checklist in `.10x/decisions/qa/library-display.md` §6 (installer, tray menu, Start menu shortcuts, Manager size on both monitors, reboot with Start with Windows, lock pause, uninstall keeps library, Defender vs watchdog)
## Next
- D3: Display idle memory 347–376 MB > 300 MB budget (spec §6.2): profile spine/cover textures, decoration meshes, GL share (`game/scripts/Scene/`)
- T6.4 runbook (logs, backup restore, wallpaper stuck → `tools/restore-wallpaper.ps1`) + release notes (M4/M5 verdicts in; Start with Windows + lock pause still untested)
- D5: Open Library ISBN hit shows "Unknown author" when the edition has no `by_statement` → resolve `authors[].key` or use the work's `author_name` (`src/LibraryDisplay.Core/Metadata/OpenLibraryProvider.cs:157`)
- Covers: pick the book whose front faces open space (right-aligned shelves) in `LibraryScene.RefreshCoversAsync`
## Later
- Optional: draw above Wallpaper Engine on the same monitor (layered window) if the user wants both
- Watchdog: replace WMI + hidden `powershell -EncodedCommand` with a small helper if antivirus flags it (security review #3)
- M3 polish candidates: settle bounce on arrival (spec §3.8, skipped), held book a bit large/bright under Midnight key light, hover glow subtle
- Tech debt from M1: re-record Google fixtures with a real key; case-insensitive genre-name duplicate check in Manager; optional `ъ`→`u` search alternative
- Ember mood very orange (`game/scripts/Scene/MoodController.cs`)
- Thumbnail textures reported as leaked at exit in screenshot runs (`ThumbnailLoader` cache never freed); harmless, tidy up
- D6: `travel` screenshot waits 0.15 s of the 1 s rush → barely moves; capture ~0.5 s (`game/scripts/Tools/ScreenshotRunner.cs`, travel case)
- D7: `tools/screenshots.ps1` contact sheet throws "Parameter is not valid" when no PNG was made; skip the sheet when 0 shots
- O1: Godot window started minimized grows to max height when restored + SetWindowPos'd by another program; recheck only if a user reports a giant window
## Future: visual quality (user, 2026-12-06; after the main parts are done, not now)
- Book meshes: gaps between panels; one side of the cover is see-through when looking around (missing/back-facing faces); cover, spine and page block don't meet exactly (`game/scripts/Scene/BookMeshFactory.cs`, `MeshBuilder.cs`)
- Back covers: real books have one; give the back face its own texture (back cover image or a plain/blurb design) instead of plain cloth
- Spine text: vary the typography per book like real spines (serif/sans/display, weights) instead of one default font; needs Cyrillic-capable fonts (ties to the OFL fonts decision; `FontLibrary.cs`, `CanvasBaker.cs`)
- Bookcase: looks jagged and low quality; model a better one in Blender (Blender MCP available) and import it (e.g. glTF in `game/assets/models/`) instead of the procedural `BookcaseNode`
- Decorations: same Blender quality pass; more variations per type; toggle each type in Settings (today only one `ShowDecorations` switch; `DecorationModels.cs`)
## Blocked / needs decision
- User: OK to download Sofia Sans + PT Serif (SIL OFL) into `game/assets/fonts/`
- User's free Google Books API key (Settings page field; Open Library only until then)
## Done (last session)
- M6 T6.1 QA pass: report `.10x/decisions/qa/library-display.md`; 44 screenshot scenarios OK; idle 0 % CPU/GPU (window, wallpaper, exported); exported build smoke OK (SQLite, wallpaper, hotkey, Manager, pipe, watchdog)
- Fixed D1 (mojibake titles broke 6 screenshot scenarios since 51816b1) + `SourceEncodingTests`; D4 stale Settings sentence
- User request: Manager text and button size (Settings → Manager; automatic = Windows scale); 680 tests (1 skip), Godot build 0 warnings
- User: M4 and M5 checkpoints passed (Start with Windows + lock pause not yet tried)
- Committed (24e05a2, 9a2fd71, 97b7c84), pushed, PR #9 opened into `dev`
- Earlier: PR #7 (T6.2 security fixes, spike harness removed) and PR #8 (`dev` → `main`) merged
