# ADR-005: Target net10.0 with Godot 4.7.2 (supersedes the TFM part of ADR-001)

**Status:** Accepted
**Date:** 2026-12-04
**Feature:** library-display
**Author:** 10x-Team (Architect + Staff Engineer), from M0 spike results
**Supersedes:** ADR-001, section "Decision", bullet 3 (target `net8.0`). The rest of ADR-001 stands.

## Context
ADR-001 planned to target `net8.0` (GodotSharp 4.7.2's own target) and run on the .NET 10 runtime, because
targeting newer frameworks with Godot 4.7 was unconfirmed. .NET 8 left support in November 2026, and Godot's
exports publish a self-contained runtime for the project's target framework — so a `net8.0` target would ship an
unsupported runtime. During M0 (T0.1) the Godot project was built targeting `net10.0`.

## Decision
- Core, tests and the Godot project target **`net10.0`** now.
- `global.json` pins the **.NET 10 SDK** (`10.0.404`, `rollForward: latestFeature`) and selects the
  **Microsoft Testing Platform** runner (required by `dotnet test` on the .NET 10 SDK with xunit.v3).
- Editor/CLI runs of Godot use its host's `rollForward: LatestMajor`, so on this machine they run on the newest
  installed runtime (.NET 11.0.0). Exports bundle .NET 10. Both must keep working; QA (T6.3) tests the export.

## Evidence (M0, 2026-12-04)
- `dotnet build game/LibraryDisplay.csproj` (Godot.NET.Sdk 4.7.2, `net10.0`) succeeded.
- All spikes ran under Godot 4.7.2 with `dotnet=11.0.0` reported at runtime, including Microsoft.Data.Sqlite with
  WAL and Cyrillic text, COM (`IDesktopWallpaper`) and `LibraryImport` interop.

## Alternatives Considered
| Alternative | Pros | Cons | Why Not |
|-------------|------|------|---------|
| Keep `net8.0` until Godot 4.8 | Matches GodotSharp's own target | Exports would bundle out-of-support .NET 8 | Security/support |
| Wait for Godot 4.8 | Official .NET 10 baseline | Still in beta; blocks work | Not needed — 4.7.2 works with net10.0 |

## Consequences
### Positive
- Supported runtime in exports from day one; Godot 4.8 upgrade becomes a version bump only.
### Negative
- Editor runs use .NET 11 while exports use .NET 10 (different runtimes in dev vs release).
### Risks
- A runtime difference between dev (.NET 11) and export (.NET 10) → T6.3 smoke-tests the exported build.

## Dependencies
- Depends on ADR-001. Constrains: all new projects target `net10.0`.
