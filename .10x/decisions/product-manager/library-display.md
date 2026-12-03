# Product Manager — library-display (v1)

**Date:** 2026-12-04 · **Phase:** 1 (Strategy) · **Spec:** `.10x/specs/2026-12-04-library-display-design.md`

## User
One person (the owner): a reader with a mixed **English + Bulgarian** collection in several formats (hardcover,
paperback, mass market, Kindle, audiobook), two 1080p monitors, wants the library on monitor 2 like a wallpaper.
Interface language: English. Book data: any script (Latin + Cyrillic).

## User stories and acceptance criteria

| ID | Story | Acceptance criteria |
|----|-------|---------------------|
| US1 | As the owner I add a book I own by searching for it | Search by title/author/ISBN incl. Cyrillic; pick format; pick edition cover; confirm; book appears on its shelf ≤ 2 s after Save |
| US2 | I add a book no API knows (often Bulgarian) | Manual form accepts any script; cover from file (drag & drop/browse) or image URL; same result as US1 |
| US3 | My books are grouped by genre and look good | One bookcase per genre (auto-suggested, editable, EN+BG keywords); rainbow order by spine colour; empty genres hidden |
| US4 | Each book looks like what I own | Hardcover/paperback/mass market/Kindle e-reader/audiobook models; real cover; proportions from page count/dimensions |
| US5 | I browse between genres | Click genre sign / ◄ ► / mouse wheel glides the row; neighbours visible at edges |
| US6 | I inspect a book | Hover glow; click pulls it out (invisible hand); drag to turn; Open shows summary inside; Close; Put back / click away |
| US7 | I find a book or genre fast | Pop-up search (magnifier sign, tray, Ctrl+Alt+F); matches title/author/genre, Latin↔Cyrillic transliteration; near → glide, far → in-between bookcases collapse; arrival pulls the book out |
| US8 | The library is my wallpaper on monitor 2 | Embedded behind icons on the chosen monitor; mouse works; automatic window-mode fallback |
| US9 | It matches my mood | Mood presets (Midnight default, Dusk, Forest, Ember, Slate, Custom); solid or see-through per mood |
| US10 | It costs nothing when I'm not looking | Idle GPU ≈ 0 %, CPU < 1 %, RAM < 300 MB; full pause under full-screen apps and when locked |
| US11 | I keep my library tidy | Edit/delete books, change covers, manage genres, settings; automatic DB backups |

## Success criteria (v1 "done")
- S1. Adding an API-known book takes < 60 s; a manual one < 2 min.
- S2. All Bulgarian sample titles render correctly on spines, pages, search and Manager (zero tofu boxes).
- S3. Animations run at 60 fps on the user's RTX 4060; idle budget met (measured, QA report).
- S4. Runs a full day as wallpaper on DISPLAY2 with no crash; survives reboot via Start with Windows.
- S5. User's own verdict after a week of use: "this is the library I wanted".

## Scope
**MoSCoW for v1**
- **Must:** US1–US6, US8, US10, US11 (core experience + wallpaper + low power + data safety).
- **Should:** US7 (search + travel), US9 (moods + see-through). Both are approved scope; they are scheduled after the
  core interaction (M3/M5) so the core is never at risk.
- **Could (only if cheap):** spine-direction setting, pause on battery.
- **Won't (v1):** see spec §1.3 (camera angles, room, UI localisation, AI summaries, barcode scanning, sync, installer…).

## Open product questions
None blocking. Watch item: how good Google Books coverage is for the user's Bulgarian books — the user will need a
free Google Books API key at M4 to find out.
