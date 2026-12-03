# Staff Engineer — library-display (v1)

**Date:** 2026-12-04 · **Phase:** 2 (Design) · **ADRs:** 001–004

## Repository layout
```
LibraryDisplay.sln · global.json · Directory.Build.props · .editorconfig · .gitattributes · .gitignore
src/LibraryDisplay.Core/            src/LibraryDisplay.Core.Tests/ (Fixtures/<provider>/*.json)
game/ (project.godot, LibraryDisplay.csproj → ProjectReference Core; scenes/, scripts/<Area>/, assets/)
tools/ (screenshot + perf scripts)
```

## Code standards
- C# latest, `Nullable` enabled everywhere, `ImplicitUsings` on, file-scoped namespaces.
- Core + tests: `TreatWarningsAsErrors`, `AnalysisLevel = latest-recommended`. Godot project: warnings visible, not errors
  (generated code noise).
- Naming: PascalCase types/members, `_camelCase` private fields, `Async` suffix, no abbreviations except ISBN/OL/UI.
- Small types with one purpose; pure functions for rules (layout, ordering, matching, parsing) so they test without I/O.
- **Units:** Core = millimetres + OKLCH/sRGB values; Godot = metres. Convert only in the scene adapter.
- **Text:** all strings UTF-8; never assume Latin; use `CompareInfo`/`TextFolding` for comparisons, not `ToLower()`
  (culture-invariant folding, Bulgarian-safe).

## Cross-cutting concerns
- **Errors:** expected outcomes (not found, quota, offline, invalid image) are result types (`LookupResult`,
  `ImportResult` with a status + message); exceptions are for bugs/unexpected I/O and are caught and logged at
  boundaries (Bootstrap, UI event handlers, background task wrappers). Never swallow silently.
- **Logging:** `Microsoft.Extensions.Logging.Abstractions` in Core; Godot layer provides a rolling file sink
  (`logs\`, 7 days) + console in debug. Never log: API key, mouse events, full API payloads, cover bytes.
- **Async:** async all the way with `CancellationToken`; no `.Result`/`.Wait()`; one shared `HttpClient` per process
  (SocketsHttpHandler, 10 s timeout); one retry on timeout/5xx; per-provider 1 req/s gate.
- **Time & paths:** `TimeProvider` and `AppPaths` injected so tests and screenshot mode use temp roots and fixed clocks.
- **Settings:** `SettingsStore` writes atomically (temp file + replace); secrets via `ISecretProtector` (DPAPI CurrentUser).
- **Interop:** all P/Invoke in `game/scripts/Desktop/Native/` using `[LibraryImport]` (source-generated), `SetLastError = true`,
  errors logged with `Marshal.GetLastPInvokeError()`; handles wrapped/cleaned in `finally`/`SafeHandle`; no interop
  calls outside `Desktop/`.
- **Godot conventions:** scenes `snake_case.tscn`; one script per node type named like its class; `%UniqueName` node
  access; signals for UI events; Tweens for all animation; durations/easing constants in one `Timings` class;
  `_Process` only drains queues and drives non-Tween animation; `QueueFree` for removal; no static mutable state
  except `AppServices`.
- **Security:** parameterised SQL only; plain-text rendering of external strings (no BBCode/RichText parsing of API
  text); image limits enforced before decode where possible (size) and after (dimensions).

## Dependencies (allow-list; anything else needs a staff review)
`Microsoft.Data.Sqlite`, `Microsoft.Extensions.Logging.Abstractions`, `System.Security.Cryptography.ProtectedData`,
`Microsoft.Win32.SystemEvents`; tests: `xunit.v3`, `Microsoft.NET.Test.Sdk`, `xunit.runner.visualstudio`.
No assertion library with a commercial license (e.g. FluentAssertions v8+). Fonts: Sofia Sans + PT Serif (SIL OFL),
licence texts committed next to the font files.

## Testing standards
- Test names `Method_Scenario_Expected`; Arrange/Act/Assert; one behaviour per test.
- Provider tests read recorded fixtures; live tests marked `[Trait("Category","Live")]` and excluded by default.
- Deterministic: fixed seeds (colour k-means), fixed clock, temp DB per test.
- Every Core rule in the spec (§3.3, §3.4, §3.8, §4.3, §4.4) gets table-driven tests incl. Cyrillic cases.

## Git
Conventional Commits (`feat(core): …`, `feat(scene): …`, `fix(desktop): …`, `test(core): …`, `state(<phase>): …`),
small logical commits, `Co-Authored-By` trailer as instructed by the session. `.gitattributes`: `* text=auto`,
binary for fonts/images.
