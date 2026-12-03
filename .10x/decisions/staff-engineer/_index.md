# Staff Engineer — Decisions Index

## Cross-cutting principles
- Nullable on, warnings as errors in Core; pure functions for rules; Cyrillic-safe text handling.
- Result types for expected failures; exceptions caught and logged at boundaries.
- All Win32 interop isolated in `game/scripts/Desktop/Native/` with `[LibraryImport]`.
- Minimal dependency allow-list; OFL fonts with licences committed.

## Active features
- [`library-display`](library-display.md) — repo layout, code standards, cross-cutting concerns, dependency allow-list, testing + git conventions. Phase 2 done 2026-12-04.
