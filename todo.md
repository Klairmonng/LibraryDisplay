# Todo
## Now
- M6 PR1 (this branch): T6.2 security fixes + spike removal + state refresh → commit, PR into `dev` (user to OK)
## Next
- M6 PR2: T6.1 QA pass: `dotnet test`, all screenshot scenarios reviewed, idle CPU/GPU/RAM with `tools/spike/measure-idle.ps1` (window + wallpaper), exported-exe smoke on demo data (`tools/package.ps1`, SQLite native DLL, tray, hotkey, pipe) → QA report `.10x/decisions/qa/library-display.md` with a manual checklist for the user
- User checklist (outside the project folder, user runs it): install `LibraryDisplaySetup-*.exe`, Start menu Display + Manager shortcuts, reboot with Start with Windows on, lock-screen pause, uninstall keeps the library, Defender reaction to the wallpaper watchdog
- T6.4 runbook (logs, backup restore, wallpaper stuck → `tools/restore-wallpaper.ps1`) + release notes, after the user's checkpoint verdicts
- Covers: pick the book whose front faces open space (right-aligned shelves) in `LibraryScene.RefreshCoversAsync`
## Later
- Optional: draw above Wallpaper Engine on the same monitor (layered window) if the user wants both
- Watchdog: replace WMI + hidden `powershell -EncodedCommand` with a small helper if antivirus flags it (security review #3)
- M3 polish candidates: settle bounce on arrival (spec §3.8, skipped), held book a bit large/bright under Midnight key light, hover glow subtle
- Tech debt from M1: re-record Google fixtures with a real key; case-insensitive genre-name duplicate check in Manager; optional `ъ`→`u` search alternative
- Ember mood very orange (`game/scripts/Scene/MoodController.cs`)
- Thumbnail textures reported as leaked at exit in screenshot runs (`ThumbnailLoader` cache never freed); harmless, tidy up
## Future: visual quality (user, 2026-12-06; after the main parts are done, not now)
- Book meshes: gaps between panels; one side of the cover is see-through when looking around (missing/back-facing faces); cover, spine and page block don't meet exactly (`game/scripts/Scene/BookMeshFactory.cs`, `MeshBuilder.cs`)
- Back covers: real books have one; give the back face its own texture (back cover image or a plain/blurb design) instead of plain cloth
- Spine text: vary the typography per book like real spines (serif/sans/display, weights) instead of one default font; needs Cyrillic-capable fonts (ties to the OFL fonts decision; `FontLibrary.cs`, `CanvasBaker.cs`)
- Bookcase: looks jagged and low quality; model a better one in Blender (Blender MCP available) and import it (e.g. glTF in `game/assets/models/`) instead of the procedural `BookcaseNode`
- Decorations: same Blender quality pass; more variations per type; toggle each type in Settings (today only one `ShowDecorations` switch; `DecorationModels.cs`)
## Blocked / needs decision
- User: M4/M5 checkpoint verdict (Manager with real EN + BG books; wallpaper mode, tray, pausing, see-through)
- User: OK to download Sofia Sans + PT Serif (SIL OFL) into `game/assets/fonts/`
- User's free Google Books API key (Settings page field; Open Library only until then)
- User: promote `dev` → `main` (main still at T1.1; v0.5.0 was released from `dev`)
## Done (last session)
- Council (Claude + Antigravity) on "next step": M6 in two PRs; plan in `.council/PLAN-m6-security-cleanup.md` (git-ignored)
- T6.2 security review → `.10x/decisions/security/library-display.md`; fixes: pre-decode image size check (Core `Editing/ImageHeader`, `CoverRules.CheckHeader`, used by `ImageImport`), cover file name guard (`AppPaths.CoverPath`)
- Removed the M0 spike harness (`SpikeRunner`, `spike.tscn`, `--spike`, `MouseForwarder.CapturedCount`); `tools/spike/*.ps1` kept as QA helpers
- 663 tests green (1 explicit skip); Godot build 0 warnings; screenshots idle, manager-search-en/bg, manager-editions-hc OK
- Earlier (PR #6, v0.5.0): M5 tray, pausing, see-through, start with Windows, export + Inno Setup installer
