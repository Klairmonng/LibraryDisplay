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
