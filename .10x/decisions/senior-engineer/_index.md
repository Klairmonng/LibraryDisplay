# Senior Engineer — Decisions Index

## Cross-cutting principles
- Keep animation maths in Core (sampled plans), Godot only applies them.
- One input path for real and forwarded mouse events; never read the OS cursor position in scene logic.
- Review checklist applies to every task (rules in Core, interop isolated, no main-thread blocking, plain-text rendering, Cyrillic tests).

## Active features
- [`library-display`](library-display.md) — implementation approach for the tricky tasks + review checklist. Phase 3 done 2026-12-04.
