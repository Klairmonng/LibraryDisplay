# ADR-002: Two processes (Display + Manager), shared SQLite, engine-free Core library

**Status:** Accepted
**Date:** 2026-12-04
**Feature:** library-display
**Author:** 10x-Team (Architect + Staff Engineer)

## Context
The Display runs all day, usually embedded behind the desktop icons, where it cannot get keyboard focus. Adding and
editing books needs text input, lists and dialogs. Both need the same library data. Most of the logic (format
normalisation, genre suggestion, colour extraction, layout, search, transliteration, providers) is pure computation
that must be heavily tested and must survive engine upgrades.

## Decision
1. **One executable, two processes.** Default launch = **Display** (scene, tray, pipe server, search pop-up).
   `--manager` = **Manager** (normal window). Single instance each (named mutexes).
2. **Storage:** SQLite (`Microsoft.Data.Sqlite`) in WAL mode with `busy_timeout = 3000`; covers/spines as files;
   `settings.json` for settings. All in `%LOCALAPPDATA%\LibraryDisplay\`.
3. **Change notification:** a per-user named pipe hosted by the Display; JSON-lines messages
   (`library-changed`, `settings-changed`). The database is the source of truth; messages are hints, so a missed
   message only means a later refresh.
4. **`LibraryDisplay.Core`**: a plain .NET class library with **no Godot reference**, holding the domain model,
   repository + migrations, providers, normalisation, genre suggestion, summary shortening, colour extraction
   (on raw RGBA buffers), rainbow ordering, shelf layout, search + transliteration, travel planning, settings and IPC
   contracts. Image decoding stays in Godot (`Image`: JPEG/PNG/WebP), so Core needs no imaging library.

## Alternatives Considered
| Alternative | Pros | Cons | Why Not |
|-------------|------|------|---------|
| Single process, Manager as a second Godot window | One process, shared memory | Godot multi-window focus/ownership after re-parenting the main window is risky; a crash takes both down | Isolation wins |
| Manager as a separate WPF/Avalonia app | Mature form controls | Second UI stack and build; duplicated styling | Godot UI is sufficient; one stack |
| JSON file instead of SQLite | Human-readable, zero dependencies | Two writers need locking; partial-write risk; weaker querying | SQLite gives atomicity + concurrency for free |
| Logic inside Godot scripts | Fewer projects | Untestable without the engine; coupled to engine upgrades | Testability is a hard requirement |
| File watcher instead of a named pipe | No server | Fires on every WAL write; noisy and laggy | Pipe is explicit and cheap |

## Consequences
### Positive
- Core is unit-testable with plain `dotnet test`, fast and deterministic.
- A Manager crash cannot take the wallpaper down; the Manager works even when the Display is not running.
### Negative
- Opening the Manager starts a second Godot process (~1–2 s, extra RAM while open).
- Two processes write the same database → must rely on WAL + busy timeout and keep transactions short.
### Risks
- Schema drift between processes after an update → both run the same exe; migrations run at startup under an
  exclusive transaction, and the newer schema version is refused by an older binary with a clear message.

## Dependencies
- Depends on ADR-001 (Godot/.NET versions).
- Constrains: every feature puts its pure logic in Core first, with tests; Godot code is a thin adapter.
