# Todo
## Now
- User: manual test of `feature/tray-menu-items` (tray double-click + Manager closing when Display quits) and manual checklist in `.10x/decisions/qa/library-display.md` §6 (installer, Start menu shortcuts, Manager size on both monitors, reboot with Start with Windows, lock pause, uninstall keeps library, Defender vs watchdog)
## Next
- T6.4 runbook (logs, backup restore, wallpaper stuck → `tools/restore-wallpaper.ps1`) + release notes (M4/M5 verdicts in; Start with Windows + lock pause still untested)
- Bulk CSV import (Goodreads, StoryGraph, Calibre, generic CSV): instant preview + shelf/duplicate filter + single SQLite transaction + resumable background cover/summary enrichment (check Display spine-texture eviction for 1,000+ books)
- "To Be Read" support (see Blocked / needs decision)
- `tools/package.ps1`: add running-process check for `$dist` before `Remove-Item` (same friendly error `$target` already has)
## Later
- `game/scripts/Tools/ScreenshotRunner.cs` doc comment says "spec В§9" (mojibake of §9); `SourceEncodingTests` misses a single pair: widen its pattern and fix the comment
- Optional: draw above Wallpaper Engine on the same monitor (layered window) if the user wants both
- Watchdog: replace WMI + hidden `powershell -EncodedCommand` with a small helper if antivirus flags it (security review #3)
- M3 polish candidates: settle bounce on arrival (spec §3.8, skipped), held book a bit large/bright under Midnight key light, hover glow subtle
- Tech debt from M1: re-record Google fixtures with a real key; case-insensitive genre-name duplicate check in Manager; optional `ъ`→`u` search alternative
- Ember mood very orange (`game/scripts/Scene/MoodController.cs`)
- O1: Godot window started minimized grows to max height when restored + SetWindowPos'd by another program; recheck only if a user reports a giant window
## Future: visual quality (user, 2026-12-06; after the main parts are done, not now)
- Book meshes: gaps between panels; one side of the cover is see-through when looking around (missing/back-facing faces); cover, spine and page block don't meet exactly (`game/scripts/Scene/BookMeshFactory.cs`, `MeshBuilder.cs`)
- Back covers: real books have one; give the back face its own texture (back cover image or a plain/blurb design) instead of plain cloth
- Spine text: vary the typography per book like real spines (serif/sans/display, weights) instead of one default font; needs Cyrillic-capable fonts (ties to the OFL fonts decision; `FontLibrary.cs`, `CanvasBaker.cs`)
- Bookcase: looks jagged and low quality; model a better one in Blender (Blender MCP available) and import it (e.g. glTF in `game/assets/models/`) instead of the procedural `BookcaseNode`
- Decorations: same Blender quality pass; more variations per type; toggle each type in Settings (today only one `ShowDecorations` switch; `DecorationModels.cs`)
## Blocked / needs decision
- "To Be Read" design: hybrid (`reading_status` column + virtual "To Be Read" bookcase preserving real genre) vs built-in "To Be Read" genre; CSV import scope (Goodreads/StoryGraph/Calibre/generic + background enrichment)
## Done (last session)
- Tray menu items ("Add a book…", "Manager…", "Settings…") with `--section` Core arg parsing, live section-switching over `ManagerLink` pipe, tray icon left double-click (`DoubleClickTracker`), and closing running Manager when Display quits (`CloseManagerMessage`); docs updated; 725 tests green, Godot build 0 warnings, Manager screenshots clean (`feature/tray-menu-items`)
