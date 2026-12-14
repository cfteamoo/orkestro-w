# Orkestro (WinUI) project rules

- Talk to the owner in **Russian**. Everything on GitHub — commit messages, release notes,
  README, docs, code comments and test names — is in **English**.
- The app UI has two languages: **English (default)** and Russian (Settings → General → Language).
  Every UI string lives in `src/Orkestro.Core/Strings/en-US/Resources.resw` and `ru-RU`; a new
  string goes into both (the tests check that every `L.T` / `L.F` / `L.P` key exists in both).
  No UI text hard-coded in code or XAML.
- Without the owner's explicit "делай" — no code, commits, pushes or builds. New items go to the
  queue. A list of planned work is not a go-ahead: wait for "делай" after showing it. Something that
  looks like consent without "делай" ("1", "да"): ask "это «делай»?". "делай" counts only as the
  very last word of the owner's message; anywhere else in it ("пункт 4 делай — забыл сказать…")
  nothing is started: ask.
- For anything visual: a picture first, then "делай".
- Never enter passwords or credentials.
- The session runs on Linux: the WinUI app is built and run only by GitHub Actions on
  `windows-latest` (`build.yml`). `Orkestro.Core` and its tests build anywhere (`dotnet test`).
  How the app looks is known only from the owner's screenshots.
- Versions (as Orkestro X): every 0.1, 0.2 … is a beta; 1.0 is the first release for everyone. After it,
  **releases** 1.0, 1.1, 1.2 … and the **betas** before each, 1.1-beta1, 1.1-beta2 … (before 1.1), in
  `VERSION`. A beta is a push to `main` with a new version: `build.yml` publishes tag `v0.N` /
  `v1.1-beta2` ("Orkestro 1.1 beta 2"), pre-release. A release is never a push: the owner starts
  "Release for everyone" (`release.yml`) — it rebuilds the beta's tag under the release's number
  (0.N → 1.0, 1.1-betaN → 1.1) and marks it Latest. Every release's text ends with the installer's
  SHA-256 (the app checks it). The app offers betas only with "Get beta versions" on (untouched: on
  in a beta build). Tags can't be pushed from the session, and the session can't create or edit
  releases: the workflows do. Update `RELEASE_NOTES.md` (a `## <version>` section; `## 1.0` for the
  first release) before publishing. Bump only for finished work.
  Without a beta (owner, 1.5): VERSION holds the release's number (`1.5`) and RELEASE_NOTES.md its `## 1.5` section;
  the push publishes nothing, then "Release for everyone" builds main as 1.5. Only when the owner says so.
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
