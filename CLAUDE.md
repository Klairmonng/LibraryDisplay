# Library Display
Windows desktop app showing the user's owned books as a cozy 3D library (genre bookcases in a sliding carousel, spines out, rainbow-ordered by spine colour) on their second monitor (DISPLAY2, 1920x1080 at X=1920,Y=6), as a wallpaper (WorkerW) or window. Click a book → pulled out, inspect, open to read summary. Books added via Open Library / Google Books (user key) / manual. Many books are Bulgarian (Cyrillic data); UI is English only.

## Stack & structure
- Godot 4.7.2 .NET (Mono), Compatibility (GL) renderer, low_processor_mode. Project in `game/`.
- C# net10.0 (ADR-005). `src/LibraryDisplay.Core` = engine-free rules (Domain, Settings, Storage, Metadata, Colors, Layout, Search, Ipc, Infrastructure); `src/LibraryDisplay.Core.Tests` = xunit.v3.
- Two processes (ADR-002): always-on Display + on-demand Manager (`--manager`), shared SQLite (Microsoft.Data.Sqlite, WAL) in `%LOCALAPPDATA%\LibraryDisplay\`.
- Desktop interop only in `game/scripts/Desktop/` (WallpaperHost, MouseForwarder, ForegroundHelper, DesktopWallpaperReader, Native/Win32.cs).
- Spike harness `game/scripts/Spikes/SpikeRunner.cs`; scripts in `tools/spike/`.

## Commands
- Build/test Core: `dotnet build`, `dotnet test` (SDK 10.0.404 via global.json; MTP runner).
- Live API smoke tests (explicit only): `dotnet test --project src/LibraryDisplay.Core.Tests -- --explicit only`.
- Godot C# build: `<godot console exe> --headless --path game --build-solutions --quit`. Exe: `$LOCALAPPDATA/Microsoft/WinGet/Packages/GodotEngine.GodotEngine.Mono_Microsoft.Winget.Source_8wekyb3d8bbwe/Godot_v4.7.2-stable_mono_win64/Godot_v4.7.2-stable_mono_win64_console.exe`.
- Commits: `git -c user.name=klairmonng -c user.email=<user email> commit ...` (no global git identity). Conventional Commits.
- GitHub: private repo `Klairmonng/libraryDisplay`; gh CLI at `C:\Program Files\GitHub CLI\gh.exe` (may not be on PATH in Bash).
- Branches: `main` (releases) ← `dev` (integration) ← `feature/<topic>` branched off `dev` (user's rule). Never commit work directly to main.

## Conventions
- Core: TreatWarningsAsErrors, nullable, file-scoped namespaces; pure functions for rules; Core in mm, Godot in metres.
- Text folding via CompareInfo/TextFolding, never ToLower; every text feature gets a Cyrillic test.
- Tests `Method_Scenario_Expected`; provider tests use fixtures in `src/LibraryDisplay.Core.Tests/Fixtures/`; live tests `[Fact(Explicit = true)]` + `[Trait("Category","Live")]`.
- Use `System.Environment` explicitly in Godot code (ambiguous with Godot.Environment).
- Python console is cp1252: set PYTHONIOENCODING=utf-8 when printing Cyrillic.

## Key decisions
- Full spec: `.10x/specs/2026-12-04-library-display-design.md`; ADRs in `.10x/adrs/`; task list in `.10x/decisions/engineering-manager/library-display.md`.
- Godot + Compatibility renderer: lightest GPU, reliable window transparency.
- net10.0 not net8.0: .NET 8 out of support; Godot 4.7.2 runs fine on it (ADR-005).
- Open Library default; Google Books needs user's own key (keyless returns 429) (ADR-004).
- Google key stored DPAPI-encrypted in settings.json.

## How we work
- Team workflow via 10x-Team skill; state in `.10x/` (status.md, handoff.md, decisions/).
- Run /record at the end of each train of thought. Start new windows with /handoff.
- When a window nears ~250k to 300k tokens of context, run /record and start fresh instead of continuing.
- Split large tasks with independent parts across subagents (/delegate).
- Session state lives in todo.md, handoff.md and history.md, not in this file.
