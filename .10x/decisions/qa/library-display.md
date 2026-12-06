# QA — library-display (v1): T6.1 QA pass

**Date:** 2026-12-06 · **Phase:** 5 (M6 Verify) · **Scope:** `dev` at 88416f6 (after PR #7/#8) plus this pass's fixes.
**Machine:** Windows 10 Education 19045, RTX 4060 Ti; DISPLAY1 4K at 200 % (primary), DISPLAY2 1080p at 100 % at
physical (3840,589). Wallpaper Engine was running on DISPLAY2 throughout.

**Verdict:** ready for the user's manual checklist (below). Two defects fixed in this pass (broken screenshot
scenarios; Manager unreadable on the 4K monitor), one budget miss open (Display memory), small items in `todo.md`.

## 1. Automated checks

| Check | Before | After this pass |
|-------|--------|-----------------|
| `dotnet test` | 663 passed, 1 skipped (explicit live test), 0 failed | 679 passed, 1 skipped, 0 failed (+2 source-encoding, +14 Manager size) |
| `dotnet build game/LibraryDisplay.csproj` | 0 warnings, 0 errors | 0 warnings, 0 errors |

## 2. Screenshot review (`tools/screenshots.ps1`, all 29 Display + 15 Manager scenarios)

| Scenarios | Result |
|-----------|--------|
| idle, closeup, focus, focus-low, click-focus, drag-hold, drag, multi, last, empty, glide, click-sign | OK. Carousel, focus view, drag and drop with "Sort by colour", 282-book rainbow, empty-library hint, sign click. |
| mood-midnight/dusk/forest/ember/slate, seethrough, seethrough-wallpaper | OK. Ember still very orange (known, todo). See-through window and drawn Windows wallpaper both work. |
| hover, pull-mid, inspect, inspect-turned, open, open-kindle, open-audio | **Were broken (D1)**; OK after the fix: Cyrillic summary page, Kindle and audiobook pages render, put back/open buttons shown. |
| search, travel, travel-arrive | OK. `travel` is captured 0.15 s into a 1 s ease-in-out rush, so it barely shows movement (D6). |
| manager, manager-search-empty/en/bg, manager-isbn, manager-editions-hc/pb, manager-confirm, manager-manual, manager-save, manager-library, manager-library-filter, manager-edit, manager-genres, manager-settings | OK. Live Open Library: `manager-confirm` timed out twice and passed on the third run (network, not the app). ISBN hit shows "Unknown author" (D5). Settings page had a stale M5 sentence (D4). |

Known look items not re-raised: sparse shelves in small genres, subtle hover glow (todo.md → M3 polish).

## 3. Idle cost (`tools/spike/measure-idle.ps1`, 60 s after a 20 s warm-up, demo library of 64 books)

| Run | CPU % | GPU % avg / max | Working set | Private |
|-----|-------|-----------------|-------------|---------|
| Dev, `--demo --windowed` (1600×900 window) | 0.00 | 0.00 / 0.00 | 347 MB | 477 MB |
| Dev, `--demo --wallpaper` (embedded on DISPLAY2) | 0.00 | 0.00 / 0.00 | 376 MB | 585 MB |
| Exported exe, `--demo` (wallpaper), 30 s | 0.00 | 0.00 / 0.00 | 374 MB | 517 MB |

No "Paused" in the logs during the runs, so these are real idle numbers. An earlier exported-exe sample read
0.12 % CPU / 5.25 % GPU avg: the log shows a book was pulled out and put back during it (someone clicked on DISPLAY2).
**CPU and GPU meet the budget (spec §6.2); memory does not: 347–376 MB against "Display RAM < 300 MB"** (M0 baseline
~190 MB was an almost empty scene) → D3.

## 4. Exported build smoke test (`tools/package.ps1`, then `dist\LibraryDisplay\LibraryDisplay.exe -- --demo`)

| Check | Result |
|-------|--------|
| Export | OK: 189 MB in 17 s; `data_LibraryDisplay_windows_x86_64\e_sqlite3.dll` and the SQLitePCLRaw/Microsoft.Data.Sqlite assemblies present. |
| Scene loads (SQLite native) | OK: library opened (schema 2), 64 books / 14 units built in 820 ms from cached spines. |
| Wallpaper mode | OK: embedded behind the icons on (3840,589 1920×1080), mouse hook on, watchdog started. Clicks reach the library (a real pull-out/put-back is in the log). Wallpaper Engine on DISPLAY2 covers it (logged warning, known limitation). |
| Tray icon | Created ("Tray icon shown (native menu)"). Menu items not clicked: computer-use cannot control an app that isn't installed, and synthetic clicks on the shared desktop were avoided → user checklist #2. |
| Ctrl+Alt+F | OK: search box opened with keyboard focus ("search opened (focus direct)"); Esc closed it and focus returned. |
| Manager launch | OK: `LibraryDisplay.exe -- --demo --manager` (the arguments the tray's "Add or edit books…" passes) opened the Manager, catalogue ready. The tray click itself → user checklist #2. |
| Manager → Display over the pipe | OK: four real Settings saves in the exported Manager were each `delivered=True` and applied by the exported Display ("Pipe message received: settings-changed" → "Settings changed: …"). |
| Manager size (new) | OK: opened at 200 % (automatic) on the 4K monitor; moved to DISPLAY2 it stays the same apparent size (Windows rescales a system-DPI-aware window). |
| Quit / watchdog | Display killed with `Stop-Process`: the hidden watchdog (whose job is the repaint) had exited 4 s later. The repaint itself could not be seen under Wallpaper Engine; `tools/restore-wallpaper.ps1` was run as well. |

## 5. Defects

| # | Defect | Severity | Status |
|---|--------|----------|--------|
| D1 | Since 51816b1 (2026-12-05) the Cyrillic titles in `game/scripts/Tools/ScreenshotRunner.cs` were saved as Windows-1251 mojibake, so hover and pull-mid crashed and inspect, inspect-turned, open and open-audio silently rendered an idle shelf (a warning only). | Medium (review tooling blind for a day) | **Fixed:** titles restored; a missing demo book now fails the scenario; `SourceEncodingTests` scans `src`, `game`, `tools`, `docs`, `installer`, `.10x` for UTF-8-read-as-1251 text. |
| D2 | Manager text tiny on the 4K 200 % monitor (user report): Godot runs system-DPI-aware and does not scale its interface, so the Manager drew at 100 % in physical pixels. | High (usability) | **Fixed:** Settings → Manager → Text and button size (Automatic = Windows scale, or 75–300 %), applied live; `ManagerScale` + tests. |
| D3 | Display memory 347–376 MB working set at idle, over the spec §6.2 budget of 300 MB. | Medium | Open → todo (profile textures: spine atlas, covers, decoration meshes, GL driver share). |
| D4 | Settings → Desktop note still said see-through, startup and battery pausing "arrive with the desktop integration (M5)". | Low | **Fixed** (sentence removed). |
| D5 | Open Library ISBN lookup shows "Unknown author" when the edition has no `by_statement` (e.g. 9780261102217); the user must type the author. | Low | Open → todo (resolve `authors[].key` or take the work's `author_name`). |
| D6 | `travel` screenshot is taken 0.15 s into the 1 s rush, so it shows almost no motion. | Low (tooling) | Open → todo. |
| D7 | `tools/screenshots.ps1` throws "Parameter is not valid" building the contact sheet when every requested scenario failed (0 PNGs), hiding the "Failed: …" line. | Low (tooling) | Open → todo. |
| O1 | A Godot window *started minimized* grows to the maximum height (16 420 / 32 839 px) once restored and moved/resized by another program. Maximize, minimize-restore and resize of a normally started window are fine. Seen only with test-harness launches. | Info | Noted; recheck only if a user reports a giant window. |

## 6. Manual checklist for the user

Things Claude must not or could not do (installing outside the project folder, reboot, lock, Defender, clicking the
tray on a shared desktop). Build first: `.\tools\package.ps1 -Installer` → `dist\LibraryDisplaySetup-<version>.exe`.
Quit any running Display (tray → Quit) before installing.

| # | Step | Expected |
|---|------|----------|
| 1 | Run `LibraryDisplaySetup-<version>.exe`, keep the defaults, tick "Create a desktop shortcut". | No admin prompt (per-user). Installs to `%LOCALAPPDATA%\Programs\LibraryDisplay`. SmartScreen may say "unknown publisher" (unsigned): More info → Run anyway. |
| 2 | Finish with "Start Library Display" ticked. Right-click the bookshelf tray icon (maybe under ^): try Find a book…, Mood ▸, Pause, Add or edit books…. | Library on DISPLAY2 behind the icons. Menu opens; Find a book… opens the search box; Mood changes at once; Pause stops it (tooltip "paused"); Add or edit books… opens the Manager. |
| 3 | Start menu → Library Display folder. | Two shortcuts, **Library Display** and **Library Display Manager**, with the bookshelf icon. A second Manager click focuses the open one. |
| 4 | Manager → Settings → Manager → try 150 % and back to Automatic; drag the Manager to the other monitor. | Text and window resize at once; readable on both monitors. |
| 5 | Settings → tick **Start with Windows**. Reboot and sign in. | The library comes back on DISPLAY2 by itself (`HKCU\…\Run\LibraryDisplay` points at the installed exe). |
| 6 | Lock the PC (Win+L) for ~10 s, unlock. | While locked the tray tooltip says "paused (locked)" (log: `Paused (Locked)` in `%LOCALAPPDATA%\LibraryDisplay\logs\`); after unlock it reacts to clicks again. |
| 7 | Settings → Apps → Library Display → Uninstall. | Program, shortcuts and the Run value are gone; **`%LOCALAPPDATA%\LibraryDisplay\` (library.db, covers, backups, settings.json) is still there**. Reinstalling shows the same books. |
| 8 | Windows Security → Protection history, after step 2 and after tray → Quit. | No alert about `powershell.exe -EncodedCommand` started via WMI (the wallpaper watchdog, security #3). If Defender flags or blocks it, note the alert name: the watchdog then needs the native helper (todo.md → Later). |
| 9 | End the Display in Task Manager while it is the wallpaper. | About a second later the normal wallpaper is back. If a frame sticks: `.\tools\restore-wallpaper.ps1`. |
| 10 | Optional: remove the Wallpaper Engine wallpaper from DISPLAY2 (or quit it). | The library becomes visible behind the icons; otherwise Wallpaper Engine covers it (logged warning). |
