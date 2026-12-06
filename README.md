# Orkestro for Windows

A Windows connection manager for Remote Desktop and SSH. The interface is the one of Orkestro
Classic (HTML/CSS/React in WebView2); the connections file, SSH and Remote Desktop are native
(.NET 10, Windows App SDK).

- **Remote Desktop** through the client of Windows itself (`mstscax.dll`, the same as Remote
  Desktop Connection): NLA, certificates, clipboard, sound, scaling for high-DPI screens.
- **SSH** with SSH.NET, in an xterm.js terminal.
- **Connection tree** with folders, drag and drop, search; sessions in tabs.
- **Passwords encrypted** (AES-256-GCM), optionally with a master password (Argon2id).
- **Backups** of the connections file, restore, re-encryption with the master password.
- **Sharing** with another Orkestro: `.orkestro-share` files, encrypted with their own password.
- English and Russian.

Connections are kept in `Documents\Orkestro\Connections.orkestro` (passwords encrypted), backups
next to it in `Backups`, the key in `%APPDATA%\Orkestro`. The file formats are the same as in
Orkestro Classic (the Electron app, [cfteamoo/orkestro](https://github.com/cfteamoo/orkestro)), which
keeps its own folders (`Orkestro Classic`): files and `.orkestro-share` exports open in both.

## Layout

| Folder | What |
| --- | --- |
| `web` | The interface (React, TypeScript): tree, tabs, terminals, settings, dialogs, import and export |
| `src/Orkestro` | The window with the page (WebView2) and the native side it calls (`Host`) |
| `src/Orkestro.Rdp` | The Remote Desktop client of Windows, in a window of its own kept over its tab |
| `src/Orkestro.Core` | The connections file, encryption, backups, sharing, RDM passwords, updates |
| `tests/Orkestro.Core.Tests` | Tests of the core, with files written the way Orkestro Classic writes them |
| `tools/fixtures` | Writes those test files (Node.js) |
| `installer` | Inno Setup script |

## Build

The core and its tests build on any system with the .NET 10 SDK, the interface with Node.js 22:

```sh
dotnet test tests/Orkestro.Core.Tests
cd web && npm ci && npm run build && npm test
```

`npm run build` puts the page into `src/Orkestro/Web`, which the app takes along.

The app builds on Windows only. GitHub Actions (`.github/workflows/build.yml`) generates the
Remote Desktop interop from `C:\Windows\System32\mstscax.dll` with TlbImp, publishes a
self-contained x64 build and makes the installer with Inno Setup.

## Releases

`VERSION` holds the version (0.1, 0.2 … are pre-releases, then 1.0 …). A push to `main` with a new
version publishes `v<version>` with `Orkestro-<version>-x64-setup.exe`; the text comes from
`RELEASE_NOTES.md`. The installer is for the current user and needs no administrator rights; it is
not signed, so SmartScreen asks on first launch (More info → Run anyway).

Third-party components: see `THIRD-PARTY-NOTICES.md`.
