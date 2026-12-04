# Todo
## Now
- T1.1: build + unit-test Domain types; write `src/LibraryDisplay.Core/Settings/` (AppSettings, SettingsStore atomic write, ISecretProtector DPAPI) + tests; commit
- T1.2: `Storage/` LibraryDatabase, migration v1 (spec §5 schema + default genres EN/BG keywords), repositories, BackupService (keep 5) + temp-DB tests
- T1.3: `Metadata/` IsbnParser, DimensionParser, FormatNormalizer (spec §4.3 table)
- T1.4: HtmlText, SummaryShortener, GenreSuggester (spec §4.4)
- T1.5: `Colors/` ColorSpaces (OKLab/OKLCH), SpineColorExtractor (k-means), RainbowOrder (§3.3)
## Next
- T1.6: `Layout/` BookGeometry, ShelfLayout, CarouselModel (§3.2–3.4)
- T1.7: `Search/` TextFolding, Transliterator (BG streamlined), LibrarySearch, TravelPlanner (§3.8)
- T1.8: OpenLibraryProvider + recorded fixtures in `src/LibraryDisplay.Core.Tests/Fixtures/`
- T1.9: GoogleBooksProvider, MetadataAggregator, rate gate + retry
- T1.10: `Ipc/` contracts + PipeNames; update `.10x/status.md`, `.10x/handoff.md`, sde decision log; commit
## Later
- M2 static scene, M3 interaction, M4 manager, M5 desktop integration, M6 verify + package (see EM task list)
## Blocked / needs decision
- User's free Google Books API key needed before T1.9 live checks / T4.2
## Done (last session)
- M0: toolchain install, scaffold, all spikes passed, ADR-005
