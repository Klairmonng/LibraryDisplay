# Principal Architect — library-display (v1)

**Date:** 2026-12-04 · **Phase:** 2 (Design) · **ADRs:** 001, 002, 003, 004 · **Spec:** `.10x/specs/2026-12-04-library-display-design.md`

## 1. Components and boundaries

### Core — `src/LibraryDisplay.Core` (no Godot reference; ADR-002)
| Namespace | Responsibility | Key types |
|-----------|----------------|-----------|
| `Domain` | Book/genre/mood model, units in **millimetres** | `Book`, `BookFormat`, `Genre`, `Mood`, `BackgroundStyle`, `Rgb` |
| `Storage` | SQLite access, migrations, backups | `LibraryDatabase`, `BookRepository`, `GenreRepository`, `BackupService` |
| `Metadata` | Providers + normalisation | `IMetadataProvider`, `OpenLibraryProvider`, `GoogleBooksProvider`, `MetadataAggregator`, `FormatNormalizer`, `IsbnParser`, `DimensionParser`, `SummaryShortener`, `GenreSuggester`, `HtmlText` |
| `Colors` | OKLab/OKLCH, spine colour, rainbow order | `ColorSpaces`, `SpineColorExtractor` (RGBA buffer in), `RainbowOrder` |
| `Layout` | Book sizes, shelf packing, carousel positions | `BookGeometry`, `ShelfLayout`, `BookcaseUnitSpec`, `CarouselModel` |
| `Search` | Folding, transliteration, ranking, travel plan | `TextFolding`, `Transliterator`, `LibrarySearch`, `TravelPlanner` |
| `Settings` | settings.json + secret protection | `AppSettings`, `SettingsStore`, `ISecretProtector` (DPAPI impl) |
| `Ipc` | Pipe naming + message contracts | `PipeNames`, `IpcMessage` |
| `Infrastructure` | Paths, clock, logging abstractions | `AppPaths` (root overridable), `TimeProvider`, `ILogger<T>` |

### Godot layer — `game/` (thin adapters over Core; ADR-001)
| Area | Responsibility | Key nodes/classes |
|------|----------------|-------------------|
| `App` | Entry, argument routing (`display`/`--manager`/`--search`/`--screenshot`), DI-lite service locator, logging sink | `Bootstrap` (autoload), `AppServices`, `FileLogSink` |
| `Scene` | 3D library | `LibraryScene`, `CarouselRig`, `BookcaseNode`, `BookNode`, `BookMeshFactory`, `SpineBaker`, `CoverTextureCache`, `PageRenderer`, `MoodController`, `GenreSign` |
| `Interaction` | State machine + unified input | `InteractionController`, `SceneInput`, `InspectPanel`, `TravelDirector` |
| `Search` | Pop-up window | `SearchPopup` |
| `Desktop` | Win32 interop (ADR-003) | `Native/*` (LibraryImport), `WallpaperHost`, `MouseForwarder`, `MonitorService`, `PauseMonitor`, `HotkeyService`, `WallpaperImageSource`, `StartupRegistration`, `TrayController`, `PipeServer`, `PipeClient` |
| `Manager` | Manager window screens | `ManagerRoot`, `SearchPage`, `FormatEditionPage`, `ConfirmPage`, `ManualEntryPage`, `LibraryListPage`, `GenresPage`, `SettingsPage`, `ImageImport` |
| `Tools` | Visual QA | `ScreenshotRunner`, demo library seeder |

**Rule:** Godot code never contains business rules (ordering, matching, sizing, parsing); it asks Core and renders the answer.

## 2. Key data flows
1. **Display start:** Bootstrap → `AppPaths`/settings → `LibraryDatabase.Open` (migrate, backup) → load books+genres
   (thread pool) → `ShelfLayout.Compute` + `CarouselModel` → build scene (meshes, baked spines from cache) → place
   window (`WallpaperHost` or window mode) → start `MouseForwarder`, `PauseMonitor`, `PipeServer`, `HotkeyService`, tray → fade in.
2. **Add book (Manager):** query → `MetadataAggregator.SearchAsync` → pick work → `GetEditionsAsync` →
   `FormatNormalizer` filters → pick cover → download → `ImageImport` (validate, decode, re-encode, RGBA) →
   `SpineColorExtractor`, `GenreSuggester`, `SummaryShortener`, `BookGeometry` → user confirms → transaction insert
   → `PipeClient.Send(library-changed added)`.
3. **Display on `library-changed`:** pipe thread enqueues → main thread drains → reload changed rows → recompute
   layout for the affected genre → animate new/moved books into slots (glide to genre for `added`).
4. **Click → inspect → open:** `SceneInput` (Godot input or forwarded) → raycast → `InteractionController` drives
   Tweens on `BookNode` (pull out, turn, hinge) → `PageRenderer` renders summary to a texture on demand.
5. **Search → travel:** `SearchPopup` → `LibrarySearch.Query` → pick → `TravelPlanner.Plan(current, target)` →
   `TravelDirector` executes glide or rush (camera only; bookcases keep their size), then hands to `InteractionController` (auto pull-out).

## 3. Threading model
- **Godot main thread** owns all nodes. Background work (HTTP, DB, image decode) runs on the thread pool and returns
  via `Callable.From(...).CallDeferred()`.
- **Mouse hook thread** and **pipe server thread** only enqueue into `ConcurrentQueue`s, drained in `_Process`.
- DB transactions are short; one connection per operation (pooled), WAL allows a reader while the other process writes.

## 4. Failure modes
| Failure | Detection | Response |
|---------|-----------|----------|
| Embedding fails / shell layout unknown | No WorkerW found or `SetParent` error | Window mode + tray notice + log |
| Forwarded input stops (hook timed out) | Hook heartbeat (no events while cursor moves over our monitor for 10 s) | Re-install hook once; then log + tray notice |
| Display crashes | — | Manager unaffected; DB consistent (transactions); next start restores |
| DB locked | `SQLITE_BUSY` after busy timeout | Message, retry button, no data loss |
| DB corrupt | `PRAGMA quick_check` on open fails | Offer restore newest backup; bad file renamed |
| Provider down / quota | HTTP errors/timeouts/403/429 | Clear message; manual entry offered |
| Cover invalid | Validation in `ImageImport` | Rejected; generated cover available |
| Monitor missing | `MonitorService` on start/config change | Primary monitor; move back when it returns |
| Native SQLite lib missing in export | Startup exception | Caught in Bootstrap, logged, fatal dialog (M0 verifies packaging) |

## 5. Trade-offs accepted
- Simplicity over generality: one user, one machine, no sync; Win32-specific desktop code.
- Pop-up search uses a second native window (risk covered by spike A; fallback defined).
- Scene units: metres in Godot, millimetres in Core; conversion only in `BookGeometry` → scene adapter.
