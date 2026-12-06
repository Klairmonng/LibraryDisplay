# Todo
## Now
- User: test & merge `feature/m7-bookcase-styles` PR into `dev` (5 Blender bookcase styles, row alignment/fill/sort settings, decoration category toggles, per-genre style & manual-order reset)
- User: manual checklist in `.10x/decisions/qa/library-display.md` §6 (installer, Start menu shortcuts, Manager size on both monitors, reboot with Start with Windows, lock pause, uninstall keeps library, Defender vs watchdog)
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
- O1: Godot window started minimized grows to max height when restored + SetWindowPos'd by another program; recheck only if a user reports a giant window
## Future: visual quality (user, 2026-12-06; ranked by user priority)
- **Top priority — Physical book meshes (hybrid):** make `BookMeshFactory.cs` / `MeshBuilder.cs` watertight (fix gaps between panels, solid inside-cover endpaper faces so hardcovers aren't transparent when turned, slightly curved spine, exact cover/spine/page-block fit); add per-book page tinting (aged/cream/white), back cover textures, varied Cyrillic-capable spine typography (`FontLibrary.cs`, `CanvasBaker.cs`), and optional Blender-baked emboss/foil/normal accents
- **High priority — Lighting:** improve overall 3D scene lighting (soft environment/IBL, key/fill/ambient balance, shadow quality, material response in `LibraryScene.cs`, `MoodController.cs`)
- **High priority — Background:** upgrade solid background beyond flat colour + basic vignette (subtle wall/room ambience, depth gradient, or optional light Blender backdrop in `BackdropController.cs`, `MoodController.cs`)
- **Blender GLBs — Decorations & bookends:** replace procedural `DecorationModels.cs` primitives (plants, succulents, candles, lamps, globe, hourglass, frames, book stacks, brick figures, sculpted per-style bookends) with Blender GLB models and more variations per type
- **Blender GLBs — Kindle & Audiobook cases:** replace procedural e-reader and audiobook jewel-case meshes with fixed-dimension Blender GLB models (rounded bezels, recessed screen, gap-free hinged lid)
- **Optional Blender GLBs — Per-style genre signs:** give each bookcase style its own plaque silhouette (arched gothic, sleek sci-fi plate, minimal wood tag) beyond the shared bevelled `sign_plaque.glb`
## Blocked / needs decision
- "To Be Read" design: hybrid (`reading_status` column + virtual "To Be Read" bookcase preserving real genre) vs built-in "To Be Read" genre; CSV import scope (Goodreads/StoryGraph/Calibre/generic + background enrichment)
## Done (last session)
- **M7 Bookcase Styles & Shelf Customisation** (`feature/m7-bookcase-styles`, pushed & PR into `dev`): 5 Blender 5.2 GLB bookcase models (`classic_oak`, `dark_study`, `gothic`, `scifi`, `modern` via `tools/blender/build_bookcases.py` → `game/assets/models/bookcases/`) + EN/BG genre auto-mapping + DB migration v3 + matching signs & bookends; Settings controls for global style, shelf alignment (`Alternating`/`Left`/`Right`/`Center`), fill mode (`Spread`/`TopDown`), sort order (`Rainbow`/`Author`/`Title`/`Height`) + direction, and 5 per-category decoration toggles; per-genre style selector & manual-order reset in `GenresPage`; softened Ember warmth; 9 new screenshot scenarios + docs; independent code review findings fixed; 797 tests (796 passed, 1 explicit skip), Godot build 0 warnings, screenshots clean, 278–286 MB working set, 0 exit leaks.
