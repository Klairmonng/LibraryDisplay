# Library Display
Windows desktop app showing the user's owned books as a cozy 3D library (genre bookcases in a sliding carousel, spines out, rainbow-ordered by spine colour) on their second monitor (DISPLAY2; current PC: DISPLAY1 4K at 200 %, DISPLAY2 1080p at 100 % at physical 3840,589 — Godot is system-DPI-aware, so desktop interop uses physical pixels via `PhysicalPixels`), as a wallpaper (WorkerW) or window. Click a book → pulled out, inspect, open to read summary. Books added via Open Library / Google Books (user key) / manual. Many books are Bulgarian (Cyrillic data); UI is English only.

## Stack & structure
- Godot 4.7.2 .NET (Mono), Compatibility (GL) renderer, low_processor_mode. Project in `game/`.
- C# net10.0 (ADR-005). `src/LibraryDisplay.Core` = engine-free rules (Domain, Settings, Storage, Metadata, Colors, Layout, Search, Interaction, Ipc, Infrastructure); `src/LibraryDisplay.Core.Tests` = xunit.v3.
- Two processes (ADR-002): always-on Display + on-demand Manager (`--manager`), shared SQLite (Microsoft.Data.Sqlite, WAL) in `%LOCALAPPDATA%\LibraryDisplay\`.
- Godot layer: `game/scripts/App/` (Bootstrap = main-scene root in `scenes/main.tscn`, AppServices, FileLogSink), `Scene/` (LibraryScene = picking/drag/relayout, CarouselRig = overview+focus camera, HudButton, BookMeshFactory, DecorationModels, SpineBaker, MoodController…), `Interaction/` (InteractionController = pull-out/inspect/open/put back, TravelDirector), `Search/SearchPopup` (owned native window), `Tools/ScreenshotRunner`.
- Desktop interop only in `game/scripts/Desktop/` (WallpaperHost, MouseForwarder, ForegroundHelper, DesktopWallpaperReader, Native/Win32.cs).
- M0 spike harness removed (M6); its helper scripts stay in `tools/spike/` (capture a monitor, drive real mouse input, measure idle CPU/GPU).

## Commands
- Build/test Core: `dotnet build`, `dotnet test` (global.json: any 10.0.x SDK, latestFeature; MTP runner).
- Run Display: `<godot console exe> --path game -- --demo --windowed`. Review shots: `.\tools\screenshots.ps1 [scenario…]` → `screenshots\contact-sheet.png` (scenarios: idle, closeup, focus, focus-low, click-focus, drag-hold, drag, multi, last, empty, glide, click-sign, mood-*, hover, pull-mid, inspect, inspect-turned, open, open-kindle, open-audio, search, travel, travel-arrive, seethrough, seethrough-wallpaper; Manager: manager, manager-search-empty/-en/-bg, manager-isbn, manager-editions-hc/-pb, manager-confirm, manager-manual, manager-save, manager-library, manager-library-filter, manager-edit, manager-genres, manager-settings — not in the default list; search/isbn/editions/confirm hit live Open Library and can time out). Idle cost: `tools/spike/measure-idle.ps1 -TargetPid <child Godot pid> -Seconds 60`; memory per build: log line "Memory after the scene build" (`App/MemoryReport.cs`). Exit leaks: run the console exe on a scenario and look for "leaked" in its output.
- Live API smoke tests (explicit only): `dotnet test --project src/LibraryDisplay.Core.Tests -- --explicit only`.
- Godot C# build: `dotnet build game/LibraryDisplay.csproj` (the headless `--build-solutions --quit` hung once). Exe: `$LOCALAPPDATA/Microsoft/WinGet/Packages/GodotEngine.GodotEngine.Mono_Microsoft.Winget.Source_8wekyb3d8bbwe/Godot_v4.7.2-stable_mono_win64/Godot_v4.7.2-stable_mono_win64_console.exe`.
- Commits: `git -c user.name=klairmonng -c user.email=<user email> commit ...` (no global git identity). Conventional Commits.
- GitHub: private repo `Klairmonng/libraryDisplay`; gh CLI at `C:\Program Files\GitHub CLI\gh.exe` (may not be on PATH in Bash).
- Branches: `main` (releases) ← `dev` (integration) ← `feature/<topic>` branched off `dev` (user's rule). Never commit work directly to main. The app's worktrees start on `claude/<name>`: switch to `feature/<topic>` before the first commit.

## Conventions
- Core: TreatWarningsAsErrors, nullable, file-scoped namespaces; pure functions for rules; Core in mm, Godot in metres.
- Text folding via CompareInfo/TextFolding, never ToLower; every text feature gets a Cyrillic test.
- Tests `Method_Scenario_Expected`; provider tests use fixtures in `src/LibraryDisplay.Core.Tests/Fixtures/`; live tests `[Fact(Explicit = true)]` + `[Trait("Category","Live")]`.
- Use `System.Environment` explicitly in Godot code (ambiguous with Godot.Environment).
- Free Godot native objects explicitly (`using var` for temporary `Image`s and meshes, `Dispose` cached textures): the .NET GC does not see native memory, and an undisposed RefCounted wrapper can keep it alive for good (D3).
- Python console is cp1252: set PYTHONIOENCODING=utf-8 when printing Cyrillic.
- Edit text files as UTF-8 (keep BOM/CRLF as found); Windows PowerShell 5.1's ANSI page here is 1251 and once garbled Cyrillic. `Repository/SourceEncodingTests` fails on such mojibake.

## Key decisions
- Full spec: `.10x/specs/2026-12-04-library-display-design.md`; ADRs in `.10x/adrs/`; task list in `.10x/decisions/engineering-manager/library-display.md`.
- Godot + Compatibility renderer: lightest GPU, reliable window transparency.
- net10.0 not net8.0: .NET 8 out of support; Godot 4.7.2 runs fine on it (ADR-005).
- Open Library default; Google Books needs user's own key (keyless returns 429) (ADR-004).
- Google key stored DPAPI-encrypted in settings.json.
- Manager size: Settings → Manager (null = automatic = system DPI / 96, or 75–300 %) via `Window.ContentScaleFactor` (`Manager/ManagerWindow.cs`), because Godot runs system-DPI-aware and never scales its UI.
- M2 checkpoint (spec §12): last unit of a genre spreads over all shelves; Core plans decorations; drag-to-reorder makes a genre manual (`shelf_positions`), "Sort by colour" resets; click a bookcase → focus view (fills width, wheel scrolls shelves).

## How we work
- Team workflow via 10x-Team skill; state in `.10x/` (status.md, handoff.md, decisions/).
- Run /record at the end of each train of thought. Start new windows with /handoff.
- When a window nears ~250k to 300k tokens of context, run /record and start fresh instead of continuing.
- Split large tasks with independent parts across subagents (/delegate).
- Session state lives in todo.md, handoff.md and history.md, not in this file.
