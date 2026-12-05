# Setup from source

Library Display is a Windows 10/11 app: a Godot 4 (.NET) project in `game/` plus an engine-free C# library in
`src/LibraryDisplay.Core`.

## Requirements

| Tool | Version | Install |
|---|---|---|
| Windows | 10 or 11, 64-bit | — |
| .NET SDK | any 10.0.x (`global.json` rolls forward to the latest 10.0 feature band) | `winget install Microsoft.DotNet.SDK.10` |
| Godot .NET (Mono) | **4.7.2** exactly | `winget install GodotEngine.GodotEngine.Mono --version 4.7.2` |
| Git | any | `winget install Git.Git` |
| GitHub CLI (optional, for PRs) | any | `winget install GitHub.cli` |
| GPU | anything with OpenGL 3.3 (Compatibility renderer) | — |

winget puts Godot here (the scripts and docs use this path):

```
%LOCALAPPDATA%\Microsoft\WinGet\Packages\GodotEngine.GodotEngine.Mono_Microsoft.Winget.Source_8wekyb3d8bbwe\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64_console.exe
```

Handy in PowerShell:

```powershell
$godot = "$env:LOCALAPPDATA\Microsoft\WinGet\Packages\GodotEngine.GodotEngine.Mono_Microsoft.Winget.Source_8wekyb3d8bbwe\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64_console.exe"
```

## First build

```powershell
git clone https://github.com/Klairmonng/libraryDisplay.git
cd libraryDisplay
dotnet build
dotnet test
dotnet build game/LibraryDisplay.csproj
```

- `dotnet build` / `dotnet test` cover the Core library and its tests (xunit v3 on Microsoft Testing Platform;
  don't pass `--nologo`).
- `dotnet build game/LibraryDisplay.csproj` builds the Godot C# scripts. Prefer it over Godot's headless
  `--build-solutions --quit`, which has hung.
- Open the project in the editor with `& $godot --editor --path game` (optional; not needed to run).

## First run

Try everything on the demo library first; it lives in its own folder and never touches your real books:

```powershell
& $godot --path game -- --demo --windowed      # the Display, in a window
& $godot --path game -- --manager --demo       # the Manager, on the same demo library
```

Then, for real use (books in `%LOCALAPPDATA%\LibraryDisplay\`):

```powershell
& $godot --path game                           # the Display, on the monitor chosen in Settings
& $godot --path game -- --manager              # add and edit books
```

Optional: add a Google Books key — see [google-books-key.md](google-books-key.md).

## Fonts

The Manager currently uses system fonts. Sofia Sans and PT Serif (SIL Open Font License) are planned for
`game/assets/fonts/`; nothing needs installing.

## Data folders

| Folder | Used by |
|---|---|
| `%LOCALAPPDATA%\LibraryDisplay\` | Real library: `library.db` (SQLite, WAL), `settings.json`, `covers\`, `spines\`, `backups\`, `logs\` |
| `%LOCALAPPDATA%\LibraryDisplay-Demo\` | `--demo` runs (seeded with sample books) |
| `%TEMP%\LibraryDisplay-screenshots\` | Screenshot scenarios (reset each run) |
| `--data <folder>` | Any other folder you pass |

To start the demo over, close the app and delete `%LOCALAPPDATA%\LibraryDisplay-Demo\`.
