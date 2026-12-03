# Project Status — libraryDisplay

**Feature:** `library-display` (v1)
**Current phase:** Phase 3 — Planning complete; Phase 4 (M0) waiting on the toolchain install
**Last updated:** 2026-12-04

## Phase tracker

| Phase | State |
|-------|-------|
| 0. Brainstorming | Done: spec approved 2026-12-04 (incl. bookcase search addition) |
| 1. Strategy | Done: build verdict, stack, user stories, success criteria |
| 2. Design (ADRs) | Done: ADR-001..004, architect + staff-engineer decisions |
| 3. Planning | Done: task list below |
| 4. Implementation | Not started |
| 5. Verification | Not started |
| 6. Delivery | Not started |

## Environment facts (discovered 2026-12-03)

- Fresh project: `D:\Projects\libraryDisplay` was empty, not a git repo.
- Windows 10 Pro 19045. Two 1920x1080 monitors: DISPLAY1 primary at (0,0), DISPLAY2 at (1920,6).
- GPU: NVIDIA GeForce RTX 4060 (165 Hz primary).
- Tooling: git present; winget present; NO .NET SDK, NO Visual Studio / MSVC, NO CMake.

## Decisions so far

- Tech stack: C# + Godot 4.7.2 (.NET), Compatibility renderer, .NET 10 SDK, net8.0 target (ADR-001).
- Architecture: Display + Manager processes, SQLite WAL, engine-free Core (ADR-002); WorkerW + LL hook (ADR-003); metadata sources (ADR-004).

## Blockers

- Before Phase 4 (M0): the user installs the .NET 10 SDK and Godot 4.7.2 .NET (install steps given to the user 2026-12-04).

## Task list (detail: `decisions/engineering-manager/library-display.md`)

| Milestone | Tasks | State |
|-----------|-------|-------|
| M0 Toolchain + spikes | T0.1 scaffold · T0.2 SQLite in Godot · T0.3 embed · T0.4 forward + pop-up · T0.5 see-through · T0.6 idle cost | Not started (needs .NET 10 SDK + Godot 4.7.2 .NET) |
| M1 Core | T1.1–T1.10 | Not started (needs .NET 10 SDK only) |
| M2 Static scene | T2.1–T2.8 | Not started |
| M3 Interaction | T3.1–T3.6 | Not started |
| M4 Manager | T4.1–T4.7 | Not started |
| M5 Desktop | T5.1–T5.6 | Not started |
| M6 Verify + package | T6.1–T6.4 | Not started |
