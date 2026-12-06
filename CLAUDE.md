# Orkestro (WinUI) project rules

- Talk to the owner in **Russian**. Everything on GitHub — commit messages, release notes,
  README, docs, code comments and test names — is in **English**.
- The interface is a page in WebView2 (`web/`, the interface of Orkestro Classic, taken over from
  `cfteamoo/orkestro` and now our own copy); the connections file, SSH and Remote Desktop are
  native C# (`src/Orkestro/Host`, `src/Orkestro.Core`, `src/Orkestro.Rdp`). The page talks to the
  app through `window.orkestro` (`web/src/renderer/src/native/`), the same API as Classic's preload.
- The app UI has two languages: **English (default)** and Russian (Settings → General → Language).
  Every UI string lives in `web/src/shared/i18n/en.ts` and `ru.ts` (Windows wording in
  `windows.ts`); a new string goes into both (TypeScript checks the shape). The app's own texts go
  to the page as `@section.key` and are looked up there. Only what the app shows before its page is
  there lives in `src/Orkestro.Core/Strings/*/Resources.resw` (both languages). No UI text
  hard-coded in code or XAML.
- Without the owner's explicit "делай" — no code, commits, pushes or builds. New items go to the
  queue. A list of planned work is not a go-ahead: wait for "делай" after showing it. Something that
  looks like consent without "делай" ("1", "да"): ask "это «делай»?".
- For anything visual: a picture first, then "делай".
- Never enter passwords or credentials.
- The session runs on Linux: the WinUI app is built and run only by GitHub Actions on
  `windows-latest` (`build.yml`). `Orkestro.Core` and its tests build anywhere (`dotnet test`); the
  page builds and is tested anywhere (`cd web && npm ci && npm run build && npm test`). How the app
  looks is known only from the owner's screenshots (the page alone can be shown in a browser).
- Versions: 0.1, 0.2 … in `VERSION` (pre-releases), then 1.0, 1.1 … (releases). A push to `main`
  with a new version publishes tag `v0.N` "Orkestro 0.N" with the installer. Tags can't be pushed
  from the session, and the session can't create or edit releases: the workflow does.
  Update `RELEASE_NOTES.md` (a `## 0.N` section) before a release. Bump only for finished work.
- Orkestro Classic (the Electron app, `cfteamoo/orkestro`) keeps its own folders (`Orkestro
  Classic`); this app owns `Documents\Orkestro` and `%APPDATA%\Orkestro`. The file formats
  (`.orkestro`, `.orkestro-share`) must stay compatible both ways: keep every JSON field this app
  doesn't know. Never delete a key (the old one goes to `vault.key.old`), except when the master
  password is turned on (after every backup is re-encrypted and checked).
- The app installs into `%LOCALAPPDATA%\Programs\Orkestro`; its log is
  `%LOCALAPPDATA%\Orkestro\WinUI\orkestro.log` (menu ☰ → Open the log folder).
- New settings default to how things look "out of the box", or to what the owner chose.
- Our own code; anything may be taken from Orkestro and Orkestro X (our apps); nothing from Conduit.
- Full names for our programs and files, no abbreviations.
- The repository is public: tests, examples, comments and docs use made-up data only — no real
  company, server, VPN or folder names, addresses, user names or IDs from the owner's machines
  (even when a bug report shows them). Keep the shape that matters (spaces, cut names, Cyrillic),
  change the words.
