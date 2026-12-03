# Principal Architect — Decisions Index

## Cross-cutting principles
- Engine-free Core holds every rule; Godot is a thin rendering/interaction adapter (ADR-002).
- Database is the source of truth; IPC messages are hints.
- Every desktop-integration feature has a defined fallback (ADR-003).
- Main thread owns nodes; other threads only enqueue.

## ADRs
- [ADR-001](../../adrs/001-godot-dotnet-compatibility-renderer.md) — Godot 4.7.2 .NET + Compatibility renderer + .NET 10 SDK
- [ADR-002](../../adrs/002-two-process-architecture-sqlite-core.md) — Display + Manager processes, SQLite WAL, engine-free Core
- [ADR-003](../../adrs/003-desktop-embedding-input-forwarding.md) — WorkerW embedding, LL mouse hook, drawn see-through, native search pop-up
- [ADR-005](../../adrs/005-target-net10-with-godot-472.md) — target net10.0 with Godot 4.7.2 (supersedes ADR-001 TFM bullet)
- [ADR-004](../../adrs/004-metadata-sources-bulgarian-strategy.md) — Open Library + optional Google Books + manual entry; Bulgarian strategy

## Active features
- [`library-display`](library-display.md) — v1 components, data flows, threading, failure modes. Phase 2 done 2026-12-04.
