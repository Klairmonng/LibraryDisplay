# Google Books API key

Library Display searches **Open Library** out of the box. Adding your own free **Google Books** key makes the
Manager search Google Books too, which knows many more Bulgarian and recent books. The key is optional.

## 1. Create the key (Google Cloud Console)

1. Open <https://console.cloud.google.com/> and sign in with a Google account.
2. Create a project (top bar → project picker → **New project**, any name, e.g. `library-display`) and select it.
3. Go to **APIs & Services → Library**, search for **Books API**, open it and click **Enable**.
4. Go to **APIs & Services → Credentials → Create credentials → API key**. Copy the key (about 39 letters and
   digits, starting with `AIza`).
5. Recommended: click **Edit API key** (or the key's name) → **API restrictions → Restrict key** → tick
   **Books API** → **Save**. The key then can't be used for any other Google service.

Without a key Google Books answers with "429 Too Many Requests", which is why the app doesn't use it until a key is
saved.

## 2. Save it in the Manager

1. Start the Manager (`LibraryDisplay.exe --manager`, or from source see [commands](commands.md#run)).
2. Open **Settings → Google Books**, paste the key and click **Save key** (or press Enter).
3. The line under the field changes to "A key is saved — Google Books is searched too." New searches now include
   Google Books results.

**Remove** deletes the key; the Manager goes back to Open Library only.

## Where it is stored

- In `settings.json` in the data folder (`%LOCALAPPDATA%\LibraryDisplay\` normally,
  `%LOCALAPPDATA%\LibraryDisplay-Demo\` when started with `--demo`). A key saved in demo mode is not seen by the
  real library and the other way round.
- Encrypted with Windows DPAPI for your Windows account (`GoogleApiKeyProtected`). It can't be read by another
  user or on another PC; after moving to a new PC, enter the key again.
- It is never written to logs.

## Troubleshooting

| Symptom | Cause / fix |
|---|---|
| "That does not look like a Google API key" | Pasted text is too short or has spaces; copy the key again from Credentials. |
| "Google Books rejected the API key — check it in Settings." | Books API not enabled for the key's project, or the key is restricted to other APIs. Recheck steps 3 and 5. |
| "Google Books quota reached — try later or add manually." | The project's free daily quota is used up; it resets the next day. Open Library results still show. |
| Key vanished after a Windows reinstall or new PC | DPAPI keys are tied to the Windows account; save it again. |
