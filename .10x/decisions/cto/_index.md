# CTO — Decisions Index

## Cross-cutting principles
- Local-first, single-user, Windows desktop. No server, no accounts, no telemetry.
- Idle must be free: render on demand, pause under full-screen apps.
- Never block on data: manual entry is a first-class path.
- Risk first: spike the unknowns before building features.

## Active features
- [`library-display`](library-display.md) — v1. Build verdict: BUILD. Stack: C# + Godot 4.7.2 .NET (Compatibility renderer) + .NET 10 SDK. Phase 1 done 2026-12-04.
