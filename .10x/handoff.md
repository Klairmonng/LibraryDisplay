# Handoff

**From:** Brainstorming (all roles)
**To:** Brainstorming → approaches & design presentation
**Feature slug:** `library-display`

## User answers so far (2026-12-03)

1. **Book display:** Spines out. Spines are generated from the cover colour + title; the real cover is shown when a book is pulled out.
2. **Navigation:** Side-by-side carousel: one bookcase per genre in a row that slides left/right; neighbours peek in at the edges.
3. **"Drawn out like a hand would"** = PULLED OUT of the shelf as if by an invisible hand (NOT a hand-drawn art style).
   Selecting a book: it's pulled out → can be inspected (turned around) → an Open/Close button opens the cover so
   the summary can be read on the inside pages.
4. **Art style:** Cozy stylized 3D (simplified shapes, painted wood, soft warm light, gentle shadows; crisp real covers).
5. **Background:** Mood colour (dark blue default; purple, green, ...). **Switchable in settings** between solid and see-through tint.
6. **Summary source:** API blurb (Open Library / Google Books), auto-shortened to ~3-4 sentences, editable.
7. **Bulgarian:** Many books are Bulgarian (Cyrillic titles/authors/summaries). Must support Cyrillic data + search.
   The **interface stays English only**; it is not localised.

## Research facts gathered

- Open Library (keyless): ISBN lookup, per-edition covers, `physical_format` is free text and messy
  (e.g. "Paperback"/"paperback", "Mass Market Paperback", "Audio CD", "ebook", "Epub", 183/482 editions blank for The Hobbit),
  `physical_dimensions` sometimes present, `number_of_pages` usually present, work `description` often present.
- Open Library Bulgarian coverage is sparse: "Под игото" found (with cover); "Тютюн" (Dimov) not found.
- Google Books keyless requests currently fail with HTTP 429 (the shared anonymous daily quota is exhausted), so the user's own free API key is required.
- Godot 4 per-pixel transparency on Windows is reported reliable with the Compatibility (OpenGL) renderer and flaky with Forward+/Mobile.
- Godot-as-live-wallpaper via C# P/Invoke (WorkerW) has been reported working; Lively lists Godot games as wallpapers.
- Windows 11 24H2 changed the wallpaper window layering (Lively shipped a fix). The user is on Win10 19045, but we should detect both layouts.

## Update 2026-12-04: brainstorming complete

- Tech stack: **C# + Godot 4 (.NET), Compatibility (OpenGL) renderer**, chosen over raylib, native C++ and a web wallpaper.
- All four design sections approved: (1) structure: Display + Manager processes, shared SQLite; (2) 3D scene + pull-out/inspect/open;
  (3) adding books: Open Library + optional Google Books key + manual entry, EN/BG genre keywords; (4) desktop: wallpaper on monitor 2 with
  input forwarding, window fallback, moods with solid/see-through per mood, render-on-demand + full-screen pause.
- Spec: `.10x/specs/2026-12-04-library-display-design.md`.
- **Next role:** CTO + PM (Phase 1), once the user approves the spec. The first ADR (Godot/.NET versions, two-process design) belongs in Phase 2.
