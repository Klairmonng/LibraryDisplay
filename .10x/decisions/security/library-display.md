# Security — library-display (v1): T6.2 security review

**Date:** 2026-12-06 · **Phase:** 4→5 (M6 Verify) · **Scope:** `dev` at 09f7cc5 (v0.5.0) plus this review's fixes.
Threat model (spec §8): a single-user desktop app, no server, no listening network port. Untrusted inputs are web
content (catalogue JSON, cover images from catalogues or a pasted address), the shared SQLite file and settings file
(same-user writable), and the named pipe (same user only).

## Findings

| # | Area | Finding | Severity | Status |
|---|------|---------|----------|--------|
| 1 | Cover images (`game/scripts/Manager/ImageImport.cs`) | Size was checked only after Godot decoded the whole image, and search-result thumbnails were never size-checked. A 10 MB PNG/JPEG/WebP can declare a bitmap of hundreds of megapixels (gigabytes once decoded), and up to 6 thumbnails decode at once, so a hostile cover address or catalogue image could exhaust memory and crash the Manager. | Medium | **Fixed**: Core `Editing/ImageHeader` reads the size from the PNG IHDR / JPEG SOFn / WebP VP8, VP8L, VP8X header; `CoverRules.CheckHeader` rejects bad or oversized headers before any decode (both `Prepare` and `DecodeThumbnail`). Fails closed. Tests use crafted headers and files written by Godot's own encoders. |
| 2 | Cover file names (`AppPaths`, `LibraryEditor`, `CoverTextureCache`) | Cover names from the database were joined to `covers\` unchecked when reading (delete already checked). A name such as `..\x` or `C:\x` would make the Display or Manager read a file outside `covers\`. Same-user data, so no privilege gain. | Low | **Fixed**: one rule, `AppPaths.CoverPath`, rejects folders, drives, streams (`:`), invalid characters and dots-only names; used for read, delete and the Display (logs a warning, plain cover). |
| 3 | Wallpaper watchdog (`game/scripts/Desktop/WallpaperWatchdog.cs`) | Starts `powershell.exe -WindowStyle Hidden -ExecutionPolicy Bypass -EncodedCommand …` through WMI `Win32_Process.Create`. The payload is only an integer process id (no injection), but this pattern is a classic antivirus heuristic and may be flagged or blocked on other people's PCs. | Low (availability, trust) | **Accepted for now.** Revisit if a user reports an AV alert: a small native helper exe or restoring from the Display's own startup would avoid it. |
| 4 | Installer (`installer/LibraryDisplay.iss`) | Setup and app exe are unsigned: SmartScreen shows "unknown publisher" when shared. | Info | Accepted (hobby distribution); the release notes publish the SHA-256. |
| 5 | Cover download (`Editing/CoverDownloader.cs`) | Cover addresses come from the catalogues or are pasted by the user; pasted ones may be `http://` or point at LAN hosts. Bytes are capped (10 MB streamed), sniffed, size-checked from the header and re-encoded, never executed. The downloader has its own client and never sends the Google Books key. | Info | Accepted (no server, no SSRF target; LAN covers are legitimate). |
| 6 | Pipe (`Ipc/PipeServer.cs`) | A same-user process can hold the single pipe instance open and block Manager → Display updates. | Info | Accepted: same user can already stop the app. |

## Checked, no change needed

- **Google Books key:** DPAPI CurrentUser with entropy (`Settings/SecretProtection.cs`); bad or foreign blobs → no key,
  no crash. URLs are logged as `key=***` (`GoogleBooksProvider.GetAsync`); HTTP failures log only the status or
  `HttpRequestError`; the response cache is in memory only.
- **Metadata HTTP:** HTTPS only (`ProviderHttp.GetJsonAsync`), timeouts, one retry, rate gate.
- **SQL:** all values are parameters; the only interpolation is a constant column list (`BookRepository`).
- **Pipe:** `PipeOptions.CurrentUserOnly`, SID in the pipe name, 4 KB line cap with discard, `IpcCodec.Decode` returns
  null for malformed/unknown/oversize lines; the Display coalesces messages into one rebuild.
- **Start with Windows:** HKCU Run only, path quoted (spaces, trailing backslash) in `StartupRegistration.Quote`.
- **Logs:** local files, kept 7 days (`FileLogSink.KeepDays`); no secrets or query strings logged.
- **Installer:** per-user, no admin (`PrivilegesRequired=lowest`); uninstall keeps the library and removes the Run value.

## Not covered (needs the user or later work)

- AV behaviour of the watchdog on a clean PC with Defender (part of the T6.1 manual checklist).
- Godot's bundled image decoders are trusted; keep Godot patched.
