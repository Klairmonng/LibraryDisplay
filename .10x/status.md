# Project Status — libraryDisplay

**Feature:** `library-display` (v1)
**Current phase:** Phase 4 — Implementation: M0–M2 built; M2 checkpoint changes (T2.9–T2.12) built, second checkpoint pending
**Last updated:** 2026-12-04

## Phase tracker

| Phase | State |
|-------|-------|
| 0. Brainstorming | Done: spec approved 2026-12-04 (incl. bookcase search addition) |
| 1. Strategy | Done: build verdict, stack, user stories, success criteria |
| 2. Design (ADRs) | Done: ADR-001..004, architect + staff-engineer decisions |
| 3. Planning | Done: task list below |
| 4. Implementation | In progress: M0 + M1 done; M2 built 2026-12-04, checkpoint feedback implemented (spread, decorations, manual order, focus view, readable spines) |
| 5. Verification | Not started |
| 6. Delivery | Not started |

## Environment facts (discovered 2026-12-03)

- Fresh project: `D:\Projects\libraryDisplay` was empty, not a git repo.
- Windows 10 Pro 19045. Two 1920x1080 monitors: DISPLAY1 primary at (0,0), DISPLAY2 at (1920,6).
- GPU: NVIDIA GeForce RTX 4060 (165 Hz primary).
- Git: GitHub private repo `Klairmonng/libraryDisplay`; branches `main` ← `dev` ← `feature/*`.
- Tooling: git; .NET SDK 10.0.404 (+11.0.100, runtimes 10.0.15/11.0.0); Godot 4.7.2 .NET via winget (installed by the user 2026-12-04).

## Decisions so far

- Tech stack: C# + Godot 4.7.2 (.NET), Compatibility renderer, .NET 10 SDK, net8.0 target (ADR-001).
- Target framework net10.0 (ADR-005, supersedes ADR-001 TFM bullet).
- Architecture: Display + Manager processes, SQLite WAL, engine-free Core (ADR-002); WorkerW + LL hook (ADR-003); metadata sources (ADR-004).

## Blockers

- M2 second checkpoint: user to try the focus view, drag-to-reorder and decorations (screenshots + `--demo --windowed`).
- User OK needed to download Sofia Sans + PT Serif (SIL OFL) into `game/assets/fonts/`.
- Google Books key from the user still wanted before T4.2 (T1.9 used hand-built fixtures).

## Task list (detail: `decisions/engineering-manager/library-display.md`)

| Milestone | Tasks | State |
|-----------|-------|-------|
| M0 Toolchain + spikes | T0.1 scaffold · T0.2 SQLite in Godot · T0.3 embed · T0.4 forward + pop-up · T0.5 see-through · T0.6 idle cost | **Done** — all pass (see-through 2D-UI caveat); verdicts in `decisions/sde/library-display.md` |
| M1 Core | T1.1–T1.10 | **Done** — 390 tests green; branch `feature/m1-core`; log in `decisions/sde/library-display.md` |
| M2 Static scene | T2.1–T2.8 | **Built** — branch `feature/m2-scene`, 12 screenshot scenarios; awaiting user checkpoint |
| M3 Interaction | T3.1–T3.6 | **Built** 2026-12-05 — PR #3 (`feature/m3-interaction` → `dev`), 27 screenshot scenarios; awaiting user checkpoint |
| M4 Manager | T4.1–T4.7 | Not started |
| M5 Desktop | T5.1–T5.6 | Not started |
| M6 Verify + package | T6.1–T6.4 | Not started |
