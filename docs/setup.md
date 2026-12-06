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

## Build the app

Exporting needs Godot's Windows export templates for 4.7.2 .NET in
`%APPDATA%\Godot\export_templates.7.2.stable.mono\` (`version.txt` plus `windows_release_x86_64.exe`,
`windows_release_x86_64_console.exe`, and the two `windows_debug_x86_64*` files for debug exports). Get them once
from the editor (Editor → Manage Export Templates → Download) or from the official release asset
`Godot_v4.7.2-stable_mono_export_templates.tpz` (a zip, 1.2 GB; only the files above are needed, from its
`templates/` folder).

```powershell
.\tools\package.ps1            # export to .\dist\LibraryDisplay\ (≈190 MB, ~20 s)
.\tools\package.ps1 -Install   # also copy to %LOCALAPPDATA%\Programs\LibraryDisplay\ and add shortcuts
```

- The preset is `game/export_presets.cfg` ("Windows Desktop", x86_64, PCK embedded in the exe, icon
  `game/assets/icon.png`). `project.godot` points Godot at the repo-root `LibraryDisplay.sln`
  (`dotnet/project/solution_directory`).
- Shortcuts: Start menu → Library Display (the Display), Library Display Manager (`-- --manager`), and a desktop
  shortcut. Options go after `--`, e.g. `LibraryDisplay.exe -- --demo --windowed`.
- Reinstalling: quit the Display from the tray and close the Manager first (the script refuses otherwise).

### Installer for other people

```powershell
winget install JRSoftware.InnoSetup --scope user   # once
.\tools\package.ps1 -Installer                    # → dist\LibraryDisplaySetup-<version>.exe (~53 MB, ~50 s)
```

- Script: `installer/LibraryDisplay.iss` (Inno Setup 6). Version comes from `application/product_version` in
  `game/export_presets.cfg`; bump it there for a new release. Keep `AppId` unchanged so new versions upgrade in place.
- Per-user install, no admin: `%LOCALAPPDATA%\Programs\LibraryDisplay\` (same folder as `-Install`), Start menu
  "Library Display" + "Library Display Manager", optional desktop icon, "Start Library Display" at the end.
  Running apps are closed by the installer (Restart Manager) before files are replaced.
- Uninstall (Settings → Apps) removes the program, shortcuts and the Start-with-Windows value; the library in
  `%LOCALAPPDATA%\LibraryDisplay\` stays.
- Silent: `LibraryDisplaySetup-<version>.exe /VERYSILENT /SUPPRESSMSGBOXES` (add `/TASKS=desktopicon` for the icon).
- Not code-signed: SmartScreen warns on first run ("More info → Run anyway").
- `installer/icon.ico` is built from `game/assets/icon.png` by `tools/make-icon.ps1`.
- Uninstall: delete `%LOCALAPPDATA%\Programs\LibraryDisplay\`, the Start menu folder "Library Display" and the
  desktop shortcut; untick Settings → Start with Windows first (or delete the `LibraryDisplay` value under
  `HKCU\Software\Microsoft\Windows\CurrentVersion\Run`). Your books stay in `%LOCALAPPDATA%\LibraryDisplay\`.

## Fonts

Sofia Sans (UI, spines) and PT Serif (headings, summary page) are bundled in `game/assets/fonts/` under the
SIL Open Font License (`OFL-*.txt` there; `tools/package.ps1` copies them to `licenses\` in the export). Nothing
needs installing. If the files are missing, `FontLibrary` falls back to Segoe UI / Georgia.

## Data folders

| Folder | Used by |
|---|---|
| `%LOCALAPPDATA%\LibraryDisplay\` | Real library: `library.db` (SQLite, WAL), `settings.json`, `covers\`, `spines\`, `backups\`, `logs\` |
| `%LOCALAPPDATA%\LibraryDisplay-Demo\` | `--demo` runs (seeded with sample books) |
| `%TEMP%\LibraryDisplay-screenshots\` | Screenshot scenarios (reset each run) |
| `--data <folder>` | Any other folder you pass |

To start the demo over, close the app and delete `%LOCALAPPDATA%\LibraryDisplay-Demo\`.
