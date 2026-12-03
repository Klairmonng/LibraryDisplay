# CTO — library-display (v1)

**Date:** 2026-12-04 · **Phase:** 1 (Strategy) · **Spec:** `.10x/specs/2026-12-04-library-display-design.md`

## Problem
The user owns a mixed English/Bulgarian physical + digital book collection and wants it on display as an
always-present, cozy 3D library on their second monitor: browsable by genre, ordered by colour, each book
inspectable (pull out → turn → open → summary). Today nothing shows "my own shelves" in this form.

## Build vs buy — verdict: **BUILD**
| Option | Why not |
|--------|---------|
| Catalogue apps (Libib, Goodreads, StoryGraph, Calibre) | Catalogue only; no 3D shelf, no wallpaper presence, weak Bulgarian edition data anyway |
| Wallpaper Engine / Lively + three.js web wallpaper | Handles wallpaper plumbing, but Chromium overhead (against the low-GPU goal), not C#/C++, adding books via APIs inside a wallpaper is awkward, data trapped in browser storage |
| Existing 3D bookshelf demos/templates | Web demos, no per-format models, no catalogue/API pipeline, no desktop integration |

The differentiating value (the experience) is exactly what no product offers, and the build is a personal
project with no opportunity cost against other products. Build is justified.

## Technology direction
- **C# + Godot 4.7.2 (.NET build)**, Compatibility (OpenGL 3.3) renderer; **.NET 10 SDK**; projects target `net8.0`
  (GodotSharp 4.7.2's target) and run on the .NET 10 runtime; move to Godot 4.8 + `net10.0` once 4.8 is stable.
  Details and alternatives: ADR-001.
- Windows 10/11 only. Local-first: SQLite + files in `%LOCALAPPDATA%`. No server, no accounts, no telemetry.
- Free, keyless metadata by default (Open Library); Google Books only with the user's own key.

## Strategic principles
1. **Experience over features** — the pull-out/inspect/open moment and the cozy look matter more than catalogue depth.
2. **Idle must be free** — render on demand; pause under full-screen apps. A wallpaper that costs GPU gets uninstalled.
3. **Never block on data** — manual entry is first-class (Bulgarian coverage is poor in free APIs).
4. **Risk first** — the riskiest unknowns (wallpaper embedding, see-through, idle cost, pop-up while embedded) are
   spiked in M0 before any feature work.

## Kill / pivot criteria
- If the Godot window cannot be embedded as wallpaper reliably on the user's Windows 10 machine (M0 spike A):
  ship with **window mode as the default** (borderless window on monitor 2) and revisit wallpaper mode later — the
  product still delivers most of its value. Record as a new ADR.
- If idle cost cannot reach the budget (GPU ≈ 0 %, CPU < 1 %) in Godot, re-evaluate the engine choice (ADR-001
  alternative: raylib) before M2.
