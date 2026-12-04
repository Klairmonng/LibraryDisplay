# Todo
## Now
- Merge `feature/m1-core` → `dev` (PR on GitHub `Klairmonng/libraryDisplay`)
- T2.1: new branch `feature/m2-scene` off `dev`; `game/scripts/App/` Bootstrap autoload + AppServices, arg routing, file log sink (`logs\`, 7 days), demo library seeder (~60 books EN+BG, all formats); remove SpikeRunner
- T2.2: BookcaseNode (procedural painted wood), environment, lights, camera
- T2.3/T2.4: BookMeshFactory (hardcover/paperback/mass market; Kindle, audiobook)
## Next
- T2.5 SpineBaker + covers (Sofia Sans / PT Serif fonts, SIL OFL), T2.6 LibraryScene, T2.7 CarouselRig + MoodController, T2.8 ScreenshotRunner → user checkpoint (screenshots)
- M3 interaction (T3.1–T3.6)
## Later
- M4 Manager, M5 Desktop integration, M6 verify + package (see `.10x/decisions/engineering-manager/library-display.md`)
- Tech debt from M1: re-record Google fixtures with a real key; case-insensitive genre-name duplicate check in Manager; optional `ъ`→`u` search alternative
## Blocked / needs decision
- User's free Google Books API key (needed by T4.2; instructions to be given then)
## Done (last session)
- Repo on GitHub (private), `dev` + `feature/m1-core` branches
- M1 Core T1.1–T1.10: 390 tests green, team state updated
