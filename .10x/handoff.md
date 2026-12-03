# Handoff

**From:** CTO + Product Manager (Phase 1, Strategy) — 2026-12-04
**To:** Principal Architect + Staff Engineer (Phase 2, Design)
**Feature slug:** `library-display`

## Context
- Spec (approved, incl. bookcase search §3.8): `.10x/specs/2026-12-04-library-display-design.md`.
- Verdict: BUILD. Stack: C# + Godot 4.7.2 .NET, Compatibility renderer, .NET 10 SDK, projects target net8.0.
- Scope + stories: `decisions/product-manager/library-display.md` (US1–US11, S1–S5, MoSCoW).
- Kill/pivot criteria: `decisions/cto/library-display.md` (wallpaper embedding fails → window mode default; idle budget fails → re-evaluate engine).

## What Design must produce
- ADRs: engine/runtime; process + storage architecture (incl. engine-free Core boundary); desktop embedding + input
  forwarding + see-through; metadata sources + Bulgarian strategy.
- Component design, data flow, threading model, failure modes; coding standards and cross-cutting concerns.

## Brainstorming facts still relevant
- Open Library: messy `physical_format`; Bulgarian coverage sparse. Google Books keyless → HTTP 429 (needs user key).
- User machine: Win10 19045, DISPLAY2 at (1920,6) 1920x1080, RTX 4060. No .NET/Godot installed yet.
