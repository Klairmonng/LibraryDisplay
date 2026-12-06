# Library Display

Your own books as a cozy 3D library on your second monitor: genre bookcases in a sliding carousel, spines out,
ordered by spine colour (or by author, title or height). Click a book to pull it out, turn it, and open it to read
the summary. A separate **Manager** window adds and edits books from Open Library, Google Books or by hand, in any
language (Bulgarian included).

Windows 10/11 · Godot 4.7.2 .NET · C# / .NET 10 · SQLite

## Install the app

```powershell
.\tools\package.ps1 -Install
```

Exports `LibraryDisplay.exe` (self-contained, .NET runtime included) to `%LOCALAPPDATA%\Programs\LibraryDisplay\`
and adds **Library Display** and **Library Display Manager** to the Start menu plus a desktop shortcut. Start the
Display from the shortcut; double-click its tray icon to open the Manager, or right-click for Find a book, Add a book, Manager, Settings, Mood, Pause and Quit.
Needs the export templates once: see [docs/setup.md](docs/setup.md#build-the-app).

To give it to someone else, build the installer and send them `dist\LibraryDisplaySetup-<version>.exe` (~53 MB):

```powershell
.\tools\package.ps1 -Installer
```

They run it (no admin rights needed; Windows 10/11 64-bit). It is not code-signed, so Windows shows "Windows
protected your PC" the first time: **More info → Run anyway**. Their books, settings and Google key are their own;
uninstall from Settings → Apps (their library folder is kept).

## Quick start (from source)

Needs the .NET 10 SDK and Godot 4.7.2 .NET (full install steps: [docs/setup.md](docs/setup.md)).

```powershell
dotnet build game/LibraryDisplay.csproj
$godot = "$env:LOCALAPPDATA\Microsoft\WinGet\Packages\GodotEngine.GodotEngine.Mono_Microsoft.Winget.Source_8wekyb3d8bbwe\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64_console.exe"
& $godot --path game -- --demo --windowed      # the Display, with sample books
& $godot --path game -- --manager --demo       # the Manager, same sample library
```

Drop `--demo` to use your real library (`%LOCALAPPDATA%\LibraryDisplay\`). Use `--wallpaper` instead of `--windowed` to
put the library behind the desktop icons of your second monitor (quit from the tray icon; see
[docs/commands.md](docs/commands.md#wallpaper-mode)).

## Google Books API key (optional)

Out of the box the Manager searches **Open Library**. A free Google Books key adds **Google Books**, which knows
many more Bulgarian and recent books.

1. In <https://console.cloud.google.com/>, create a project, then **APIs & Services → Library → Books API → Enable**.
2. **APIs & Services → Credentials → Create credentials → API key**, and copy it (starts with `AIza`).
   Recommended: restrict the key to the Books API.
3. In the Manager, open **Settings → Google Books**, paste the key, click **Save key**.

The key is stored encrypted for your Windows account (DPAPI) in `settings.json` and is never logged. Demo mode
keeps its own settings, so save the key again there if you want it in `--demo`. Details and troubleshooting:
[docs/google-books-key.md](docs/google-books-key.md).

## Bookcase styles and shelf layout

Configure these in the Manager (**Genres** and **Settings**):

- **Bookcase styles**: use **Automatic (by genre)**, pick a style per genre, or set a global override —
  **Classic oak**, **Dark study**, **Gothic fantasy**, **Sci-fi industrial** and **Modern minimal**.
- **Shelf layout & decorations**: row alignment (**Alternating**, **Left**, **Right**, **Centred**), shelf fill
  (**Spread evenly** or **Fill from top**), book sort order (**Spine colour**, **Author**, **Title**, **Height**)
  with ascending/descending direction, and per-category decoration toggles (**Bookends**, **Plants**,
  **Lights & candles**, **Ornaments**, **Brick figures**).
- **Bulk CSV import & To Be Read**: drop or pick Goodreads, StoryGraph, Calibre or generic `.csv` exports in
  **Manager → Import CSV** for instant preview, shelf/duplicate filtering, single-transaction import, and resumable
  background cover/summary enrichment. Mark books **To Be Read** to display them in a virtual **To Be Read** bookcase
  while preserving their real genre.

## Docs

- [docs/setup.md](docs/setup.md): requirements, installers, first build and run, data folders
- [docs/google-books-key.md](docs/google-books-key.md): creating, saving and troubleshooting the API key
- [docs/commands.md](docs/commands.md): run options, tests, screenshot scenarios, logs, git workflow
- Design spec and decisions: `.10x/specs/`, `.10x/adrs/`
