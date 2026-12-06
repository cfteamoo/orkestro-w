# Release notes

## 0.6

A new look: the interface of Orkestro Classic.

- The whole window is Orkestro Classic's interface now: the connection tree, tabs, the ☰ menu,
  settings, connection dialogs, colours and themes, in WebView2. Remote Desktop is still Windows'
  own client; SSH, the connections file, the master password and backups are still native.
- Remote Desktop: the picture is the client's window, kept over its tab. It hides while a dialog
  is open; menus opened over it show through.
- SSH: Orkestro Classic's terminal (copy Ctrl+Shift+C, paste Ctrl+Shift+V, text size Ctrl+= and
  Ctrl+−).
- Import and export: .rdm files (Remote Desktop Manager) and .orkestro-share files, for the whole
  tree or one folder.
- The RDP performance settings (desktop background, visual styles, font smoothing…) are applied;
  Tools → Send Ctrl+Alt+Del.
- Updates are checked in this repository's releases.
- Not here yet: FTP/SFTP connections and VPNs (their settings are shown but do nothing yet). The
  RDP graphics mode setting doesn't apply to Windows' client.

## 0.5

- 0.4 didn't start: the compact look was set up while the app was being created, when its
  resources can't be reached yet. It is set up at launch now, and if any part of it fails the app
  starts with the standard look and writes why to the log.

## 0.4

- Remote Desktop shows the picture (it was black): the client now has a borderless window of its
  own, owned by the main window and kept over the tab — a child window inside a WinUI window isn't
  drawn at all. It follows the window when it moves and hides when it is minimized.
- The SSH terminal takes the keyboard at once, no click needed.
- A compact look: smaller controls and 13 px text everywhere.
- Settings in a small window of their own, with section icons along the top and one short row per
  setting (Ctrl+Shift+,).
- The connection editor is a small dialog with tabs (Connection / Display / Advanced, or Terminal
  for SSH): nothing scrolls. A folder has a small dialog with its name only.
- Menus: shortcuts shown at the right, "Connect" in bold, "Delete" in red and apart; a folder's
  menu adds connections and folders through "Add ›". Ctrl+Shift+L locks.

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
