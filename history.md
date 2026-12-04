# History
(newest first)

## 2026-12-04: M0 spikes done, M1 Core started
- Did: spec, ADR-001..005, role decisions in `.10x/`; scaffold (sln, global.json, Core, Tests, `game/`); M0 spikes in `game/scripts/Desktop/*`, `game/scripts/Spikes/SpikeRunner.cs`, `tools/spike/*.ps1`. Committed (eecfb42).
- Did (uncommitted): `src/LibraryDisplay.Core/Domain/{Book,BookFormat,BookSource,Rgb,Dimensions,Genre}.cs`; ProtectedData 11.0.0 added to Core csproj; empty Core/Test subfolders.
- Decided: net10.0 (ADR-005), because .NET 8 is out of support and Godot 4.7.2 builds/runs on it.
- Decided: search travel near=glide, far=collapse slivers (~1 s), per user.
- Learned: spikes pass — WorkerW embedding on DISPLAY2 (TopLevelWorkerW layout), LL mouse hook forwarding, native pop-up typing incl. Cyrillic, see-through tint; idle 0% CPU/GPU ~190 MB.
- Learned: .NET 10 SDK rejects VSTest → global.json `test.runner = Microsoft.Testing.Platform`, no Microsoft.NET.Test.Sdk.
- Learned: SetCursorPos doesn't reach LL hooks; drive tests with SendInput.
- Learned: Open Library `physical_format` often empty (183/482 Hobbit editions); Google Books keyless → 429.
- Open issues: 2D text vanishes in see-through mode (use 3D labels); search pop-up shows on taskbar (make tool window); cap anim 60 fps.
