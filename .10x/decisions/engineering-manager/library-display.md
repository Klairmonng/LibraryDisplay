# Engineering Manager — library-display (v1)

**Date:** 2026-12-04 · **Phase:** 3 (Planning) · Every task ≤ half a day (0.5 d) and ends with a verification step.

## Sequencing
```
T0.1 scaffold ─┬─► M0 spikes (T0.2–T0.6) ──────────────┐
               └─► M1 Core (T1.1–T1.10) ──► M2 scene ──► M3 interaction ──► M5 desktop ──► M6 verify+package
                              └──────────────────────► M4 manager ─────────┘
```
- M1 needs only the .NET SDK, so Core work can start while Godot spikes run.
- M2 needs T1.1–T1.6; M3 needs M2 + T1.7; M4 needs T1.2–T1.9; M5 needs M0 results + M3; M6 last.
- **User checkpoints:** after M0 (spike verdicts), M2 (screenshots: does it look cozy?), M3 (try the interaction in
  window mode), M4 (add real English + Bulgarian books), M5 (wallpaper on their machine).

## Task list

### M0 — Toolchain + spikes (risk first)
| ID | Task | Est | Verify |
|----|------|-----|--------|
| T0.1 | Scaffold: sln, global.json, Directory.Build.props, .editorconfig, .gitattributes, Core + Tests projects, Godot project referencing Core | 0.5 | `dotnet build`, `dotnet test`, Godot headless C# build all pass |
| T0.2 | Spike D: Microsoft.Data.Sqlite inside a Godot run (create/insert/read) | 0.5 | Works from the editor run; export check deferred to T6.3 |
| T0.3 | Spike A1: minimal scene embedded as wallpaper on DISPLAY2 (Win10 WorkerW), correct position | 0.5 | Visible behind icons on monitor 2 only |
| T0.4 | Spike A2: LL hook forwarding (click/drag/wheel) + native pop-up window with typing (incl. Cyrillic) while embedded | 0.5 | Click counter + drag rotate work; pop-up accepts typing |
| T0.5 | Spike B: see-through window (Compatibility) + read DISPLAY2 wallpaper via IDesktopWallpaper | 0.5 | Desktop visible through tint; wallpaper path printed |
| T0.6 | Spike C: idle GPU/CPU/RAM (embedded + windowed) in low-processor mode | 0.5 | Numbers recorded vs budget; go/no-go; new ADR if any spike fails |

### M1 — Core (engine-free, tested)
| ID | Task | Est | Verify |
|----|------|-----|--------|
| T1.1 | Domain model, AppPaths, TimeProvider wiring, AppSettings + SettingsStore + DPAPI protector | 0.5 | Unit tests |
| T1.2 | LibraryDatabase, migration v1 (schema + default genres with EN/BG keywords), repositories, BackupService | 0.5 | Tests on temp DB incl. WAL, FK, backups keep 5 |
| T1.3 | IsbnParser, DimensionParser, FormatNormalizer | 0.5 | Table tests (spec §4.3 incl. BG/DE/ES/PT strings) |
| T1.4 | HtmlText, SummaryShortener, GenreSuggester | 0.5 | Latin + Cyrillic + HTML + long-sentence tests; EN/BG genre tests |
| T1.5 | ColorSpaces, SpineColorExtractor, RainbowOrder | 0.5 | Synthetic RGBA buffers; deterministic |
| T1.6 | BookGeometry, ShelfLayout, CarouselModel | 0.5 | Packing/overflow/unit growth tests |
| T1.7 | TextFolding, Transliterator, LibrarySearch, TravelPlanner | 0.5 | `vazov`→Вазов, ranking, glide vs collapse by distance |
| T1.8 | OpenLibraryProvider + recorded fixtures | 0.5 | Parsing tests against fixtures |
| T1.9 | GoogleBooksProvider (hand-built fixtures until the user has a key), MetadataAggregator, rate gate + retry | 0.5 | Merge-by-ISBN tests; 429/403 mapping |
| T1.10 | IPC contracts + PipeNames | 0.25 | Round-trip + size-limit tests |

### M2 — Static scene
| ID | Task | Est | Verify |
|----|------|-----|--------|
| T2.1 | Bootstrap/AppServices, arg routing, file log sink, demo library seeder (~60 books, EN+BG, all formats) | 0.5 | Display starts with demo data |
| T2.2 | BookcaseNode (procedural, painted wood), environment + lights + camera | 0.5 | Screenshot |
| T2.3 | BookMeshFactory: hardcover, paperback, mass market (material slots, hinge-ready front cover) | 0.5 | Screenshot |
| T2.4 | BookMeshFactory: Kindle e-reader, audiobook case | 0.5 | Screenshot |
| T2.5 | SpineBaker (auto-fit, Cyrillic fonts, cache), CoverTextureCache, generated covers | 0.5 | Screenshot with BG titles, no tofu |
| T2.6 | LibraryScene: layout → nodes, genre signs, hidden empty genres, multi-unit genres | 0.5 | Screenshot |
| T2.7 | CarouselRig glide + arrows/wheel/signs; MoodController (solid moods, vignette) | 0.5 | Screenshots per mood |
| T2.8 | ScreenshotRunner + static scenarios; visual review | 0.5 | PNG set reviewed → **user checkpoint** |
| T2.9 | Checkpoint: Core spread-over-shelves + DecorationPlanner + manual order storage (migration v2) | 0.5 | Core tests |
| T2.10 | Checkpoint: decoration models (bookends, plants, candles/lamp, ornaments, brick figures) | 0.5 | Screenshot |
| T2.11 | Checkpoint: focus view (click bookcase, zoom, wheel scroll, back) + bigger spine text | 0.5 | Screenshot `focus` |
| T2.12 | Checkpoint: drag a book to reorder (manual genre) + "Sort by colour" | 0.5 | Scenario `drag` + manual check |

T2.9–T2.12 built 2026-12-04 (commits feac9fa, 50d2fbe, 4387b87); second M2 checkpoint with the user pending.

### M3 — Interaction
| ID | Task | Est | Verify |
|----|------|-----|--------|
| T3.1 | SceneInput (single input path), raycast picking, hover lift + outline glow | 0.5 | Manual + screenshot |
| T3.2 | InteractionController state machine, pull-out choreography, scene dimming | 0.5 | 60 fps, screenshot mid-pull |
| T3.3 | Inspect drag rotation, InspectPanel, put back (button/click away/Esc) | 0.5 | Manual |
| T3.4 | Open/close: hinge + PageRenderer summary page; Kindle screen swap; audiobook lid | 0.5 | Screenshots incl. Cyrillic summary |
| T3.5 | SearchPopup (window mode, Ctrl+F and /), results list wired to LibrarySearch | 0.5 | Manual |
| T3.6 | TravelDirector: glide + collapse + arrival auto pull-out | 0.5 | Screenshot mid-collapse; **user checkpoint** |

### M4 — Manager
| ID | Task | Est | Verify |
|----|------|-----|--------|
| T4.1 | ManagerRoot shell, navigation, theme (Sofia Sans) | 0.5 | Manual |
| T4.2 | SearchPage (aggregator, thumbnails, ISBN detection, error states) | 0.5 | Live search EN + BG |
| T4.3 | FormatEditionPage (format choice, normalised edition grid) | 0.5 | The Hobbit hardcover vs paperback covers |
| T4.4 | ImageImport (validate/decode/re-encode/RGBA) + ConfirmPage (genre, colour picker, summary, duplicate check, save, notify) | 0.5 | Book appears in Display |
| T4.5 | ManualEntryPage (any script, cover file drag & drop or URL) | 0.5 | Add *Тютюн* manually |
| T4.6 | LibraryListPage (filter, edit, change cover, delete) | 0.5 | Manual |
| T4.7 | GenresPage + SettingsPage (key, moods, background, monitor, mode, spine direction, hotkey, startup, battery) | 0.5 | Settings applied live; **user checkpoint** |

### M5 — Desktop integration
| ID | Task | Est | Verify |
|----|------|-----|--------|
| T5.1 | WallpaperHost production (both layouts, monitor mapping, fallback) + MonitorService | 0.5 | DISPLAY2 + fallback test |
| T5.2 | MouseForwarder production (hook thread, desktop-only filter, heartbeat re-install) | 0.5 | Click/drag/wheel on monitor 2 |
| T5.3 | TrayController, PipeServer/Client, Manager launch + single instance | 0.5 | Add from Manager → appears live |
| T5.4 | See-through: window transparency + drawn wallpaper in wallpaper mode, per-mood | 0.5 | Screenshots both modes |
| T5.5 | PauseMonitor (full-screen, lock, battery, tray) + render loop control | 0.5 | Game test: Display paused |
| T5.6 | HotkeyService + pop-up in wallpaper mode; StartupRegistration; backups on start | 0.5 | Reboot test; **user checkpoint** |

### M6 — Verify + package
| ID | Task | Est | Verify |
|----|------|-----|--------|
| T6.1 | QA pass: tests, screenshot review, manual checklist, perf measurement → QA report | 0.5 | Report written |
| T6.2 | Security review → report + fixes | 0.5 | Report written |
| T6.3 | Export templates, Windows export → portable folder/zip; smoke-test exported build (SQLite native) | 0.5 | Exported build runs |
| T6.4 | Runbook (logs, backup restore, fallbacks), release notes | 0.5 | Docs reviewed |

**Total:** ~45 tasks ≈ 22 dev-days of half-day units. Wall-clock is dominated by the five user checkpoints.

## Risks to watch (owner: EM)
- Spike A failure → window-mode default (CTO pivot criterion); M5 scope shrinks.
- Bulgarian data quality only learnt at M4 → ask the user for a free Google Books key before T1.9/T4.2 if possible.
- Visual polish can absorb unbounded time → timebox: M2/M3 polish limited to the checkpoint feedback.
