# Library Display — Design Spec (v1)

**Feature slug:** `library-display`
**Date:** 2026-12-04
**Status:** Approved by the user on 2026-12-04 (with the bookcase-search addition, §3.8)
**Author:** 10x-Team (brainstorming with the user)

---

## 1. What we are building

A Windows desktop app that shows the books you own as a cozy, stylized **3D library** on your second
monitor, like a Wallpaper Engine wallpaper. Each **genre has its own bookcase**; the bookcases stand in a
row that **slides left/right** (carousel). On each bookcase the books stand **spines out**, ordered as a
**rainbow by spine colour**.

Clicking a book makes it **pulled out of the shelf as if by an invisible hand** (no hand is drawn). It floats to
the front, turns to show its **real cover**, can be **turned around with the mouse to inspect it**, and has an
**Open/Close** button: opening swings the cover open and the inside page shows the **short summary**.

Books are added in a separate **manager window** by searching an online catalogue (title / author / ISBN,
Cyrillic included), choosing the **format you own** (hardcover, paperback, mass market, Kindle/eBook,
audiobook) and the matching **edition cover**. The format decides the book's 3D model. Many of the user's
books are **Bulgarian**; all book data (titles, authors, spines, summaries, search) must handle Cyrillic.

### 1.1 Decisions made with the user (brainstorming, 2026-12-03/04)

| # | Topic | Decision |
|---|-------|----------|
| 1 | Book display | Spines out; spines generated (cover colour + title/author); real cover shown when pulled out |
| 2 | Navigation | Side-by-side carousel of genre bookcases, neighbours peek in at the edges |
| 3 | "Drawn out like a hand would" | = pulled out of the shelf by an invisible hand → inspect (rotate) → Open/Close to read the summary |
| 4 | Art style | Cozy stylized 3D: simplified shapes, painted wood, soft warm light, gentle shadows |
| 5 | Background | Mood colour (dark blue default; purple, green, …); **solid or see-through, switchable per mood** |
| 6 | Summary source | API blurb, cleaned and auto-shortened to ~3-4 sentences; editable |
| 7 | Bulgarian | Book data in Bulgarian/Cyrillic fully supported; **interface is English only** (no UI localisation) |
| 8 | Tech stack | **C# + Godot 4 (.NET build), Compatibility (OpenGL) renderer** |
| 9 | Structure | One app, two processes: always-on Display + on-demand Manager, sharing local storage |
| 10 | Bookcase search (added at spec review, 2026-12-04) | Search books/authors/genres from a pop-up; travel to the bookcase: **near → glide, far → the bookcases in between collapse into slivers** so any trip takes ~1 s; the found book glows and is pulled out |

### 1.2 Goals (v1)

- G1. Add a book in under a minute when the API knows it; manual entry always possible when it doesn't.
- G2. The library on monitor 2 looks cozy and alive, and the pull-out → inspect → open interaction feels smooth (60 fps while animating).
- G3. Near-zero cost when idle: GPU ≈ 0 %, CPU < 1 %, RAM < 300 MB for the Display process.
- G4. Bulgarian titles/authors/summaries render correctly everywhere and can be searched.
- G5. Survives real life: offline, missing covers, failed wallpaper embedding, full-screen games, reboots.

### 1.3 Non-goals (v1) — explicitly out of scope

Camera angles other than front view, a room/environment around the bookcases, UI localisation,
AI-written summaries, barcode/webcam scanning, cloud sync or multi-device, reading progress/ratings/loans,
macOS/Linux, an installer (v1 ships as a portable folder), a Hardcover.app or bookshop-scraping provider.

---

## 2. Architecture

### 2.1 Processes

```
 ┌────────────────────────┐   named pipe    ┌────────────────────────┐
 │ DISPLAY (always on)    │◄───────────────►│ MANAGER (on demand)    │
 │ LibraryDisplay.exe     │ library-changed │ LibraryDisplay.exe     │
 │ 3D scene on monitor 2  │ settings-changed│   --manager            │
 │ wallpaper or window    │                 │ search/add/edit/       │
 │ tray icon + menu       │                 │ genres/settings        │
 └───────────┬────────────┘                 └───────────┬────────────┘
             └────────────────┬─────────────────────────┘
          %LOCALAPPDATA%\LibraryDisplay\
            library.db (SQLite, WAL) · covers\ · spines\ (cache) · backups\ · settings.json · logs\
```

- **Display** is the default launch. It renders the scene, owns the tray icon (Godot `StatusIndicator` +
  `PopupMenu`), hosts the named-pipe server, and launches the Manager (`--manager`) on demand.
- **Manager** is a normal top-level window. It works standalone too (changes are picked up when the Display
  next starts). Single instance per user (named mutex); launching it again focuses the existing window.
- **Why two processes:** in wallpaper mode the Display sits behind the desktop icons and cannot receive
  keyboard focus, so typing must happen in a normal window; separate processes also avoid Godot
  multi-window focus quirks after the Display window is re-parented, and isolate crashes.

### 2.2 Code layout

```
libraryDisplay/
  LibraryDisplay.sln
  src/
    LibraryDisplay.Core/          plain .NET class library — NO Godot dependency
    LibraryDisplay.Core.Tests/    xUnit tests for Core
  game/                           Godot project (project.godot + LibraryDisplay.csproj → references Core)
    scenes/  scripts/  assets/fonts/  assets/textures/  demo/
  tools/                          screenshot scenarios, perf measurement script
  .10x/                           team state (specs, ADRs, decisions, reviews)
```

**Core** (engine-free, fully unit-testable): domain model, SQLite repository + migrations, metadata providers
(Open Library, Google Books), format normalisation, dimension parsing, genre suggestion, summary
shortening, spine-colour extraction (operates on raw RGBA pixel buffers), rainbow ordering, shelf layout,
settings model, IPC message contracts.

**Godot layer**: scene (bookcases, book meshes, camera rig, interaction state machine), spine-texture baking,
image decoding/re-encoding (Godot `Image`: JPEG/PNG/WebP), desktop integration (wallpaper embedding,
input forwarding, monitor placement, see-through, pause detection), tray, Manager screens.

### 2.3 Runtime versions

Godot **4.7.2 .NET** (current stable on 2026-12-04; 4.8 is in beta) with the **.NET 10 SDK** (current LTS).
GodotSharp 4.7.2 targets `net8.0`, so the projects target `net8.0` and run on the installed .NET 10 runtime;
.NET 8 itself went out of support in November 2026, so it is not installed unless the M0 spike shows it is needed.
When Godot 4.8 (which requires .NET 10) is stable, upgrade and retarget to `net10.0`. Recorded in ADR-001 and
pinned in `global.json`. Renderer: **Compatibility (OpenGL 3.3)** — lightest on the GPU and the renderer with
reliable per-pixel window transparency on Windows.

### 2.4 Inter-process messages

Named pipe `\\.\pipe\LibraryDisplay.<suffix>` hosted by the Display, where `<suffix>` is the first 12 hex characters
of SHA-256(current user SID); ACL = current user only.
UTF-8 JSON, one message per line, max 4 KB, unknown types ignored:

| Message | Sender | Effect in Display |
|---------|--------|-------------------|
| `{"type":"library-changed","bookId":123,"change":"added"\|"updated"\|"removed"}` | Manager | Reload library; for `added`, glide to that genre and slide the book into its slot |
| `{"type":"settings-changed"}` | Manager | Re-read `settings.json` and apply (mood, background, monitor, mode) |

If the Display is not running, the Manager's sends fail silently (data is already in the database).

---

## 3. The 3D scene

### 3.1 Camera and carousel

- Perspective camera, front view, framing the centred bookcase with ~15 % of each neighbour visible.
- The camera rig moves horizontally; bookcases stay put, so the perspective of their inner side walls changes
  as they pass (this is what sells the 3D). Glide: ~0.4 s, ease-out with a slight overshoot.
- Navigation: click a genre sign (above each bookcase), click ◄ ► edge arrows, or mouse wheel. In window mode
  also ← → keys. The carousel does not wrap around.
- One **bookcase unit** per genre by default; a genre with more books than one unit holds grows into 2+
  adjacent units under one genre sign. **Empty genres are hidden.**

### 3.2 Bookcase

Cozy painted wood, simplified bevels. One unit: inner width 90 cm, 5 shelves, 30 cm clear height per shelf,
28 cm deep, genre sign on top. Books taller than the clear height are scaled down to fit (rare; logged).

### 3.3 Shelf ordering and layout

- **Rainbow order:** spine colours converted to OKLCH. Chroma < 0.04 → "neutral" group, placed after all
  colours, ordered light → dark (white → grey → black). Others ordered by hue starting at red
  (red → orange → yellow → green → blue → purple), ties by lightness.
- **Packing:** left → right, top shelf first, 1.5 mm gap between books; a book that does not fit starts the next
  shelf; a full unit starts the next unit of the same genre. Pure function in Core
  (`ShelfLayout.Compute(books, unitSpec) → placements`), deterministic, unit-tested.

### 3.4 Book models (by format)

Real proportions from API dimensions/page count when available, otherwise format defaults.
For the three paper formats, thickness = `pages × k + covers` (table below), clamped to 6–80 mm; unknown page
count → 320. Kindle and audiobook thicknesses are fixed. API-provided dimensions override the defaults.

| Format | Default H × W | Thickness rule | Model |
|--------|---------------|----------------|-------|
| Hardcover | 23.5 × 15.5 cm | pages × 0.05 mm + 6 mm boards | Boards overhang the page block, slightly rounded spine, two thin spine bands |
| Paperback (trade) | 21.5 × 13.5 cm | pages × 0.055 mm + 1 mm | Flush edges, flat spine |
| Mass market | 17.5 × 10.8 cm | pages × 0.06 mm + 0.6 mm | Small and chunky, flat spine |
| Kindle / eBook | 17.5 × 11.5 cm | fixed 8 mm | Slim e-reader device standing on edge; title on a small label strip on the edge facing out |
| Audiobook | 12.5 × 14.2 cm | fixed 10 mm | Slim case (CD-case-like) with a small headphone mark on the spine |

Meshes are generated procedurally (Godot `SurfaceTool`) per format and size; identical shapes share meshes.

### 3.5 Spines, covers and text

- **Spine texture** baked once per book (cached PNG in `spines\`, re-baked when title/colour/format changes):
  spine colour, title + author auto-fitted along the spine, text colour black or white by contrast.
  Direction: top-to-bottom by default; a global setting flips it to bottom-to-top.
- **Front cover:** the downloaded cover image. **Back cover:** spine colour with a subtle texture.
  **Page edges:** cream paper texture.
- **Fonts (bundled, SIL OFL, full Cyrillic):** *Sofia Sans* (UI, spines; designed with Bulgarian letterforms)
  and *PT Serif* (summary page). Godot text nodes get the book's language (`bg`, `en`, …) so fonts with
  Bulgarian-localised glyph forms use them.
- **No cover available:** a generated plain cover in the spine colour with the title and author.

### 3.6 Interaction state machine

```
Idle ──hover──► Hovered ──click──► PullingOut ──► Inspecting ──[Open]──► Opening ──► Open
  ▲                                     │             │  ▲                               │
  └──────────── PuttingBack ◄───────────┴─[Put back]/click away/Esc   └────[Close]───────┘
```

- **Hover:** the book lifts ~3 mm and gets a soft outline glow in the mood's accent colour.
- **Pull out (~0.9 s):** tips out from the top (pivot near the bottom-back edge, as if a finger hooked the top of
  the spine), slides forward out of the shelf, rises and floats to the inspection spot in front of the bookcase,
  turning cover-first. The rest of the scene dims slightly.
- **Inspect:** drag to turn (free yaw, pitch limited to ±35°); releasing leaves it where it is.
  A small floating panel shows **[Open] [Put back]**.
- **Open:** the front cover hinges open ~160°; the inside page shows title, author, format and summary
  (Cyrillic-safe). **Kindle:** the device's screen switches from the cover to the summary page instead.
  **Audiobook:** the case opens like a CD case with the summary on the inside of the lid. Button becomes **[Close]**.
- **Put back:** reverse path into its slot (~0.7 s). Triggered by the button, clicking empty space, or Esc
  (window mode). Selecting a different book puts the current one back first. One book out at a time.
- **Travelling** (from search, §3.8) is a separate state: input is ignored until arrival, then it hands over to
  *Inspecting* (book picked) or *Idle* (genre picked).

### 3.8 Bookcase search and travel

**Opening the search.** A wallpaper cannot receive typing, so search happens in a small pop-up search box
(a separate native top-level window owned by the Display process, positioned at the top-centre of the
Display's monitor). It opens from:
- a magnifier sign at the bottom-right of the scene (mouse, works in wallpaper mode),
- tray → **Find a book…**,
- a global hotkey, default **Ctrl+Alt+F** (changeable in settings; if another app already owns it, the hotkey is
  disabled and settings say so),
- in window mode also **Ctrl+F** or **/**.
Esc or clicking outside closes it. If the M0 spike shows a native pop-up cannot be shown while the main window is
embedded as wallpaper, the fallback is the Manager process in a compact `--search` mode (same UI, ~1–2 s to open).

**Matching** (pure function `LibrarySearch.Query(text, library) → results` in Core):
- Fields: title, subtitle, authors, genre names.
- Case-insensitive; Latin diacritics ignored; Cyrillic case-folded.
- **Latin ↔ Cyrillic transliteration** (Bulgarian Streamlined System): the query is also matched in the other
  script, so `vazov` finds *Вазов* and `под игото` / `pod igoto` both find *Под игото*.
- Ranking: title starts with query > a title word starts with query > author word starts with query > genre name
  match > substring anywhere. Ties → title order. Results update as you type (top 8), each showing a mini spine
  colour chip, title, author and genre. ↑ ↓ Enter or click picks.

**Travel** (distance `d` = number of bookcase units between the centred unit and the target unit):
- If a book is pulled out, it is put back first (quick 0.3 s version).
- `d ≤ 2` → **glide**: the normal carousel glide, 0.4 s + 0.15 s per unit, ease-out.
- `d ≥ 3` → **collapse travel**: the units in between shrink sideways into thin slivers (~8 % width) in a quick
  staggered wave, the row whooshes to the target (ease-in-out, ~1.0 s total regardless of distance), then the
  slivers spring back to full width (~0.35 s) as the target settles in the centre.
- **Arrival:** the target bookcase does a small settle bounce. A picked **book** glows and is then pulled out
  automatically (enters *Inspecting*); a picked **genre** makes its sign glow briefly.
- Clicking or scrolling during travel is ignored until arrival (no queued trips).

### 3.9 Look, moods and background

- Warm key light from the top-left, soft fill, one directional shadow, vignette tinted by the mood.
- **Moods** (tray → Mood ▸, and in Manager settings). Each mood sets background colour, accent/glow colour and light warmth:

| Mood | Background | Accent / glow |
|------|-----------|---------------|
| Midnight (default) | `#0F1B3D` dark blue | `#8FB8FF` |
| Dusk | `#2A1840` purple | `#D2A8FF` |
| Forest | `#10291E` green | `#9FE0A8` |
| Ember | `#2E1A10` warm amber/brown | `#FFC27A` |
| Slate | `#1C1F24` charcoal | `#E0E0E0` |
| Custom | user colour picker | same hue in OKLCH with L = 0.82 and C = min(C, 0.12) |

- **Background style, per mood:** `Solid` or `See-through` with an opacity slider (10–90 %, default 60 %).
  - Window mode, see-through: real per-pixel window transparency; the mood colour is drawn at the chosen opacity.
  - Wallpaper mode, see-through: nothing is "behind" a wallpaper, so the Display draws the user's current
    Windows wallpaper for that monitor (read via `IDesktopWallpaper`; fill/fit/stretch/centre honoured,
    tile/span treated as fill) under the mood tint. Re-checked on start, on mood change, and every 5 minutes.
    If unreadable → solid.

---

## 4. Adding and managing books (Manager)

### 4.1 Add flow

1. **Search** title / author / ISBN (Cyrillic OK). ISBN-10/13 detected automatically (hyphens/spaces ignored, checksum validated) → exact edition lookup.
2. **Pick the work** from results (cover thumbnail, title, author, first year, language).
3. **Pick the format you own:** Hardcover · Paperback · Mass market · Kindle/eBook · Audiobook.
4. **Pick your edition's cover** from editions of that format (normalised, §4.3). If none match, all covers of
   the work are offered. Kindle: APIs rarely list Kindle editions, so the work's covers are offered (ebook covers
   normally match print) and the e-reader model is used.
5. **Confirm details** (all editable): title, subtitle, authors, language, genre (auto-suggested), spine colour
   (auto, with colour picker), summary (auto-shortened), page count.
6. **Save** → stored, cover saved locally, Display notified → the book slides into its slot.

Duplicate check: same ISBN-13 + format already in the library → warning with "Add anyway" / "Cancel".

### 4.2 Metadata sources (merged by ISBN)

| Source | Needs | Used for |
|--------|-------|----------|
| **Open Library** (default) | nothing | `search.json`, `works/{id}/editions.json`, `works/{id}.json` (description, subjects), `isbn/{isbn}.json`, covers via `covers.openlibrary.org/b/id/{id}-L.jpg` |
| **Google Books** (optional) | user's own free API key (keyless access currently returns HTTP 429) | `volumes?q=` / `isbn:` — better coverage of Bulgarian and recent books, descriptions, categories, page counts, dimensions |
| **Manual** (always available) | — | Any title in any script; cover from an image file (drag & drop / browse) or an image URL (e.g. copied from a Bulgarian bookshop page) |

Research note (2026-12-03): Open Library found *Под игото* with a cover but not *Тютюн* (Dimov), so Bulgarian
books will often need Google Books or manual entry. Manual entry is a first-class path, not an afterthought.

Network etiquette: HTTPS only, 10 s timeout, max 1 request/second per provider, responses cached for the
Manager session, generic `User-Agent: LibraryDisplay/1.0`.

### 4.3 Format normalisation (Open Library `physical_format` is free text)

Case-insensitive, trimmed, first matching rule wins:

| Normalised | Matches (substring) |
|-----------|----------------------|
| Mass market | `mass market` |
| Hardcover | `hardcover`, `hardback`, `hard cover`, `library binding`, `school & library`, `leather`, `bonded leather`, `gebundene`, `tapa dura`, `capa dura`, `твърда` |
| Paperback | `paperback`, `softcover`, `soft cover`, `trade paper`, `flexibound`, `turtleback`, `capa comum`, `rústica`, `taschenbuch`, `мека` |
| Kindle / eBook | `kindle`, `ebook`, `e-book`, `epub`, `electronic`, `digital` (when not audio), `pdf` |
| Audiobook | `audio`, `cd`, `cassette`, `mp3` |
| Unknown | anything else, or empty (183 of 482 Hobbit editions were empty) |

"Unknown" editions are listed under every format choice, after the exact matches.

### 4.4 Auto-fill rules

- **Genre:** default list (English names; add / rename / reorder / delete in Manage → Genres):
  Fantasy · Science Fiction · Mystery & Thriller · Romance · Historical Fiction · Literary Fiction · Classics ·
  Horror · Young Adult · Children's · Biography & Memoir · History · Science & Nature · Self-help · Poetry ·
  Comics & Graphic Novels · Non-fiction · **Other**. Each genre has keyword lists in **English and Bulgarian**
  (e.g. Fantasy: `fantasy, фентъзи`; Science Fiction: `science fiction, sci-fi, научна фантастика`;
  Mystery & Thriller: `mystery, crime, detective, thriller, криминал, трилър`); users can add keywords.
  Subjects/categories are matched case-insensitively; the genre with the most hits wins, ties → list order, none → Other.
  Deleting a genre moves its books to Other; Other cannot be deleted.
- **Spine colour:** cover downscaled to 64 × 96, k-means (k = 5, OKLab, deterministic seeding, 10 iterations);
  cluster score = pixel share × (1 + chroma), with pixels in the left 12 % strip counted twice (spines usually
  continue the cover's left edge). Highest score wins. A manual override is kept across edits (`spine_color_manual`).
- **Summary:** strip HTML tags/entities, collapse whitespace; split into sentences at `. ! ? …` followed by
  whitespace and an upper-case letter (Latin or Cyrillic) or end of text; take whole sentences until 3 sentences
  or 450 characters; if the first sentence alone exceeds 450 characters, cut at a word boundary and add "…".
  The full blurb is stored (`description_raw`) so the summary can be regenerated. An edited summary is never overwritten.

### 4.5 Manage library

List of all books (filter by genre/format/text) → edit any field, change cover (pick another edition, file or URL),
delete (with confirmation). Genres editor. Settings: Google Books API key, mood + background style, monitor,
wallpaper/window mode, spine text direction, start with Windows, pause on battery.

---

## 5. Data and storage

Location `%LOCALAPPDATA%\LibraryDisplay\`. SQLite via `Microsoft.Data.Sqlite`, WAL mode, `busy_timeout = 3000`,
foreign keys on, parameterised queries only. Schema version in `PRAGMA user_version`; ordered migrations in Core.

```sql
CREATE TABLE genres (
  id          INTEGER PRIMARY KEY,
  name        TEXT    NOT NULL UNIQUE,
  sort_order  INTEGER NOT NULL,
  keywords    TEXT    NOT NULL DEFAULT '',     -- comma-separated, EN + BG
  is_other    INTEGER NOT NULL DEFAULT 0       -- exactly one row = 1
);

CREATE TABLE books (
  id                  INTEGER PRIMARY KEY,
  title               TEXT    NOT NULL,
  subtitle            TEXT,
  authors             TEXT    NOT NULL DEFAULT '',   -- display string, "; "-separated
  language            TEXT,                          -- ISO 639-1 ('bg', 'en', ...) or NULL
  format              TEXT    NOT NULL CHECK (format IN ('hardcover','paperback','mass_market','ebook','audiobook')),
  isbn13              TEXT,
  isbn10              TEXT,
  source              TEXT    NOT NULL CHECK (source IN ('openlibrary','googlebooks','manual')),
  source_ref          TEXT,                          -- OL edition/work key or Google volume id
  page_count          INTEGER,
  height_mm           REAL,                          -- NULL → format default
  width_mm            REAL,
  thickness_mm        REAL,
  cover_file          TEXT,                          -- relative to covers\ ; NULL → generated cover
  spine_color         TEXT    NOT NULL,              -- '#RRGGBB'
  spine_color_manual  INTEGER NOT NULL DEFAULT 0,
  genre_id            INTEGER NOT NULL REFERENCES genres(id),
  summary             TEXT    NOT NULL DEFAULT '',
  summary_manual      INTEGER NOT NULL DEFAULT 0,
  description_raw     TEXT,
  added_at            TEXT    NOT NULL               -- ISO-8601 UTC
);
CREATE INDEX ix_books_genre  ON books(genre_id);
CREATE INDEX ix_books_isbn13 ON books(isbn13);
```

- **Covers:** re-encoded locally (JPEG, max 1200 px tall) as `covers\{bookId}.jpg`; originals are not kept.
- **Backups:** on Display start, if the DB changed since the last backup, SQLite online backup to
  `backups\library-YYYYMMDD-HHMMSS.db`; keep the newest 5.
- **settings.json:** monitor (device name, with index fallback), mode, mood, custom colour, per-mood background
  style + opacity, spine text direction, search hotkey (default Ctrl+Alt+F), start-with-Windows, pause-on-battery,
  max fps (60), Google API key as a
  **DPAPI (CurrentUser)-encrypted** base64 blob.

---

## 6. Desktop integration

### 6.1 Placement

- **Monitor:** chosen by device name (default: the first non-primary monitor, i.e. `\\.\DISPLAY2` on the user's
  machine at (1920, 6)); falls back to primary if missing. Re-applied on display-configuration changes.
- **Wallpaper mode (default):** classic WorkerW technique — send `0x052C` to `Progman`, locate the WorkerW
  behind the icons, `SetParent` the Display window into it, position it at the monitor's rectangle converted to
  the parent's client coordinates (handles negative/offset monitors). Windows 11 24H2+ moved that window under
  `Progman`; the implementation detects both layouts, but only the Windows 10 layout can be verified on the
  user's machine (Windows 10 19045) — 24H2 support is best-effort and documented as such.
- **Input forwarding (wallpaper mode):** a low-level mouse hook (`WH_MOUSE_LL`) on a dedicated thread. When the
  window under the cursor belongs to the desktop shell (`SysListView32` / `SHELLDLL_DefView` / `WorkerW` /
  `Progman`) and the cursor is on our monitor, move/button/wheel events are queued and injected into Godot on
  the main thread (`Input.ParseInputEvent`) in local coordinates. The hook never swallows events (always
  `CallNextHookEx`) and does nothing slow inside the callback. Desktop icons on that monitor stay on top — the
  user is advised to keep that monitor clear or hide icons. No keyboard in wallpaper mode; every action has a mouse path.
- **Window mode (fallback):** borderless window filling the chosen monitor, normal z-order, keyboard enabled.
  If wallpaper embedding fails at start, the Display falls back to window mode automatically and shows a tray notification.

### 6.2 Power

- Godot low-processor mode: frames are drawn only while something changes; `max_fps = 60` while animating.
- **Fully paused** (rendering loop disabled, tweens paused) when: a full-screen app/game covers the Display's
  monitor (`SHQueryUserNotificationState` + foreground-window-covers-monitor check every 2 s), the session is
  locked, the user picks tray → Pause, or (optional, off by default) the PC is on battery.
- Budgets: idle GPU ≈ 0 %, idle CPU < 1 %, Display RAM < 300 MB, pull-out/open animations at 60 fps on the user's machine.

### 6.3 Startup

"Start with Windows" writes/removes `HKCU\Software\Microsoft\Windows\CurrentVersion\Run\LibraryDisplay` pointing
at the Display exe. On start the library fades in (no long intro).

---

## 7. Errors and edge cases

| Situation | Behaviour |
|-----------|-----------|
| API timeout / error / offline | Manager shows a clear message and offers manual entry; Display unaffected (fully local) |
| Google Books key missing | Google source hidden; a hint in settings explains the benefit for Bulgarian books |
| Google Books 403/429 | Message "Google Books quota reached — try later or add manually"; Open Library still used |
| No cover anywhere | Generated plain cover (spine colour + title) |
| Cover URL not an image / > 10 MB / > 4000 px | Rejected with a message; nothing saved |
| Database locked | Retried via busy timeout; then a message, no data loss |
| Database corrupt on open | Display offers restoring the newest backup (renames the bad file, never deletes it) |
| Wallpaper embedding fails | Automatic window mode + tray notification + log entry |
| Chosen monitor unplugged | Moves to primary; returns when the monitor comes back |
| Very long titles / huge page counts | Spine text auto-shrinks then ellipsises; thickness clamped to 80 mm |
| Mixed scripts (Latin + Cyrillic) | Rendered with the same bundled fonts (both scripts covered) |

Logs: rolling text files in `logs\` (7 days); never contain the API key or mouse data.

---

## 8. Security and privacy

- No telemetry, no accounts. The only network calls are to Open Library, Google Books (if keyed) and user-supplied cover URLs.
- Google Books API key: DPAPI-encrypted at rest, sent only to `googleapis.com` over HTTPS, never logged.
- All API/user text is shown as plain text (no BBCode/HTML interpretation); HTML is stripped from blurbs.
- Downloaded images: http/https only, size/dimension limits above, decoded by Godot `Image`, re-encoded before saving.
- Named pipe restricted to the current user; messages size-limited and schema-checked.
- The mouse hook only reads positions/buttons/wheel; it stores and logs nothing.
- SQL: parameterised statements only.

---

## 9. Testing strategy

- **Core unit tests (xUnit), no network:** format normalisation table (§4.3), ISBN parsing/checksums,
  dimension parsing (cm/inches), thickness rules, genre suggestion (EN + BG keywords), summary shortening
  (Latin, Cyrillic, HTML, long first sentence), colour extraction on synthetic pixel buffers, rainbow ordering,
  shelf layout packing, search ranking + Latin↔Cyrillic transliteration, travel planning (glide vs collapse by
  distance), repository + migrations on a temp database, provider JSON parsing against **recorded
  fixtures** (Open Library search/editions/work, Google Books volumes), IPC message (de)serialisation.
  Live-API smoke tests exist but are excluded by default.
- **Screenshot mode:** `LibraryDisplay.exe --screenshot <scenario> --out <file.png>` renders a seeded demo library
  (~60 books, generated covers, Bulgarian and English titles, every format) in states: idle, hover, pulled-out,
  open (book, Kindle, audiobook), each mood, see-through, search pop-up, mid-collapse travel. Used for visual review in QA.
- **Manual checklist:** wallpaper embedding on DISPLAY2, click/drag/wheel forwarding, fallback to window mode,
  full-screen pause/resume, lock/unlock, monitor unplug, start with Windows, measured idle GPU/CPU/RAM
  (Windows performance counters over 60 s).

---

## 10. Delivery plan (milestones, risk first)

| Milestone | Content | Exit criterion |
|-----------|---------|----------------|
| **M0 Toolchain + spikes** | Install .NET SDK + Godot .NET; spike A: Godot window embedded as wallpaper on DISPLAY2 with click forwarding, plus a native pop-up window opened while embedded; spike B: see-through window (Compatibility renderer); spike C: idle GPU/CPU in low-processor mode | All proven, or a new ADR adjusting the design (e.g. window mode becomes the default, or search uses the Manager `--search` fallback) |
| **M1 Core** | Model, storage + migrations, providers, normalisation, genre, summary, colour, layout + tests | Core tests green |
| **M2 Static scene** | Bookcases, format meshes, spine baking, layout → scene, carousel + navigation, moods (solid), demo library, screenshot mode | Screenshots of all genres/formats/moods look right |
| **M3 Interaction** | Hover glow, pull out, inspect drag, open/close (book, Kindle, audiobook), put back, window-mode keys, search pop-up + glide/collapse travel | Smooth at 60 fps; screenshots of each state |
| **M4 Manager** | Search → format → edition → confirm → save; manual entry (file/URL); manage list; genres editor; settings | Add an English and a Bulgarian book end-to-end |
| **M5 Desktop** | Tray, IPC, wallpaper mode + input forwarding, search hotkey + pop-up in wallpaper mode, see-through (both modes), pausing, start with Windows, backups, logs | Manual checklist passes on the user's machine |
| **M6 Verify + package** | QA report, security review, perf measurement, Godot Windows export to a portable folder/zip | QA + security sign-off |

## 11. Risks

| Risk | Likelihood | Mitigation |
|------|-----------|------------|
| Godot window misbehaves when re-parented under WorkerW | Medium | Spike first (M0); reference implementations exist (Lively, ohkashi/LiveWallpaper); window mode fallback |
| Per-pixel transparency flaky with some drivers | Low–Medium | Compatibility renderer; spike B; solid background remains the default |
| Bulgarian book metadata coverage poor | High | Google Books (keyed) + first-class manual entry with cover file/URL |
| Windows 11 24H2+ wallpaper layering | Medium (future) | Detect both layouts; documented as best-effort until tested on 24H2 |
| Low-level mouse hook removed by Windows if slow | Low | Callback only enqueues; work happens on the main thread |
| Idle cost higher than budget | Low | Spike C measures early; render loop disabled when paused |
| Native pop-up window misbehaves while the main window is embedded | Medium | Covered by spike A; fallback = Manager `--search` compact mode |
| Search hotkey already taken by another app | Low | Configurable; failure shown in settings; magnifier sign + tray always work |

---

## 12. Changes from the M2 checkpoint (user, 2026-12-04)

Supersede the matching parts of §3.1, §3.3 and §3.6.

1. **Spread over shelves (§3.3):** a genre's full units still pack top shelf first; its last (or only) unit
   spreads its books evenly over all five shelves (contiguous runs that minimise the fullest shelf). Book runs
   alternate left/right alignment per shelf. Pure rule in Core (`ShelfLayout`).
2. **Decorations:** empty shelf space gets decorations, placed automatically and deterministically by Core
   (`DecorationPlanner`): bookends at the open end of a book run, small potted plants/succulents, candles, a warm
   lamp (≤ 1 per unit), ornaments (books lying flat, small globe, hourglass, picture frame) and small brick-built
   toy figures (snowman, tree, robot, duck). Setting `ShowDecorations` (default on).
3. **Manual order by dragging:** in the focus view a book can be dragged to any shelf position of its genre. The
   genre then keeps the user's arrangement (`genres.order_mode = manual`, `shelf_positions` table: slot = unit ×
   shelves + shelf, position on the shelf); a full shelf pushes its last book on to the next shelf. A "Sort by
   colour" button returns the genre to rainbow order. Books added later go to the end of the arrangement.
4. **Focus view (§3.1/§3.6):** clicking a bookcase zooms in until the unit fills the screen width (≈ 2 shelves
   visible, titles readable). The wheel scrolls up/down the shelves; ◄ ► move to the next unit while staying
   focused; a 3D "All bookcases" button, right-click or Esc return to the overview. Book interaction (M3) happens
   in the focus view.
5. **Readability:** spine text uses more of the spine's thickness.
