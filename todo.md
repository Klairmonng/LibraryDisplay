# Todo
## Now
- User: test & merge `feature/csv-visual-quality` PR into `dev` (bulk CSV import + background enrichment, hybrid TBR virtual bookcase, all 5 Blender 5.2 book GLBs + back covers + varied spine fonts + Sky IBL lighting + room-ambience backdrop)
- User: manual checklist in `.10x/decisions/qa/library-display.md` §6 (installer, Start menu shortcuts, Manager size on both monitors, reboot with Start with Windows, lock pause, uninstall keeps library, Defender vs watchdog)
## Next
- T6.4 runbook (logs, backup restore, wallpaper stuck → `tools/restore-wallpaper.ps1`) + release notes (M4/M5 verdicts in; Start with Windows + lock pause still untested)
- `tools/package.ps1`: add running-process check for `$dist` before `Remove-Item` (same friendly error `$target` already has)
## Later
- `game/scripts/Tools/ScreenshotRunner.cs` doc comment says "spec В§9" (mojibake of §9); `SourceEncodingTests` misses a single pair: widen its pattern and fix the comment
- Optional: draw above Wallpaper Engine on the same monitor (layered window) if the user wants both
- Watchdog: replace WMI + hidden `powershell -EncodedCommand` with a small helper if antivirus flags it (security review #3)
- M3 polish candidates: settle bounce on arrival (spec §3.8, skipped), held book a bit large/bright under Midnight key light, hover glow subtle
- Tech debt from M1: re-record Google fixtures with a real key; case-insensitive genre-name duplicate check in Manager; optional `ъ`→`u` search alternative
- O1: Godot window started minimized grows to max height when restored + SetWindowPos'd by another program; recheck only if a user reports a giant window
## Future: visual quality (user, 2026-12-06; remaining Blender GLB tiers)
- **Blender GLBs — Decorations & bookends:** replace procedural `DecorationModels.cs` primitives (plants, succulents, candles, lamps, globe, hourglass, frames, book stacks, brick figures, sculpted per-style bookends) with Blender GLB models and more variations per type
- **Optional Blender GLBs — Per-style genre signs:** give each bookcase style its own plaque silhouette (arched gothic, sleek sci-fi plate, minimal wood tag) beyond the shared bevelled `sign_plaque.glb`
## Blocked / needs decision
- None currently (hybrid TBR & CSV import scope decided and implemented on `feature/csv-visual-quality`).
## Done (last session)
- **Bulk CSV Import, Hybrid To Be Read & Visual Quality Pass (incl. all 5 Blender 5.2 book GLBs)** (`feature/csv-visual-quality` off `dev` `e7cbae7`, pushed & PR into `dev`): DB migration v4 (`books.reading_status`), virtual `"To Be Read"` bookcase (`VirtualGenres.ToBeRead`), Goodreads/StoryGraph/Calibre/generic CSV parser + single-transaction importer + resumable background `EnrichmentService`, bounded HTTP/cover caches, `ImportCsvPage` + TBR controls in `ConfirmPage`/`LibraryListPage`, windowed Display spine baking & eviction for 1,000+ books; all 5 book formats authored in Blender 5.2 (`tools/blender/build_books.py` → `game/assets/models/books/*.glb`) with 3-zone (9-slice) vertex fitting in `BookMeshFactory.cs` + striated tinted pages + on-demand Cyrillic back covers with EAN-13 barcode + 6 Cyrillic spine typography templates (`SpineBaker` v3), Sky IBL + rim lighting + ACES + wood/cloth normal maps + FXAA, solid-room gradient/wall-wash/plaster-grain backdrop; independent code review findings fixed; 839 tests (838 passed, 1 explicit skip), Godot build 0 warnings, screenshots visually verified, 0 exit leaks.
