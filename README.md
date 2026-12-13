# Orkestro for Windows

A native Windows connection manager for Remote Desktop, SSH and FTP/SFTP (WinUI 3, .NET 10).

**Orkestro X for Mac**: [cfteamoo/orkestro-x](https://github.com/cfteamoo/orkestro-x).

- **Remote Desktop** through the client of Windows itself (`mstscax.dll`, the same as Remote
  Desktop Connection): NLA, certificates, clipboard, sound, scaling for high-DPI screens.
- **SSH** with SSH.NET, in a terminal drawn by xterm.js in WebView2, with Windows Terminal's
  colours, font and keys (Ctrl+Shift+F finds text, Ctrl+= / Ctrl+- / Ctrl+0 its size).
- **Files** over SFTP (SSH.NET), FTPS and FTP ([FluentFTP](https://github.com/robinrodricks/FluentFTP),
  MIT): browse, upload and download (drag and drop with Explorer), edit in Notepad, rename,
  permissions, delete.
- **Connection tree** with folders, drag and drop, search; sessions in tabs.
- **Passwords encrypted** (AES-256-GCM) with a master password (Argon2id), always: a default one
  the program makes for each connections file, until you set your own in Settings → Security. The
  default password is kept next to the backups (`Connections-password-<computer>.txt`, the password
  only), so whoever has the backup folder can open them; this computer also remembers it (a copy of
  its key in `master.key`). Your own password is asked only on another computer, when that copy is
  gone, or when you turn remembering off.
- **Backups** of the connections file, restore, re-encryption with the master password.
- **Sharing** with another Orkestro: `.orkestro-share` files, encrypted with their own password; a file
  brings only known settings, and a server check only as "on"; an import never changes a VPN, and a new
  folder or connection gets the file's VPN only if this computer has it.
- **Remote Desktop Manager**: import and export of `.rdm` files, passwords included.
- **Updates**: checks this repository's releases (betas only with "Get beta versions"); "Update" downloads the installer, checks its SHA-256, installs it without its pages and starts the app again.
- English and Russian.

Connections are kept in `Documents\Orkestro\Connections.orkestro` (passwords encrypted), backups
next to it in `Backups` (or in a folder chosen in Settings → Backups), the remembered copy of the password's key (`master.key`) in
`%APPDATA%\Orkestro`. The file formats are the same as in
Orkestro Classic (the Electron app, [cfteamoo/orkestro](https://github.com/cfteamoo/orkestro)), which
keeps its own folders (`Orkestro Classic`): files and `.orkestro-share` exports open in both.

## Layout

| Folder | What |
| --- | --- |
| `src/Orkestro` | The WinUI app: window, tree, tabs, settings, sessions |
| `src/Orkestro.Rdp` | The Remote Desktop client of Windows, hosted in a child window |
| `src/Orkestro.Core` | The connections file, encryption, backups, sharing, `.rdm` files, releases, tree, file lists, interface strings |
| `tests/Orkestro.Core.Tests` | Tests of the core, with files written the way Orkestro Classic writes them |
| `tools/fixtures` | Writes those test files (Node.js) |
| `installer` | Inno Setup script |

## Build

The core and its tests build on any system with the .NET 10 SDK:

```sh
dotnet test tests/Orkestro.Core.Tests
```

The app builds on Windows only. GitHub Actions (`.github/workflows/build.yml`) generates the
Remote Desktop interop from `C:\Windows\System32\mstscax.dll` with TlbImp, publishes a
self-contained x64 build and makes the installer with Inno Setup.

## Releases

`VERSION` holds the version. Betas: every 0.N, and after 1.0 the betas before each release (1.1-beta1,
1.1-beta2 …); a push to `main` with a new beta publishes it as a pre-release. Releases for everyone (1.0,
1.1 …) are made by hand with the "Release for everyone" workflow from the tested beta. Each publishes
`Orkestro-<version>-x64-setup.exe` with its text from `RELEASE_NOTES.md` and the installer's SHA-256.
The app offers betas only with Settings → Updates → "Get beta versions" on. The installer is for the current user and needs no administrator rights; it is
not signed, so SmartScreen asks on first launch (More info → Run anyway).

Third-party components: see `THIRD-PARTY-NOTICES.md`.
