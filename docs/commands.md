# Commands

`$godot` is the Godot console exe from [setup.md](setup.md#requirements). Options after `--` go to the app.

## Run

| Command | What it does |
|---|---|
| `& $godot --path game` | Display on the monitor from Settings (default: the first non-main monitor), as Settings → Show as says: wallpaper (default) or a borderless window |
| `& $godot --path game -- --wallpaper` | Display behind the desktop icons, whatever Settings says |
| `& $godot --path game -- --windowed` | Display in a 1600×900 window on the current screen (wins over everything else) |
| `& $godot --path game -- --manager` | Manager window (only one at a time; a second launch focuses the first; add `--section add\|library\|import\|genres\|settings` to open or switch to that page) |
| `--search` | Find-a-book pop-up on its own — not built yet (M5); inside the Display use Ctrl+F or `/` |
| `--demo` | Use the demo library in `%LOCALAPPDATA%\LibraryDisplay-Demo\` (add to any of the above) |
| `--data <folder>` | Use another data folder |

The Display and Manager talk over a named pipe: changes saved in the Manager show on a running Display once it is
idle (no book pulled out, no trip, no drag, search closed).

### Tray icon

The Display puts a small bookshelf icon in the notification area (it may hide under the ^ arrow). Double-click to open
the Manager, or right-click:

- **Find a book…**: the search box on the Display's monitor (also Ctrl+Alt+F).
- **Add a book…**: opens the Manager on Add a book (or switches the running Manager to it).
- **Manager…**: opens the Manager on Library (or switches the running Manager to it).
- **Settings…**: opens the Manager on Settings (or switches the running Manager to it). All three pass `--demo` / `--data` if the Display has them.
- **Mood ▸**: switches the mood at once and saves it.
- **Pause**: stops drawing until you untick it. The Display also pauses by itself while the screen is locked,
  while a full-screen app or any window covers its monitor, and on battery if Settings → Pause on battery is on
  (the tooltip says why). Find a book… resumes a manual pause.
- **Quit Library Display**: closes the Manager (if open), leaves the desktop (the normal wallpaper comes back) and exits.

### Background (Settings → Background, per mood)

- **Solid colour**: the mood colour.
- **See-through** (opacity 10–90 %): as a window, the desktop and windows behind show through the mood colour;
  as a wallpaper, your Windows wallpaper for that monitor is drawn under the mood colour (re-read every 5
  minutes; if it can't be read, the solid colour is used).

### Manager size (Settings → Manager → Text and button size)

**Automatic** (default) follows the Windows display scale of the main monitor, so the Manager is readable on a
200 % 4K screen; Windows resizes it when you drag it to a monitor with another scale. Pick 75–300 % to make text
and buttons smaller or bigger; the window resizes with it at once.

### Start with Windows

Settings → Start with Windows adds `LibraryDisplay` under `HKCU\Software\Microsoft\Windows\CurrentVersion\Run`
(removed again when unticked). The Display checks it on every start and fixes the path if the app moved. Runs
with `--demo` or `--data` never touch it. On start the Display also backs up the library if it changed
(`backups\`, newest 5 kept).

### Wallpaper mode

```powershell
& $godot --path game -- --demo --wallpaper
```

- The library is drawn behind the desktop icons of the chosen monitor; icons stay on top and keep working.
  Clicks, drags and the wheel on bare desktop reach the library (a click on an icon reaches both).
- Keys pressed on the desktop don't reach it (the desktop has the focus), so Ctrl+F and `/` don't work there.
  **Ctrl+Alt+F** (Settings → Find-a-book key) works from anywhere: it opens the search box on the Display's
  monitor with the keyboard in it; Esc closes it. Right-click puts a book back.
- No title bar or taskbar button: **quit from the tray icon** (or Ctrl+C in the console), or switch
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
  mood-*, hover, pull-mid, inspect, inspect-turned, inspect-back, inspect-paperback, open, open-kindle, open-audio,
  search, travel, travel-arrive, seethrough (transparent PNG), seethrough-wallpaper (this PC's wallpaper under the tint),
  style-classic, style-study, style-gothic, style-scifi, style-modern,
  align-left, align-right, align-center, sort-title, tbr.
- Manager: manager, manager-library, manager-library-filter, manager-import, manager-genres, manager-settings,
  manager-manual, manager-edit, manager-save, manager-search-en, manager-search-bg, manager-confirm.

One scenario by hand: `& $godot --path game -- --screenshot idle --out shot.png`.

## Logs

`logs\` inside the data folder (see [setup.md](setup.md#data-folders)). Console output shows the same lines when
run through the console exe. "RID … leaked at exit" errors on shutdown are Godot noise.

## Git workflow

`main` (releases) ← `dev` (integration) ← `feature/<topic>` branched off `dev`. Conventional Commits. Never commit
to `main` directly.
