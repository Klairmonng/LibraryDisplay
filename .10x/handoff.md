# Handoff

**From:** Engineering Manager + Senior Engineer (Phase 3, Planning) — 2026-12-04
**To:** SDE (Phase 4, Implementation) — starting with M0 / T0.1
**Feature slug:** `library-display`

## Blocked on
The user installing the toolchain (instructions given 2026-12-04):
- .NET 10 SDK (`winget install Microsoft.DotNet.SDK.10`)
- Godot 4.7.2 .NET (`winget install GodotEngine.GodotEngine.Mono`, or the ".NET" zip from godotengine.org)
Verify with `dotnet --list-sdks` and `godot --version` (or the Godot exe path) before T0.1.

## Order of work
1. T0.1 scaffold → T0.2–T0.6 spikes (record verdicts; write a new ADR if any spike fails).
2. M1 Core tasks can interleave with spikes (only need the .NET SDK).
3. Then M2 → M3 → M4 → M5 → M6 per `decisions/engineering-manager/library-display.md`.

## Must-read before coding
- Spec §2–§10; ADR-001..004; architect + staff-engineer + senior-engineer decision files.
- Review checklist: `decisions/senior-engineer/library-display.md`.

## Remember
- Write `decisions/sde/library-display.md` as tasks complete (what was built, deviations, tech debt).
- Ask the user for a free Google Books API key before T1.9/T4.2 (better Bulgarian coverage).
