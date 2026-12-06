# Todo
## Now
- M5 feedback: tray menu reaches the Manager only via "Add or edit books…"; replace with three items: "Add a book…" (Manager on Add page), "Manager…" (Library page), "Settings…" (Settings page); Manager needs a start-page launch argument (parse in Core + tests; `game/scripts/App/TrayMenu.cs`, `AppLauncher`, `ManagerRoot.ShowSection`)
- PR #11 open into `dev` (this follow-up); merge when the user is happy. Was: commit this worktree's changes with the user's OK (branch `claude/handoff-0f2d43` = `dev` a8471f5 + changes). Suggested: `fix(display): bring idle memory under budget (D3)` (incl. cover pick, `ShelfLayout` + tests, `MemoryReport`); `fix(metadata): resolve ISBN author without by_statement (D5)`; `fix(manager): free thumbnails and detached pages at exit`; `fix(tools): travel shot mid-rush, stop cleanly at 0 PNGs (D6, D7)`; `docs(qa): follow-up pass and state`. PR into `dev` only if asked
- User: manual checklist in `.10x/decisions/qa/library-display.md` §6 (installer, tray menu, Start menu shortcuts, Manager size on both monitors, reboot with Start with Windows, lock pause, uninstall keeps library, Defender vs watchdog)
## Next
- T6.4 runbook (logs, backup restore, wallpaper stuck → `tools/restore-wallpaper.ps1`) + release notes (M4/M5 verdicts in; Start with Windows + lock pause still untested)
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
- User: OK to download Sofia Sans + PT Serif (SIL OFL) into `game/assets/fonts/`
- User's free Google Books API key (Settings page field; Open Library only until then)
## Done (last session)
- D3 Display memory under budget: 276 MB window / 287 MB wallpaper (dev), 260 / 268 MB exported, was 347–376 MB (QA report §7)
- Covers only where the front faces open space (`ShelfLayout.FrontCoverFacingOpenSpace`, `LibraryScene.RefreshCoversAsync`)
- D5 ISBN author resolved (9780261102217 → J.R.R. Tolkien); D6 travel shot mid-rush; D7 screenshot script at 0 PNGs
- Manager exit leaks gone (`ThumbnailLoader` disposal, `ManagerRoot.FreeDetachedPages`); 693 tests (1 skip), Godot build 0 warnings
- User: M4 and M5 checkpoints passed (Start with Windows + lock pause not yet tried)
- Earlier: T6.1 QA pass + Manager size setting merged into `dev` (PR #9)
