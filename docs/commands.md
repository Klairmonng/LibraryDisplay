# Commands

`$godot` is the Godot console exe from [setup.md](setup.md#requirements). Options after `--` go to the app.

## Run

| Command | What it does |
|---|---|
| `& $godot --path game` | Display on the monitor from Settings (default: the first non-main monitor), as Settings → Show as says: wallpaper (default) or a borderless window |
| `& $godot --path game -- --wallpaper` | Display behind the desktop icons, whatever Settings says |
| `& $godot --path game -- --windowed` | Display in a 1600×900 window on the current screen (wins over everything else) |
| `& $godot --path game -- --manager` | Manager window (only one at a time; a second launch focuses the first) |
| `--search` | Find-a-book pop-up on its own — not built yet (M5); inside the Display use Ctrl+F or `/` |
| `--demo` | Use the demo library in `%LOCALAPPDATA%\LibraryDisplay-Demo\` (add to any of the above) |
| `--data <folder>` | Use another data folder |

The Display and Manager talk over a named pipe: changes saved in the Manager show on a running Display once it is
idle (no book pulled out, no trip, no drag, search closed).

### Wallpaper mode

```powershell
& $godot --path game -- --demo --wallpaper
```

- The library is drawn behind the desktop icons of the chosen monitor; icons stay on top and keep working.
  Clicks, drags and the wheel on bare desktop reach the library (a click on an icon reaches both).
- Keys pressed on the desktop don't reach it (the desktop has the focus), so Ctrl+F and `/` don't work there.
  **Ctrl+Alt+F** (Settings → Find-a-book key) works from anywhere: it opens the search box on the Display's
  monitor with the keyboard in it; Esc closes it. Right-click puts a book back.
- No title bar or taskbar button yet (tray icon is M5). **Quit with Ctrl+C in the console**, or switch
  Settings → Show as to "Window" in the Manager.
- Godot's `_console.exe` launcher kills the app outright on Ctrl+C (it runs Godot in a kill-on-close job), as do
  debugger Stop, `Stop-Process` and crashes, so no cleanup runs inside the app. A hidden watchdog (started via
  WMI, outside that job, when wallpaper mode begins) waits for the Display to exit and repaints the normal
  wallpaper about a second later. If a frame is ever still stuck, run `.\tools\restore-wallpaper.ps1`.
- Only one Display gets the Manager's live updates: close other running Displays first.
- **Flashes, then vanishes?** Another wallpaper app (e.g. Wallpaper Engine) is drawing on that monitor; its
  windows are composed above the library. The log names it ("another app draws on this monitor's desktop").
  Remove its wallpaper from that monitor (Wallpaper Engine: select the monitor → Remove wallpaper) or quit it.
- From the Godot editor: Project Settings → Run → Main Run Args `-- --demo --wallpaper` (Advanced Settings on).
- Works with mixed scaling (e.g. a 4K main screen at 200 % and a 1080p one at 100 %): embedding and the mouse
  hook use physical pixels.

## Build and test

```powershell
dotnet build                                   # Core + tests
dotnet test                                    # all offline tests
dotnet build game/LibraryDisplay.csproj        # Godot C# scripts
```

Live API smoke tests hit Open Library / Google Books and are excluded by default:

```powershell
dotnet test --project src/LibraryDisplay.Core.Tests -- --explicit only
```

## Screenshots

```powershell
.\tools\screenshots.ps1                        # every scenario
.\tools\screenshots.ps1 idle open search       # just these
```

Writes `screenshots\<scenario>.png` and `screenshots\contact-sheet.png`.

- Display: idle, closeup, focus, focus-low, click-focus, drag-hold, drag, multi, last, empty, glide, click-sign,
  mood-*, hover, pull-mid, inspect, inspect-turned, open, open-kindle, open-audio, search, travel, travel-arrive.
- Manager: manager, manager-library, manager-library-filter, manager-genres, manager-settings, manager-manual,
  manager-edit, manager-save, manager-search-en, manager-search-bg, manager-confirm.

One scenario by hand: `& $godot --path game -- --screenshot idle --out shot.png`.

## Logs

`logs\` inside the data folder (see [setup.md](setup.md#data-folders)). Console output shows the same lines when
run through the console exe. "RID … leaked at exit" errors on shutdown are Godot noise.

## Git workflow

`main` (releases) ← `dev` (integration) ← `feature/<topic>` branched off `dev`. Conventional Commits. Never commit
to `main` directly.
