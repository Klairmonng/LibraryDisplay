# History
(newest first)

## 2026-12-06: Bulk CSV Import, Hybrid To Be Read & Visual Quality Top-3 Pass
- Did (Core — Hybrid TBR & CSV Import): added `ReadingStatus` (`Owned`/`ToBeRead`), `Book.ReadingStatus`, DB migration v4 (`books.reading_status` + index), `BookRepository.InsertMany` (single SQLite transaction), `SetReadingStatus`, and `GetNeedingEnrichment` (respecting `summary_manual`); added `VirtualGenres.ToBeRead` (`-1`), virtual TBR bookcase in `ShelfLayout.ComputeLibrary` preserving real genre, `ShelfLayout.SectionGenreIdOf`, TBR search & `SummaryPage` badge, `LibraryReloadedMessage`, `ManagerSection.Import`, bounded caches in `ProviderHttp` & `CoverDownloader`, and `Import/{CsvReader,CsvImportModels,CsvImportParser,CsvBulkImporter,EnrichmentService}.cs` supporting Goodreads (incl. `="..."` ISBNs), StoryGraph, Calibre, and generic CSV with preview, shelf/duplicate filters, and resumable background enrichment. +42 Core tests (incl. Cyrillic).
- Did (Godot Visual Quality + Blender 5.2 Book GLBs): authored all 5 book formats as sculpted Blender 5.2.3 LTS GLBs (`tools/blender/build_books.py` → `game/assets/models/books/{hardcover,paperback,mass_market,ebook,audiobook}.glb`: bevelled hardcover boards, smooth curved spine with French-joint hinge grooves, woven headbands/tailbands, sealed overhangs/spine walls; smoothly curved paperback/mass-market spines with rounded fore-edge corners; rounded ergonomic Kindle slate with raised bezel lip & power button; chamfered Audiobook jewel case with twin hinge knuckles & circular CD-hub rosette) and replaced procedural generation in `BookMeshFactory.cs` with cached GLB template loading (`PackedScene` + `GltfDocument` fallback) and 3-zone (9-slice) vertex/normal/tangent fitting; added procedural Sobel `WoodNormal`/`ClothNormal` maps (`0.10`/`0.12`) & striated `PageEdges` across 5 format-biased page tints (`SceneMaterials.PagesFor`), on-demand Cyrillic `BackCoverCanvas` (2.0 px/mm, blurb/colophon, EAN-13 barcode, 8-slot LRU), 5 Cyrillic `FontVariation`s + 6 spine typography templates (`SpineBaker` v3), mood-tuned `ProceduralSkyMaterial` IBL + `RimLight` + ACES + subtle glow + FXAA, and solid-room gradient/wall-wash/plaster-grain `BackdropController` shader.
- Did (Manager & Display wiring): added `ImportCsvPage` (file picker + drag-drop `.csv`, live preview/shelf filters, single-transaction import, always-visible resumable enrichment with immediate `Preview.Dispose()` and batched `LibraryReloadedMessage`), `ReadingStatus` in `ConfirmPage` & `LibraryListPage` (filter + column + quick toggle), virtual TBR handling & unambiguous `StartToBeRead` in `LibraryScene`/`DisplayLink`, windowed Display spine baking & eviction (`|unit - current| <= 2`, evict `> 3`) with `BookNode.ClearSpineTexture`, scenarios `inspect-back`, `inspect-paperback`, `tbr`, `manager-import`, and updated `README.md` + `docs/commands.md`.
- Did (Review + Polish): visual inspection caught blown-white lit front inner endpaper on open books (reverted front inner face to unshaded `Endpaper`), overly strong wood normal ridges (dialed `0.35 → 0.10`), and 2× MSAA pushing working set to 302–314 MB (switched to FXAA → 298–300 MB / textures 59–69 MB). Independent reviewer caught `CoverTextureCache` eviction/dedupe leaks, async `_disposed` races in `LibraryScene`/`ManagerRoot`, stale snapshot & missing log in `EnrichmentService`, `summary_manual` in `GetNeedingEnrichment`, empty `SelectedShelves` semantics, and Manager `Swatch`/`ConfirmPage` `Image` disposal — all fixed.
- Verified: `dotnet build` & `dotnet build game/LibraryDisplay.csproj` 0 warnings/0 errors; `dotnet test` 839 total (838 passed, 1 explicit skip); 19 screenshots verified visually; working set 298–300 MB (< 300 MB), 0 exit leaks.
- Decided: keep front cover inner face on unshaded `Endpaper` (faces key light head-on when open) while back-board overhang & inner spine backing use `EndpaperLit` (stays naturally shaded on shelves); use FXAA over 2× MSAA to hold the 300 MB RAM budget.

## 2026-12-06: M7 Bookcase Styles & Shelf Customisation (T7.1–T7.6)
- Did (P1 Core): added `BookcaseStyle` (`Auto`, `ClassicOak`, `DarkStudy`, `Gothic`, `SciFi`, `Modern`) + EN/BG genre auto-mapping via `TextFolding.Fold` (`Domain/BookcaseStyle.cs`), `Genre.Style`, `ShelfOptions.cs` (`ShelfAlignment`, `ShelfFillMode`, `ShelfSortOrder`, `SortDirection`, `[Flags] DecorationCategories`, `ShelfLayoutOptions`), `AppSettings` fields + `ToLayoutOptions()` + `Normalized()`, `ShelfLayout` alignments/sorting/fill modes + `GenreSection.ResolvedStyle`, style-weighted + category-filtered + dual-side (centered) `DecorationPlanner`, migration v3 (`genres.bookcase_style`), `GenreRepository.SetStyle`, and `LibraryEditor.ShelfOrder`. +72 Core tests.
- Did (P2 Scene + Blender GLBs): authored 5 high-detail beveled/sculpted bookcase GLBs plus a bevelled `sign_plaque.glb` in Blender 5.2.3 LTS (`tools/blender/build_bookcases.py` → `game/assets/models/bookcases/*.glb` + `.glb.import`); replaced procedural geometry in `BookcaseNode.cs` and `GenreSign.cs` with cached GLB loading (`PackedScene` + `GltfDocument` fallback, surface binding by material name); fixed jagged sign text by enabling font mipmaps (`FontLibrary.cs`) and switching `GenreSign` `Label3D` from 1-bit `AlphaCut.Discard` to smooth `AlphaCut.Disabled` + `LinearWithMipmapsAnisotropic`; added cached per-style `BookcasePalette` (`SceneMaterials.cs`), style-matched `Bookend` models (`DecorationModels.cs`), softened Ember key/ambient warmth (`MoodController.cs`), `LibraryScene` mesh caching + dynamic `_sortButton` text, and `DisplayLink` rebuild triggers.
- Did (P3 Manager): added "Shelves & Bookcases" section + 5 decoration category checkboxes under Look (`SettingsPage.cs`), and per-genre Bookcase style selector (works for `Other` too, preserves unsaved name/keywords) + "Reset manual order" button (`GenresPage.cs`).
- Did (P4 Scenarios & Docs): added `ScreenshotScenario.AdjustSettings` + 9 scenarios (`style-*`, `align-*`, `sort-title`) in `ScreenshotRunner.cs`/`Bootstrap.cs`, updated `README.md` and `docs/commands.md`.
- Did (P5 Review + Fixes): fresh reviewer caught DarkStudy cornice intruding into shelf 0 clear height, DarkStudy/Gothic cornice side overhangs z-fighting across multi-unit genres, `GenresPage` style change wiping unsaved name/keywords, empty-library style fallback, and LF line endings on 2 new Core files — all fixed and re-verified.
- Verified: `dotnet build` + `dotnet build game/LibraryDisplay.csproj` 0 warnings/0 errors; `dotnet test` 797 total (796 passed, 1 explicit skip); screenshots clean (`contact-sheet.png`, `focus.png`, `closeup.png`, all 5 `style-*`, `align-*`, `multi`, Manager pages); working set 278–286 MB (< 300 MB); 0 exit leaks. Committed, pushed, and PR opened into `dev` from `feature/m7-bookcase-styles`.
- Decided: keep `GlobalBookcaseStyle` default `Auto` (per-genre style resolved in Core) and keep procedural meshes behind `BookcaseStyle` so future Blender glTF replacements drop in without changing Core/DB/Manager.

## 2026-12-06: Tray menu items, double-click, Manager close on quit
- Did: moved `ManagerSection` to Core `Infrastructure/AppArguments.cs` with `--section <add|library|genres|settings>` and `ManagerArguments(section)`; added `PipeNames.ManagerPipeName`, `ShowManagerSectionMessage`, `CloseManagerMessage` (`Ipc/IpcMessage.cs`), and `DoubleClickTracker` (`Infrastructure/DoubleClickTracker.cs`).
- Did: replaced tray's "Add or edit books…" with "Add a book…", "Manager…", "Settings…"; switched `TrayMenu.cs` to `PreferNativeMenu` + `StatusIndicator.Pressed` so right-click opens the native Windows menu and left double-click opens Manager (Library).
- Did: added `Manager/ManagerLink.cs` + `ManagerInstance.IsRunning`/`TryShowSectionAsync`/`TryCloseAsync`; tray clicks and second launches switch/focus a running Manager live; quitting Display (tray Quit or window close) closes any running Manager cleanly.
- Did: updated `README.md` and `docs/commands.md`; 725 tests (724 passed, 1 explicit skip), Godot build 0 warnings, `manager`/`manager-library`/`manager-settings` screenshots clean with 0 exit leaks; user tested tray items manually.
- Decided: keep one Manager window switching sections over a per-user pipe instead of separate little windows, because Add and Settings are full scrollable pages and extra Godot processes cost ~200 MB RAM each (and Display must stay under 300 MB).
- Learned: Godot's `StatusIndicator.Pressed` is not emitted when `StatusIndicator.Menu` is bound; use `PopupMenu.PreferNativeMenu = true` + `Popup(...)` on right-click to keep the native menu while handling left double-clicks.
- Learned: `tools/package.ps1` fails removing `dist\LibraryDisplay\...\clrjit.dll` if a Manager or Display exported from `dist\` is still running.

## 2026-12-06: PR #11 merged; branch naming corrected
- Did: 5 commits + merge of `dev` (state-file conflicts: kept M4/M5 verdicts from dev and follow-up results) → PR #11 into `dev`, merged by the user (3142049); remote branch auto-deleted.
- Decided (user): follow the branch convention; PR #9 and #11 went out from the app's `claude/*` worktree branches by mistake. Worktree now on `feature/tray-menu-items` off `dev` 3142049.
- Learned: GitHub cannot change a PR's head branch; a rename means a new PR.

## 2026-12-06: M6 follow-up: D3 memory, D5–D7, Manager leaks
- Did: D3 Display memory 347–376 → 276–287 MB dev build, 260–268 MB exported (budget 300 MB): decoration primitive meshes freed after copying (`Scene/DecorationModels.cs`, ~50 MB); `using var` for temporary `Image`s (`SpineBaker`, `CoverTextureCache`, `CanvasBaker`, `PageRenderer`, `ProceduralTextures`, `TrayMenu`, `WallpaperImageLoader`); wallpaper texture without mipmaps, freed on leave/exit (`BackdropController`); summary page texture/material freed on put back (`BookNode`, `InteractionController`); one genre-sign font size (`GenreSign`); `App/MemoryReport.cs` logs memory after each scene build.
- Did: covers only on the book whose front faces open space: Core `ShelfLayout.FrontCoverFacingOpenSpace` (+7 tests) used by `LibraryScene.RefreshCoversAsync`. The old pick filtered before grouping, so every settle covered one more book per shelf. Idle textures 70 → 64 MB.
- Did: D5 ISBN author from the edition's `authors[].key` (max 5 lookups) or the work (`OpenLibraryProvider.cs`, 6 fixture tests); D6 `travel` shot at `TravelPlanner.RushSeconds / 2`; D7 `tools/screenshots.ps1` stops with "No screenshots made (failed: …)" and exit 1 at 0 PNGs.
- Did: Manager exit leaks: `ThumbnailLoader` is `IDisposable`, `ManagerContext.Dispose` calls it, `ManagerRoot.FreeDetachedPages` frees pages out of the tree. Before: 31 GL textures, 500 ObjectDB instances leaked at exit; after: none.
- Did: QA report §7, `.10x/status.md`, `.10x/handoff.md`. 693 tests (1 explicit skip), Godot build 0 warnings. Antigravity reviewed the whole diff: no blocking findings.
- Decided: `ThumbnailLoader._gate` is not disposed, because in-flight loads still release it (disposing it needed swallowed ObjectDisposedExceptions) and a SemaphoreSlim holds no handle unless AvailableWaitHandle is used.
- Decided: memory figures come from `System.Diagnostics.Process`, not a `GetProcessMemoryInfo` EX2 P/Invoke, because EX2 needs Win10 22H2+ and a throw there would abort the scene build.
- Tried, didn't work: GC tuning (gen0 size 4 MB, non-concurrent GC): no working-set gain.
- Learned: a Godot RefCounted wrapper (Image, Mesh, Texture) keeps its native object alive until the GC finalizes it, which may never happen with a small .NET heap.
- Learned: in `_ExitTree` the children have already left the tree (`IsInsideTree()` is false), so find detached nodes with `GetParent() is null`. `ManagerRoot.Push` detaches the page below without freeing it.
- Learned: the screenshot runner creates missing output folders; a name Windows rejects (`bad?name`) forces a failed save.
- Learned: `SourceEncodingTests` misses a single mojibake pair (`В§9` in the `ScreenshotRunner.cs` doc comment).

## 2026-12-06: M4/M5 checkpoints passed
- Decided (user): M4 complete; M5 complete (Start with Windows and lock pause not tried yet, stay on the QA checklist).
- Feedback: tray menu should have its own Manager / Settings item instead of only "Add or edit books…" → todo.

## 2026-12-06: T6.1 committed, pushed, PR #9 into dev
- Did: commits 24e05a2 (fix(qa) screenshot titles + encoding guard), 9a2fd71 (feat(manager) text and button size), 97b7c84 (docs(qa) report + state) on `claude/m6-qa-8ee8b1`; pushed; PR https://github.com/Klairmonng/LibraryDisplay/pull/9 (base `dev`).
- Learned: `game/assets/icon.png.import` churns on export (`tools/package.ps1`); revert it with `git checkout --` before committing.

## 2026-12-06: M6 T6.1 QA pass + Manager size setting
- Did: QA report `.10x/decisions/qa/library-display.md` (tests, 44 screenshots, idle cost, exported-build smoke, defects, user checklist).
- Did: fixed D1: Cyrillic titles in `game/scripts/Tools/ScreenshotRunner.cs` were mojibake since 51816b1, so hover/pull-mid crashed and inspect/open/open-audio rendered no book; missing demo book now throws; guard test `src/LibraryDisplay.Core.Tests/Repository/SourceEncodingTests.cs`.
- Did: user request: Manager text size. Core `Settings/ManagerScale.cs` + `AppSettings.ManagerScalePercent` (null = automatic); `Manager/ManagerWindow.cs` (place/rescale via `ContentScaleFactor`); Settings → Manager → Text and button size; `MonitorList.SystemDpi()` (`GetDpiForSystem`); docs/commands.md. 680 tests (679 + 1 skip).
- Did: removed stale "arrive with M5" sentence from Settings → Desktop.
- Measured: idle 0.00 % CPU / 0.00 % GPU in window, wallpaper and exported runs; working set 347–376 MB (budget < 300 MB → open).
- Verified (exported exe): SQLite native loads, wallpaper embed + click forwarding, Ctrl+Alt+F, Manager start, Manager → Display pipe (4 real saves delivered), watchdog exits after kill.
- Decided: Manager size automatic = system DPI / 96, because a system-DPI-aware window is laid out for the main monitor and Windows rescales it on others (checked on DISPLAY2).
- Decided: no commits without the user's OK (global rule), even as a side session.
- Tried, didn't work: computer-use on the Display/Manager: request_access cannot grant a non-installed app → tray menu clicks left to the user's checklist.
- Learned: a Godot window started minimized (Start-Process -WindowStyle Minimized, or launched from a hidden shell) grows to 16420/32839 px tall when another program restores and SetWindowPos-es it; normal starts are fine.
- Learned: `screenshots.ps1` contact sheet throws when every scenario failed (0 PNGs); Write-Error under Stop aborts the caller's later commands.
- Learned: Wallpaper Engine runs on DISPLAY2 on this PC, so wallpaper mode is hidden there (logged warning).

## 2026-12-06: Next step = M6; T6.2 security review and fixes, spike harness removed
- Did: council with Antigravity on "what's next" → M6 in two PRs (PR1 security + cleanup, PR2 QA); plan `.council/PLAN-m6-security-cleanup.md` (`.council/` now git-ignored).
- Did: Core `Editing/ImageHeader.cs` (PNG IHDR, JPEG SOFn walk, WebP VP8/VP8L/VP8X) + `CoverRules.CheckHeader`/`DamagedMessage`; `ImageImport.Decode` checks before decoding; 7 image fixtures written by Godot's encoders in `Core.Tests/Fixtures/Images/`.
- Did: `AppPaths.CoverPath` (plain names only) used by `LibraryEditor` and `CoverTextureCache`.
- Did: removed `SpikeRunner`, `spike.tscn`, `AppMode.Spike`, `MouseForwarder.CapturedCount`; `tools/spike/*.ps1` kept.
- Did: security report `.10x/decisions/security/library-display.md` (reviewed by Antigravity); user's future visual-quality notes in todo.md. 663 tests.
- Decided: no SSRF private-IP blocking for pasted cover addresses (no server; LAN covers legit). Watchdog AV risk accepted until reported.
- Decided: installer install/reboot/lock tests go on the user's checklist (outside the project folder).
- Learned: image size was only checked after a full Godot decode; thumbnails never; a 10 MB file can declare gigabytes of pixels.
- Learned: `tools/screenshots.ps1` manager scenarios hit live Open Library: a cheap end-to-end check of thumbnail decoding.

## 2026-12-05: M5 desktop integration and installer (PR #6, v0.5.0)
- Did: Core `PauseRules`, `WallpaperFit`, `StartupRegistration`, `AppArguments.ManagerArguments` (613 tests); Godot `TrayMenu`, `PauseController`, `BackdropController` see-through (window alpha / drawn Windows wallpaper), start-with-Windows sync. Commits 05117ad, 7ad12f6.
- Did: `game/export_presets.cfg`, `tools/package.ps1 [-Install|-Installer]`, `tools/make-icon.ps1`, `installer/LibraryDisplay.iss` (per-user Inno Setup). Commits 4fcf156, 2522762; release v0.5.0.
- Not verified hands-on then: lock-screen pause, reboot with Start with Windows, installed shortcuts.

## 2026-12-05: Docs, wallpaper mode, global hotkey, restore watchdog
- Did: README + `docs/{setup,google-books-key,commands}.md`. Commit 6c42457.
- Did: wallpaper mode in the Display: Core `Infrastructure/DisplayPlacement.cs` (`--windowed` > `--wallpaper` > Settings mode), `Desktop/WallpaperSession.cs` (embed, mouse replay, Ctrl+C), `Desktop/Native/PhysicalPixels.cs`, `Bootstrap.PlaceAsync`; `tools/restore-wallpaper.ps1`. Commits 17fd27e, f011c86.
- Did: global find-a-book hotkey: Core `Infrastructure/Hotkey.cs` (+tests), `Desktop/HotkeyService.cs`, `App/SearchHotkey.cs`, `SearchPopup.SetDesktopMode`. Commit 64f6a45.
- Did: `Desktop/WallpaperWatchdog.cs`, hidden WMI-created watcher that repaints the wallpaper when the Display exits. Commit e2a1a4c.
- Decided: physical pixels for all desktop interop because Godot is system-DPI-aware and this PC mixes 200 % and 100 % monitors.
- Decided: in wallpaper mode the search pop-up is non-transient + always-on-top and gets the foreground via `ForegroundHelper`.
- Tried, didn't work: first embed landed off-screen at (7680,1178 3840x2160), the DPI-virtualised rect.
- Tried, didn't work: Ctrl+C clean-exit handler never runs: Godot's `_console.exe` puts Godot in a kill-on-close job object (strings show CreateJobObject/AssignProcessToJobObject).
- Learned: Wallpaper Engine (`WPEDesktopDX11Window`, layered + NOREDIRECTIONBITMAP) in the same WorkerW is composed above our non-layered child whatever the z-order: the library flashes then vanishes.
- Learned: the console exe spawns the real Godot exe as a child; probe the child PID for windows.

## 2026-12-05: M4 Manager built (T4.1–T4.7)
- Did: Core `src/LibraryDisplay.Core/Editing/{BookDraft,CoverChoices,CoverRules,CoverDownloader,LibraryFilter,GenreRules,LibraryEditor}.cs`, `Ipc/{PipeClient,PipeServer}.cs`, `GenresChangedMessage`; 557 tests.
- Did: Godot `game/scripts/Manager/*` (ManagerRoot, Search/FormatEdition/Confirm/LibraryList/Genres/Settings pages, ImageImport, ThumbnailLoader, Ui, ManagerTheme), `App/DisplayLink.cs`, `Desktop/{MonitorList,ManagerInstance}.cs`, `Tools/ManagerScreenshotRunner.cs`. Commits 4fa86ad, d172812, f35ae4d + polish.
- Decided: one ConfirmPage for catalogue add, manual entry and edit, so validation and cover handling exist once.
- Decided: Display queues pipe messages and applies them only when idle (no book out, trip, drag or search); mood changes apply in place, other changes rebuild on the current genre (new book: its genre).
- Decided: cover grid ranks the work's own title + preferred language first (Cyrillic title → bg), so "O Hobbit"/"Der Hobbit" sink.
- Tried, didn't work: OptionButton item id -1 for "All…" → Godot treats -1 as auto-assign; sentinel 1000.
- Learned: `PipeClient` must treat IOException ("pipe is being closed") as not delivered; tests wait on a `connected` task instead of timing.
- Learned: `dotnet test --nologo` fails under Microsoft Testing Platform.

## 2026-12-05: M3 interaction, search and travel built
- Did: Core `src/LibraryDisplay.Core/Interaction/{InteractionMachine,InspectTurn,SummaryPage}.cs` + `Core.Tests/Interaction/InteractionTests.cs` (479 tests).
- Did: Godot `game/scripts/Interaction/{InteractionController,TravelDirector}.cs`, `Search/SearchPopup.cs`, `Scene/{OutlineGlow,PageRenderer}.cs`; hooks in `LibraryScene` (hover, inspect press, search, travel), `CarouselRig` (Locked, ShowHeight, SetTravelX/FinishTravel, HudHalfExtents), `BookNode` (glow, hinge, page), `HudButton` (SetText, BottomRight/Free).
- Did: 10 new screenshot scenarios (hover … travel-arrive); PR #3 into dev. Commits 1fda9dc, d0581b9, + fix commit.
- Decided: poses are a pure function of one progress value, so put back = pull-out reversed from wherever the book is (incl. turned/open).
- Decided: summary page and endpaper unshaded, because the held book faces the key light head-on and lit cream went blown white.
- Decided: dimming = a translucent quad on the camera just in front of the shelves (held book stays undimmed); carousel HUD hidden while a book is out (`Rig.Locked`).
- Decided (user): far search trips no longer collapse bookcases into slivers ("mushed accordion"); `TravelKind.Rush` = 1.0 s ease-in-out camera sweep, bookcases keep their size; spec §3.8 amended.
- Decided: global.json `10.0.100` + latestFeature, because this machine only has SDK 10.0.201.
- Tried, didn't work: popup `AlwaysOnTop` + `Transient` → Godot error "on top can't become transient"; kept Transient (owned, no taskbar button).
- Tried, didn't work: ItemList with "\n" item text rendered on one line → custom PanelContainer rows.
- Learned: soft-cover body +X face and hardcover page-block +X were omitted → open books were see-through; now rendered (audiobook tray uses Device material).
- Learned: `screenshots.ps1` under `$ErrorActionPreference=Stop` died on any Godot stderr line → Continue around the call.
- Learned: this machine (Windows 10 Education, RTX 4060 Ti) needed Godot via `winget install GodotEngine.GodotEngine.Mono --version 4.7.2`; same path as CLAUDE.md.

## 2026-12-04: M2 checkpoint feedback implemented (T2.9–T2.12)
- Did: Core `ShelfLayout.Spread/Arrange`, `ManualArrangement`, `DecorationPlanner` (`Layout/Decorations.cs`), migration v2 + `Storage/ShelfOrderRepository.cs`, `ShelfAt`/`UnitAt`/`InsertionIndex`; 456 tests. Commits `feac9fa`, `4a359a0`, `50d2fbe`.
- Did: scene `DecorationModels.cs`, `HudButton.cs`, focus view in `CarouselRig.cs`, picking/drag/relayout in `LibraryScene.cs`, bigger spine text in `SpineCanvas.cs` (cache v2); scenarios focus, focus-low, click-focus, drag-hold, drag. Commits `4387b87`, `1bce6a7`.
- Decided: pick books by ray ∩ spine plane + Core rules, not a collider per book, because it is cheaper and keeps rules in Core.
- Decided: drop = freeze on-screen arrangement (`FromPlacements`) → `Move` → `SaveGenre`, so rainbow and manual genres use one path.
- Decided: brick figures built on the real 8 mm grid, shown 1.5× (Core footprints 80/80/80/105 mm), because real scale read as specks.
- Tried, didn't work: lamp OmniLight lit shelves above/below through boards → short SpotLight3D pointing down. Lit shade material washed to white → unshaded warm shade.
- Learned: `screenshots.ps1` with `[string[]]` bound only the first name → `ValueFromRemainingArguments`.
- Learned: drag scenarios write a manual order → own data root `%TEMP%\LibraryDisplay-screenshots\drag`, reset at start.
- Learned: Display writes to `shelf_positions` bump `change_count`; a future change watcher must ignore its own writes.

## 2026-12-04: M2 static 3D scene built, checkpoint pending
- Did: merged PR #1 (M1) into `dev`; branch `feature/m2-scene`. Commits `40157aa` (Core: DemoLibrary, AppArguments, TextContrast, BookcaseUnitSpec heights; 414 tests), `7a2875d` (Godot scene), `6f4a407` (.10x state).
- Did: `game/scripts/App/*` (Bootstrap routing, AppServices, FileLogSink), `game/scripts/Scene/*` (procedural bookcase, 5 book formats with hinged covers, spine baking + PNG cache, generated covers, carousel glide + arrows/wheel/keys/sign clicks via own ray-cast, moods + vignette), `Tools/ScreenshotRunner.cs`, `tools/screenshots.ps1`.
- Decided: frame the whole 1.7 m unit + sign (neighbours ~60 % visible, not 15 %), because 15 % would crop the bookcase at 16:9.
- Decided: Windows fonts (Segoe UI/Georgia) until the user OKs downloading Sofia Sans/PT Serif; `FontLibrary` picks bundled files from `game/assets/fonts/` automatically.
- Decided: covers only on shelf-end books in centred unit ±1 (released when far), to keep VRAM low.
- Tried, didn't work: `ShadowToOpacity` shadow-catcher floor shows nothing in Compatibility → soft contact-shadow quads.
- Tried, didn't work: `CanvasBaker` restoring low-processor mode from project settings hung screenshot mode (no frames drawn) → restore the previous value.
- Learned: `[InlineData(new[]{...})]` is CS0182 → `params string[]` with constant args.
- Learned: first start bakes 62 spines ≈ 4 s, warm start ≈ 0.4 s; Cyrillic spines render without tofu; dev runs report .NET 11 runtime (roll-forward).
- Learned: Pillow not installed; contact sheets via PowerShell System.Drawing.
- Open: genres with ~11 books leave a 5-shelf unit mostly empty (looks bare); Ember mood very orange.

## 2026-12-04: M1 Core library built and tested
- Did: pushed repo to private GitHub `Klairmonng/libraryDisplay`; branches `main` ← `dev` ← `feature/m1-core` (user's rule: feature branches off dev).
- Did: all of M1 (T1.1–T1.10) in `src/LibraryDisplay.Core/{Domain,Colors,Settings,Storage,Metadata,Layout,Search,Ipc}`; 390 tests green; Godot project still builds.
- Decided: `meta.change_count` table + triggers so backups only run when data changed; trigger protects the Other genre, because mtime checks are unreliable with WAL.
- Decided: Google Books volume = work = edition, format unknown; Cyrillic queries list Google first, because Google covers Bulgarian books better.
- Tried, didn't work: `Utf8JsonReader`+`ParseValue` for IPC accepted trailing junk → use `JsonDocument.Parse` on the whole line.
- Tried, didn't work: backup names sorted with extension (`-1.db` < `.db`) → sort by name without extension.
- Learned: Open Library lists sizes in any order (`22.86 x 1.83 x 15.24 centimeters`) → DimensionParser sorts numbers.
- Learned: OL `/isbn/` can redirect to an unrelated imported record for unknown ISBNs → verify ISBN match. OL editions have author keys, not names.
- Learned: live tests via xunit v3 `Explicit = true`; run with `-- --explicit only`.
- Learned: CA1826/CA1000/CA1834 analyzers are errors in Core (TreatWarningsAsErrors).

## 2026-12-04: M0 spikes done, M1 Core started
- Did: spec, ADR-001..005, role decisions in `.10x/`; scaffold (sln, global.json, Core, Tests, `game/`); M0 spikes in `game/scripts/Desktop/*`, `game/scripts/Spikes/SpikeRunner.cs`, `tools/spike/*.ps1`. Committed (eecfb42).
- Did (uncommitted): `src/LibraryDisplay.Core/Domain/{Book,BookFormat,BookSource,Rgb,Dimensions,Genre}.cs`; ProtectedData 11.0.0 added to Core csproj; empty Core/Test subfolders.
- Decided: net10.0 (ADR-005), because .NET 8 is out of support and Godot 4.7.2 builds/runs on it.
- Decided: search travel near=glide, far=collapse slivers (~1 s), per user.
- Learned: spikes pass — WorkerW embedding on DISPLAY2 (TopLevelWorkerW layout), LL mouse hook forwarding, native pop-up typing incl. Cyrillic, see-through tint; idle 0% CPU/GPU ~190 MB.
- Learned: .NET 10 SDK rejects VSTest → global.json `test.runner = Microsoft.Testing.Platform`, no Microsoft.NET.Test.Sdk.
- Learned: SetCursorPos doesn't reach LL hooks; drive tests with SendInput.
- Learned: Open Library `physical_format` often empty (183/482 Hobbit editions); Google Books keyless → 429.
- Open issues: 2D text vanishes in see-through mode (use 3D labels); search pop-up shows on taskbar (make tool window); cap anim 60 fps.
