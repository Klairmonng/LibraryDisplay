# Project Status — libraryDisplay

**Feature:** `library-display` (v1)
**Current phase:** Phase 5 — Verification: M0–M5 merged; M6: T6.2 security merged (PR #7), `dev` → `main` (#8); T6.1 QA pass merged (#9); follow-up fixed D3 memory and D5–D7 (PR #11); T6.4 after the user's checklist
**Last updated:** 2026-12-06

## Phase tracker

| Phase | State |
|-------|-------|
| 0. Brainstorming | Done: spec approved 2026-12-04 (incl. bookcase search addition) |
| 1. Strategy | Done: build verdict, stack, user stories, success criteria |
| 2. Design (ADRs) | Done: ADR-001..004, architect + staff-engineer decisions |
| 3. Planning | Done: task list below |
| 4. Implementation | Done: M0–M5 merged into `dev` (PR #1–#6), v0.5.0 released 2026-12-05; user checkpoints M4/M5 passed 2026-12-06 |
| 5. Verification | In progress: T6.2 security review (`decisions/security/library-display.md`); T6.1 QA report (`decisions/qa/library-display.md`); manual checklist with the user |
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

- User checklist: `decisions/qa/library-display.md` §6 (installer, tray menu, shortcuts, Manager size, reboot, lock pause, uninstall, Defender).
- User OK needed to download Sofia Sans + PT Serif (SIL OFL) into `game/assets/fonts/`.
- Google Books key from the user still wanted (Settings page field ready; Open Library only until then).

## Task list (detail: `decisions/engineering-manager/library-display.md`)

| Milestone | Tasks | State |
|-----------|-------|-------|
| M0 Toolchain + spikes | T0.1 scaffold · T0.2 SQLite in Godot · T0.3 embed · T0.4 forward + pop-up · T0.5 see-through · T0.6 idle cost | **Done** — all pass (see-through 2D-UI caveat); verdicts in `decisions/sde/library-display.md` |
| M1 Core | T1.1–T1.10 | **Merged** — PR #1, 390 tests green; log in `decisions/sde/library-display.md` |
| M2 Static scene | T2.1–T2.8 | **Merged** — PR #2, incl. checkpoint changes T2.9–T2.12 |
| M3 Interaction | T3.1–T3.6 | **Merged** — PR #3, incl. user feedback (far trips rush past full-size bookcases) |
| M4 Manager | T4.1–T4.7 | **Merged** — PR #4/#5; user checkpoint passed 2026-12-06 |
| M5 Desktop | T5.1–T5.6 | **Merged** — PR #6, v0.5.0 (export + Inno Setup installer); user checkpoint passed 2026-12-06 (Start with Windows + lock pause not yet tried → checklist); feedback: tray needs its own Manager/Settings item |
| M6 Verify + package | T6.1–T6.4 | **In progress** — T6.2 merged (#7); T6.3 export/installer built, install test = user checklist; T6.1 QA merged (#9); follow-up: D3 memory now 260–287 MB (budget 300), D5–D7 fixed, Manager exit leaks gone (PR #11); T6.4 after the checklist |
