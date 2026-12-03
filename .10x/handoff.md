# Handoff

**From:** Principal Architect + Staff Engineer (Phase 2, Design) — 2026-12-04
**To:** Engineering Manager + Senior Engineer (Phase 3, Planning)
**Feature slug:** `library-display`

## Read first
- Spec: `.10x/specs/2026-12-04-library-display-design.md` (milestones §10, risks §11)
- ADR-001 (engine/runtime), ADR-002 (processes/storage/Core), ADR-003 (desktop embedding/input/see-through/pop-up),
  ADR-004 (metadata sources/Bulgarian)
- Components, flows, threading, failure modes: `decisions/architect/library-display.md`
- Standards + dependency allow-list: `decisions/staff-engineer/library-display.md`

## Planning guidance
- Sequence risk first: M0 spikes A (embedding + forwarding + pop-up while embedded), B (see-through), C (idle cost),
  plus D (Microsoft.Data.Sqlite native library loads in a Godot run and in an export).
- Core (M1) can be built and tested before the Godot toolchain exists (needs only the .NET SDK).
- Tasks ≤ half a day each, each with a verification step.
