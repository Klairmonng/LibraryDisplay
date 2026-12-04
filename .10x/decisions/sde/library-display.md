# SDE — library-display: build log

## M1 — Core library (done 2026-12-04)

Branch `feature/m1-core` (off `dev`). `dotnet test --solution LibraryDisplay.sln` → **390 passed**, 1 explicit live test
(passes against the real Open Library). Godot project still builds against Core.

### Built
| Task | What | Where (`src/LibraryDisplay.Core/…`) |
|------|------|-------|
| T1.1 | Domain (`Book`, `BookFormat`, `BookSource`, `Genre`, `Rgb`, `Dimensions`, `Mood`/`Moods`), `ColorSpaces` (OKLab/OKLCH, gamut mapping), `AppSettings` + atomic `SettingsStore` (damaged file → `.bad`, clamping), `DpapiSecretProtector` | `Domain/`, `Colors/ColorSpaces.cs`, `Settings/` |
| T1.2 | `LibraryDatabase` (WAL, FK, busy 3 s, `quick_check`, `user_version` migrations), migration v1 + EN/BG default genres, `BookRepository`, `GenreRepository` (delete → Other), `BackupService` (change-aware, keep 5, restore newest) | `Storage/` |
| T1.3 | `IsbnParser`, `DimensionParser` (+ page count), `FormatNormalizer` (+ `ForFormat` edition filter) | `Metadata/` |
| T1.4 | `HtmlText`, `SummaryShortener`, `GenreSuggester`, `TextFolding` | `Metadata/`, `Search/TextFolding.cs` |
| T1.5 | `SpineColorExtractor` (weighted OKLab k-means), `RainbowOrder` | `Colors/` |
| T1.6 | `BookGeometry`, `ShelfLayout` (+ `ComputeLibrary`), `BookcaseUnitSpec`, `CarouselModel` | `Layout/` |
| T1.7 | `Transliterator` (BG Streamlined), `LibrarySearch`, `TravelPlanner` + `TravelPlan.Sample`, `Easing` | `Search/` |
| T1.8 | Metadata contracts (`IMetadataProvider`, `LookupResult`, `WorkSummary`, `EditionInfo`), `ProviderHttp` (HTTPS only, UA, 10 s, retry, 1 req/s `RateGate`, session cache, status mapping), `OpenLibraryProvider`; recorded fixtures | `Metadata/`, tests `Fixtures/OpenLibrary/` |
| T1.9 | `GoogleBooksProvider` (key kept out of logs), `MetadataAggregator` (parallel, ISBN exact lookup, merge, hints) | `Metadata/`, tests `Fixtures/GoogleBooks/` (hand-built) |
| T1.10 | `PipeNames` (SID hash suffix, mutex names), `IpcMessage`/`IpcCodec` (strict schema, 4 KB), `IpcFraming` (bounded line reader) | `Ipc/` |

### Deviations from plan / spec additions
- **Schema addition:** `meta(change_count)` + triggers on books/genres so backups run only when data changed; trigger
  blocks deleting the Other genre even via raw SQL.
- `DimensionParser` sorts the numbers (largest = height, smallest = thickness): Open Library lists sizes in any order
  (e.g. `22.86 x 1.83 x 15.24 centimeters`).
- Format stems widened: `gebunden` (covers "gebundene"), `твърд`, `мека`/`меки` (plural forms seen in BG data).
- `TextFolding` built in T1.4 (GenreSuggester needs it) and `ColorSpaces` in T1.1 (custom mood accent needs OKLCH).
- Google Books has no "work": a volume id is both work and edition ref; Google never reports the binding, so its
  editions are "unknown format" (listed under every format, spec §4.3).
- Aggregator lists Google results first for Cyrillic queries (better Bulgarian coverage).
- Added `Microsoft.Extensions.Logging.Abstractions` 11.0.0 (on the allow-list); Core exposes internals to tests.
- Live tests use `[Fact(Explicit = true)]` + `[Trait("Category","Live")]`.

### Findings
1. Open Library `/isbn/{isbn}.json` can redirect to an unrelated freshly imported record for an unknown ISBN →
   provider accepts the edition only if its ISBN matches.
2. Open Library editions carry author keys, not names → aggregator fills authors from Google or the work summary.
3. Settings JSON: camelCase keys, enums as camelCase strings, colours `#RRGGBB`; unknown enum value → file treated as damaged.

### Tech debt
- Google Books fixtures are hand-built → re-record once the user has a key (T4.2).
- `GenreRepository`: SQL `UNIQUE` on name is case-sensitive → Manager must check duplicates with `TextFolding` (T4.7).
- Search: `ъ` transliterates to `a` only, so "bulgarski" does not find "български" (could add `u` as an alternative).
- `ProviderHttp` session cache is unbounded (fine for a Manager session; revisit if reused in the Display).

### How to run
```
dotnet test --solution LibraryDisplay.sln
dotnet test --project src/LibraryDisplay.Core.Tests -- --explicit only     # live API smoke tests
```

## M0 — Toolchain + spikes (done 2026-12-04)

### Built
| Task | What | Where |
|------|------|-------|
| T0.1 | Solution, `global.json` (.NET 10 SDK + MTP runner), `Directory.Build.props` (strict for Core/tests), `.editorconfig`, `.gitattributes`; Core with `AppPaths` + 3 tests; Godot 4.7.2 project (Compatibility, low-processor, per-pixel transparency allowed, native sub-windows) referencing Core; assembly marked Windows-only | root, `src/`, `game/` |
| T0.2–T0.6 | Production-style Win32 interop + spike harness | `game/scripts/Desktop/*`, `game/scripts/Spikes/SpikeRunner.cs`, `game/scenes/spike.tscn`, `tools/spike/*.ps1` |

Desktop classes intended to evolve into M5 production code: `WallpaperHost`, `MouseForwarder`, `ForegroundHelper`,
`DesktopWallpaperReader`, `Native/Win32.cs`. `SpikeRunner` + `spike.tscn` are temporary (replaced in M2).

### Spike verdicts (all on the user's machine: Win10 19045, RTX 4060, DISPLAY2 at (1920,6))
| Spike | Result | Evidence |
|-------|--------|----------|
| D — SQLite in Godot | **Pass** | `sqlite=ok title="Под игото" version=3.53.4 journal=wal` (export check stays in T6.3) |
| A1 — embed as wallpaper | **Pass** | `embed=ok layout=TopLevelWorkerW`; scene rendered behind the taskbar on DISPLAY2 only; normal wallpaper restored on exit |
| A2 — input forwarding + pop-up | **Pass** | clicks 2, wheel 3, drag 300 px, 26 events forwarded; pop-up foreground strategy `direct`; Cyrillic typed and rendered ("Под игото") |
| B — see-through | **Pass with caveat** | wallpaper visible through a 60 % tint, 3D opaque; `IDesktopWallpaper` read both monitors (Stretch). **Caveat:** 2D CanvasLayer UI was invisible in the transparent window |
| C — idle cost | **Pass** | embedded idle: CPU 0.00 %, GPU 0.00 %, 185 MB; window idle: CPU 0.00 %, GPU 0.00 %, 198 MB. Sanity check under continuous animation: GPU 15.8 %, CPU 8.4 % (counters valid) |

### Deviations from plan
- Target framework **net10.0** instead of net8.0 → ADR-005.
- Test runner: Microsoft Testing Platform (the .NET 10 SDK refuses VSTest-mode `dotnet test` with xunit.v3);
  `xunit.runner.visualstudio` / `Microsoft.NET.Test.Sdk` removed. Run tests with `dotnet test --solution LibraryDisplay.sln`.
- `Microsoft.Data.Sqlite` 11.0.0 (latest; supports net10.0) added to Core already (planned for T1.2).

### Findings to carry forward
1. **See-through + 2D UI (T5.4):** CanvasLayer content did not appear with a transparent window. Plan: in-scene UI
   (genre signs, inspect buttons, summary page) as 3D (`Label3D`/meshes/SubViewport textures), and investigate the
   canvas blend/premultiplied-alpha path for any remaining 2D overlay.
2. **Pop-up shows a taskbar button (T5.6):** make it a tool window (`WS_EX_TOOLWINDOW`) or Godot popup flags.
3. **Animation cost:** uncapped spinning used ~16 % GPU; production caps `max_fps = 60` while animating (spec §6.2).
4. **Dev runtime:** Godot editor/CLI runs use .NET 11 (host roll-forward); exports bundle .NET 10 (ADR-005).
5. Dragging on the desktop also draws Explorer's selection rectangle (expected; documented in ADR-003).

### Tech debt
- `SpikeRunner` contains throwaway UI and arg parsing → delete when `Bootstrap` lands (T2.1).
- `WallpaperHost` uses a static field for the EnumWindows callback (main-thread only) → acceptable; document or replace with GCHandle in T5.1.
- `MouseForwarder.CapturedCount` is incremented on the hook thread without synchronisation (diagnostic only).

### How to run (for the next session)
```
dotnet test --solution LibraryDisplay.sln
dotnet build game/LibraryDisplay.csproj
<Godot console exe> --headless --path game --import
<Godot console exe> --path game -- --spike=wallpaper|window|seethrough|sqlite --seconds=30
```
Godot exe on this machine: `%LOCALAPPDATA%\Microsoft\WinGet\Packages\GodotEngine.GodotEngine.Mono_Microsoft.Winget.Source_8wekyb3d8bbwe\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64_console.exe`

---

## M2 — Static scene (2026-12-04) — branch `feature/m2-scene`

Commits: `40157aa` (T2.1 Core: `DemoLibrary`, `AppArguments`, `TextContrast`, `BookcaseUnitSpec` heights; 414 tests),
`7a2875d` (Godot scene T2.1–T2.8).

### What was built (`game/scripts/`)
| Task | Code |
|------|------|
| T2.1 | `App/Bootstrap` (main-scene root; routes Display / `--screenshot` / `--spike`; catches + logs + alerts), `App/AppServices` (paths, settings, DB, demo seeding, start backup), `App/FileLogSink` (`logs\<kind>-yyyyMMdd.log`, 7 days, console echo in debug), `App/Timings` |
| T2.2 | `Scene/BookcaseNode` (one shared procedural mesh per unit: sides, crown, plinth, shelf lips, dark back panel), contact-shadow patches, `LibraryScene` lights (warm key from top-left with shadows, mood-tinted fill), `CarouselRig` camera |
| T2.3/T2.4 | `Scene/BookMeshFactory` (+ `MeshBuilder`): hardcover (rounded spine, overhanging boards), paperback, mass market, e-reader (screen on the front face), audiobook case; front cover on a hinge node; meshes shared per half-mm size bucket (62 books → 44 meshes) |
| T2.5 | `Scene/SpineCanvas` + `SpineBaker` (auto-fit title/author, contrast ink, 3 spine styles, gilt bands, headphone mark, e-reader label; PNG cache in `spines\` keyed by a hash of everything drawn), `CoverCanvas` + `CoverTextureCache` (stored image or generated cover, LRU 24), `CanvasBaker` (SubViewport rendering), `FontLibrary` |
| T2.6 | `Scene/LibraryScene` (Core layout → nodes, hidden empty genres, multi-unit genres under one `GenreSign`, empty-library message) |
| T2.7 | `CarouselRig` glide (Back/Out ≈ 0.45 s), 3D edge arrows, wheel/←→/sign clicks via our own ray-cast (`ClickTarget`) — same path will take forwarded input; `MoodController` (background, ambient, key warmth, fill tint, vignette, accent) |
| T2.8 | `Tools/ScreenshotRunner` + `tools/screenshots.ps1`: idle, closeup, multi, last, empty, glide, click-sign, mood-* → `screenshots\` + contact sheet |

### Verification
- `dotnet test`: 414 passed, 1 explicit live test skipped. Godot project builds with 0 warnings / 0 errors (`dotnet build game/LibraryDisplay.csproj`).
- All 12 screenshot scenarios render 1920×1080. First start bakes 62 spines in ≈ 4 s; warm start builds the scene in ≈ 0.4 s.
- Bulgarian titles/authors render with no tofu (closeup: "Железният светилник", "Време разделно", "Антон Дончев").
- `click-sign`: ray-cast hit the Science Fiction sign, carousel glided and settled on unit 1.
- Display `--demo --windowed` starts and logs "Display ready: 62 books in 13 bookcase units".

### Deviations
1. **Camera framing (spec §3.1):** the whole 1.7 m unit plus its sign is framed; at 16:9 this shows the neighbours
   almost fully (≈ 60 %), not ≈ 15 %. Framing 15 % of neighbours would crop the bookcase top and bottom.
2. **Fonts (spec §3.5):** Sofia Sans / PT Serif are not bundled yet (downloading needs the user's OK). `FontLibrary` uses
   them automatically once placed in `game/assets/fonts/`; until then Segoe UI and Georgia (full Cyrillic) stand in.
3. **Bootstrap** is the main scene's root node, not an autoload (same role, simpler routing).
4. **Covers:** generated/stored covers are applied only to the last book of each shelf in the centred unit ± 1
   (the only front covers visible on a shelf); far ones are released. Pulled-out books get theirs in M3.
5. **Floor:** `ShadowToOpacity` shadow-catcher showed nothing in the Compatibility renderer; replaced by soft
   contact-shadow quads (also fine for see-through).
6. **Display placement** until M5: borderless over the secondary monitor (or a 1600×900 window with `--windowed`).

### Findings for the checkpoint / later
- **Sparse shelves:** with ~11 books per genre a 5-shelf unit is mostly empty (books pack top shelf first). Full units
  (screenshot `multi`) look cozy. Options for the user: spread books over shelves, smaller units, decorations.
- Spine text is legible only in close-up at full-unit framing (≈ 0.58 px/mm on 1080p); thick spines readable.
- Ember mood pushes the wood quite orange; tune after feedback.
- Vignette is a CanvasLayer → will vanish in see-through windows (M0 finding 1); move into 3D in T5.4.
- `dotnet=11.0.0` in logs: dev runs roll forward to .NET 11 (finding 4 above).

### Tech debt
- `SpikeRunner` kept for M5 comparisons (`--spike=` still routed); delete in M5.
- Mood light warmth table lives in `MoodController` (render detail, not in `Mood`).

### How to run
```
dotnet test
dotnet build game/LibraryDisplay.csproj
<Godot console exe> --path game -- --demo --windowed          # the Display with the sample library
.\tools\screenshots.ps1                                        # review set → screenshots\contact-sheet.png
```

## M2 checkpoint changes (T2.9–T2.12) — 2026-12-04

User feedback on the M2 screenshots: spread books over the shelves, add decorations, allow manual sorting, make
titles readable, click a bookcase to focus on it. Decisions recorded in spec §12.

### Built
- **Core:** `ShelfLayout.Spread` (last unit balanced over all shelves, full units packed, odd shelves right-aligned),
  `Arrange` (owner's slots, overflow pushes on), `ComputeLibrary(…, slots, decorate)`; `ManualArrangement`
  (`FromPlacements`, `Move`, `InsertionIndex`, `SlotOf`, `SameAs`); `DecorationPlanner` (deterministic SplitMix64 per
  genre/unit/shelf, ≤ 1 lamp per unit, no kind twice on a shelf); `BookcaseUnitSpec.ShelfAt`, `CarouselModel.UnitAt`;
  migration v2 (`genres.order_mode`, `shelf_positions` with change-count triggers); `ShelfOrderRepository`;
  `AppSettings.ShowDecorations` (default on). Tests: 456 passing.
- **Scene:** `DecorationModels` (primitives merged per material via SurfaceTool, cached per kind × variant; brick
  figures on the 8 mm stud grid shown 1.5×, only uncovered studs emitted); lamps carry a short unshadowed downlight
  (an omni light leaked through the shelf boards). `CarouselRig` focus pose (fills the width + 35 mm, ≈ 1.8 shelves
  visible, wheel = one shelf pitch, clamped from floor to sign), pose tween, `HudButton` (camera-fixed 3D buttons:
  "All bookcases", "Sort by colour"). `LibraryScene`: math picking on the spine plane (no colliders per book), drag
  state machine (6 px threshold, book lifts 7 cm, drop marker, edge auto-scroll), save + `Relayout` (nodes reused,
  books tween; bookcases/signs rebuilt only if a genre's unit count changed). Spines: title uses 80 % of the spine,
  keeps the author only down to 85 % size, shrinks alone to 55 % before ellipsis, soft halo; cache version 2.
- **Screenshots:** `focus`, `focus-low`, `click-focus`, `drag-hold`, `drag` (drag scenarios use their own data root
  and reset manual orders first). `screenshots.ps1` took only the first name; fixed with ValueFromRemainingArguments.

### Notes
- The Display writes `shelf_positions`, which bumps `change_count`; when the Display starts watching the change count
  for Manager edits (M4/M5) it must ignore its own writes.
- Covers still go to the last book of each shelf; on right-aligned shelves that book's front faces the side panel.
  Harmless (cloth cover shows), tidy in M3 when covers are reworked for pull-out.
- Plain click on a book in the focus view does nothing yet; pull-out is T3.2.

