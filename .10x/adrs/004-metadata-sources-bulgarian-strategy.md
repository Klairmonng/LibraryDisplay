# ADR-004: Metadata sources — Open Library default, optional Google Books key, first-class manual entry

**Status:** Accepted
**Date:** 2026-12-04
**Feature:** library-display
**Author:** 10x-Team (Architect + Staff Engineer)

## Context
Books are added via online metadata with the correct cover for the owned format. Research on 2026-12-03:
Open Library is keyless, has editions, per-edition covers, descriptions, subjects and page counts, but its
`physical_format` is free text (183/482 Hobbit editions blank) and Bulgarian coverage is sparse (*Под игото* found,
*Тютюн* not). Google Books keyless requests return HTTP 429 (shared anonymous quota exhausted). Kindle editions
are rarely listed by any free API. Amazon's API needs an affiliate account; bookshop scraping is fragile and
against most terms of service.

## Decision
- `IMetadataProvider` interface in Core with `SearchAsync`, `GetEditionsAsync`, `GetByIsbnAsync`.
- **Open Library** provider: always on.
- **Google Books** provider: enabled only when the user enters their own free API key (DPAPI-encrypted at rest).
- Results merged by ISBN-13 (Google wins for description/categories when both have them; Open Library wins for
  edition/format data).
- **Manual entry** is a first-class flow: any script, cover from file or image URL.
- **Format normalisation** table (spec §4.3) maps free-text formats to five formats + Unknown; Unknown editions are
  offered under every format. Kindle/eBook picks from the work's covers.
- **Bulgarian:** EN+BG genre keywords; Latin↔Cyrillic transliteration (Bulgarian Streamlined System) in search;
  fonts with Bulgarian letterforms.
- Etiquette: HTTPS, 10 s timeout, ≤ 1 request/s per provider, generic User-Agent, session cache.
- Provider parsing is tested against recorded JSON fixtures; no live network in unit tests.

## Alternatives Considered
| Alternative | Pros | Cons | Why Not |
|-------------|------|------|---------|
| Google Books keyless | No setup | HTTP 429 today | Not usable |
| Hardcover.app GraphQL | Good modern editions incl. ebook/audiobook | Needs account token; little Bulgarian data | Later, behind the same interface if wanted |
| ISBNdb | Rich data | Paid | Not justified for a personal app |
| Scraping Bulgarian bookshops (Ciela, Ozone, Helikon) | Best BG coverage | Fragile, ToS issues | Manual entry with a pasted image URL covers it legally |
| AI summaries (Claude API) | Clean, consistent | Key + cost | User chose API blurb (v1 non-goal) |

## Consequences
### Positive
- Works out of the box with no keys; strong fallback for anything the APIs miss.
### Negative
- Bulgarian books will often need Google Books (key) or manual entry; edition-format matching is heuristic.
### Risks
- API shape changes → fixtures + defensive parsing; failures degrade to manual entry, never block.

## Dependencies
- Depends on ADR-002 (Core holds providers).
- Constrains: new sources plug in via `IMetadataProvider` only.
