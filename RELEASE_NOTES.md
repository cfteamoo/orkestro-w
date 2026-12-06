# Release notes

## 0.3

- Sessions fill the whole area under the tabs: the Remote Desktop picture was placed in a strip a
  few pixels high, and the SSH terminal was one line high (0.2 didn't start it at all). The tab
  strip now shows only the titles; sessions live in their own area and stay as they are, hidden,
  while another tab is open.
- Settings fill the window: the section list goes down to the bottom, the rows start next to it.

## 0.2

- Remote Desktop no longer closes the app when connecting: the client's window is made after
  WinUI's layout pass, its events are handled a moment later, and WinForms no longer takes over
  the app's thread. Each step of a connection goes to the log.
- The SSH terminal fills the whole tab (it was one line high).
- Settings in sections (General, RDP, SSH, Security, Backups, About), one row per setting.
- Menu ☰ → Open the log folder (also in Settings → About).
- Installs into `AppData\Local\Programs\Orkestro`; the 0.1 folder `Orkestro WinUI` is removed. The
  installer stops if the old Electron Orkestro is still in that folder.
- No more "Orkestro Classic is open" mode: Orkestro Classic now keeps its own folders.

## 0.1

The first version of the native Windows app (WinUI 3).

- Connection tree with folders: add, edit, duplicate, delete, drag and drop, sorting A–Z or
  manual, search by name, address or user.
- Remote Desktop through the client of Windows itself: NLA, certificate check, shared clipboard,
  sound, console session, desktop size of the tab or a fixed one, high-DPI scaling.
- SSH terminal with Windows Terminal's colours and font; copy and paste as in Windows Terminal.
  Optional check of server keys (remembered, warns when one changes).
- Sessions in tabs; a connection can be opened again in a new session.
- The same connections file, backups and key as Orkestro Classic. While Orkestro Classic is open,
  connections can be opened here but not changed.
- Master password: turn on, change, turn off, lock. Backups are re-encrypted with it.
- Backups: automatic (daily, weekly or every start), before a new version, manual; restore.
- Export and import of `.orkestro-share` files, for the whole tree or one folder.
- English and Russian.

Not yet: FTP/SFTP connections and VPN (they still open in Orkestro Classic).
