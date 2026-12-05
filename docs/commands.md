# Commands

`$godot` is the Godot console exe from [setup.md](setup.md#requirements). Options after `--` go to the app.

## Run

| Command | What it does |
|---|---|
| `& $godot --path game` | Display, borderless over the monitor from Settings (default: the first non-main monitor). Wallpaper mode (behind desktop icons) arrives in M5. |
| `& $godot --path game -- --windowed` | Display in a 1600×900 window on the current screen |
| `& $godot --path game -- --manager` | Manager window (only one at a time; a second launch focuses the first) |
| `--search` | Find-a-book pop-up on its own — not built yet (M5); inside the Display use Ctrl+F or `/` |
| `--demo` | Use the demo library in `%LOCALAPPDATA%\LibraryDisplay-Demo\` (add to any of the above) |
| `--data <folder>` | Use another data folder |

The Display and Manager talk over a named pipe: changes saved in the Manager show on a running Display once it is
idle (no book pulled out, no trip, no drag, search closed).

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
