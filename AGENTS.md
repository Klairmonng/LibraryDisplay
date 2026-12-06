# Agent instructions (Antigravity, Gemini and other non-Claude agents)

This repo is also worked on by Claude Code. Its project rules live in `CLAUDE.md` and are binding for you too: this file only points to them and adds the user's global rules, which are not in the repo.

## Start of every session
Read, in this order, before editing anything:
1. `CLAUDE.md`: stack, structure, commands, conventions, key decisions.
2. `handoff.md`, `todo.md` and the last entries of `history.md`: where work stopped and what's next.
3. `.10x/status.md`, `.10x/handoff.md` and `.10x/decisions/engineering-manager/library-display.md` (task list).

Then summarise where work left off and propose the next step before editing.

## End of every session
Update `handoff.md`, `todo.md` and `history.md` (same format as the existing entries) with what you did, what's verified and what's next, so the next agent (Claude or you) can resume. This replaces Claude's `/record` and `/handoff` skills, which you don't have.

## Git
- Branch `feature/<topic>` off `dev`. Never commit to `main` or `dev` directly, nor to a `claude/*` branch.
- Pull requests target `dev`, never `main`.
- Conventional Commits; commit identity as given in `CLAUDE.md`.
- Don't commit, push or open a PR unless the user asks.

## Coding rules (the user's global conventions)
### Scope
- Change only what the task needs. No drive-by refactors, renames or reformatting of lines you did not otherwise touch.
- If a requirement is ambiguous, ask one question before editing. If a choice is minor, pick the conventional option and say which.
- Before writing new code, look for an existing helper, pattern or library in the repo and reuse it. Match the surrounding style.

### Code
- Write the simplest code that solves today's task: no speculative options, layers or interfaces with one implementation.
- Delete what your change makes unused (imports, functions, files, config keys). No commented-out code.
- Comments explain why (a constraint, a workaround, a source link), never what the next line does.
- Keep nesting to 2 levels where possible: early returns and guard clauses.
- Each function does one job; if its name needs "and", split it.
- No magic numbers or strings in conditions or limits: use named constants.
- No TODOs or placeholder bodies left behind silently: finish it, or say what is left undone.

### Errors
- Fail loudly. Never swallow an exception, return a silent default or add a fallback that hides a failure. Catch only what you can handle; add context when re-raising.
- Validate data at boundaries (user input, HTTP, files, env, external APIs). Trust internal calls after that.
- Never stub, mock or hard-code a result in production code to make something run or pass.

### Tests and verification
- A bug fix or behaviour change comes with a test that fails without it. Tests run offline: fake network, time and randomness.
- Fix the code, not the test: never weaken assertions, skip or delete tests to go green unless the user asks.
- Before calling work done, run `dotnet build`, `dotnet test` and `dotnet build game/LibraryDisplay.csproj`. Quote failures verbatim; never claim a pass you did not see.
- When a change affects commands, config or documented behaviour, update the README or doc in the same change.

### Dependencies and secrets
- Ask before adding a dependency. Prefer the standard library and what the project already uses.
- Never read `.env` or other secret files. Never hard-code, log or commit secrets.

## Files
- Edit text files as UTF-8 and keep BOM/CRLF as found. Many books are Bulgarian (Cyrillic); Windows PowerShell 5.1 has garbled it before, so don't round-trip files through it.
