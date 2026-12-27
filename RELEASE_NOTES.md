# Release notes

## 1.19

- **"Lock dragging in the list" says so.** A row pulled twice within 30 seconds while dragging is locked gets a notice beside it: "Allow for 10 minutes" or "Allow for 1 hour"; a cross, or a click anywhere else, leaves the lock on. Then, or after a start of the app, the lock holds again. Settings → Appearance shows until when dragging is allowed, with "Lock now". One attempt alone still does nothing.
- **Settings → Appearance → Icons: "A double click on an icon opens the properties"** can be switched off. The icon is then as the name is: a double click connects or opens the folder.
- **Backups made before an update count with all the others again** ("Keep" in Settings → Backups), as up to 1.16. In 1.17 and 1.18 the last 3 were kept apart. The next backup removes the oldest beyond that number.

## 1.19-beta1

- **"Lock dragging in the list" says so.** A row pulled twice within 30 seconds while dragging is locked gets a notice beside it: "Allow for 10 minutes" or "Allow for 1 hour"; a cross, or a click anywhere else, leaves the lock on. Then, or after a start of the app, the lock holds again. Settings → Appearance shows until when dragging is allowed, with "Lock now". One attempt alone still does nothing.
- **Settings → Appearance → Icons: "A double click on an icon opens the properties"** can be switched off. The icon is then as the name is: a double click connects or opens the folder.
- **Backups made before an update count with all the others again** ("Keep" in Settings → Backups), as up to 1.16. In 1.17 and 1.18 the last 3 were kept apart. The next backup removes the oldest beyond that number.

## 1.18

- **RDP: a session shows once its picture is there.** Its window used to come up as soon as the server answered, up to half a second before there was anything to show in it; black squares with parts of another server's desktop were seen in that moment. The tab now goes on saying "Connecting…" until the sign-in is done, 2 seconds at most.
- A connection's window: Windows no longer underlines addresses, user names and folders in red as misspelled words.

## 1.18-beta1

- **RDP: a session shows once its picture is there.** Its window used to come up as soon as the server answered, up to half a second before there was anything to show in it; black squares with parts of another server's desktop were seen in that moment. The tab now goes on saying "Connecting…" until the sign-in is done, 2 seconds at most.
- A connection's window: Windows no longer underlines addresses, user names and folders in red as misspelled words.

## 1.17

Everything since 1.15 (there was no 1.16 for everyone).

**New**

- **A connection's window: a button in the address field copies the address**, as those of the user name and the password do.
- **The list of connections: a row's icon opens "Edit…"**, connections and folders alike: a click on the selected row's (under the pointer it turns into an "i"), a double click on any other. A double click on the icon used to connect; the name works as before. Afterwards the keyboard and the selection go back to the tab on the screen.
- **RDP: tabs wait for the VPN or the network**, up to 10 minutes, and connect as soon as it is back. They used to give up after 5 attempts. Orkestro does not dial the VPN for them by itself: press Reconnect on one tab, or connect the VPN in any other way, and the others follow. The time the computer sleeps does not count.
- **Backups and new versions no longer wait for a start.** An Orkestro that stays open makes its daily or weekly backup when it is due, and looks for a new version once a day. It tells about one in a notice under the connections, never with a question over a session.
- **A smaller installer**: Orkestro no longer brings Microsoft's parts for AI, machine learning, search and widgets, which it never used. An update also removes them from the disk.

**Fixed**

- **RDP: a refused sign-in is not repeated.** A tab bringing a dropped session back tried the same password up to 5 times even when it had been changed meanwhile, which could lock the account. The attempts now end at the first refusal, and the tab offers "Enter password…".
- **SSH: type at once.** The keyboard is in the terminal as soon as a session opens, a new session of the same connection too; often a click into it was needed first. The same after the window was minimized, and after a click on the terminal's own tab.
- **No more white flash when an SSH tab is closed.**
- A connection's window: Windows' "clear" cross no longer covers the copy button while one types in a field.
- **SSH, output without a pause** (a large file, a fast log): Ctrl+C ends it within about a second. Everything already received, however much, used to run on. Orkestro now takes no more from the server than the terminal shows. A long paste no longer makes the window stand still.
- **SSH: a terminal "as in the app"** follows when Orkestro switches between light and dark. Open terminals kept the colours they were opened with.
- **FTP: a connection the server has ended is made again by itself.** Servers end idle connections after some minutes; then the next folder opened showed "Object reference not set to an instance of an object". If the server can't be reached, the tab says so in plain words.
- **Remote Desktop: "Reconnect" uses the password as it is saved now.** After the password was changed in the connection, a tab already open still signed in with the old one.
- **FTP/SFTP, Edit: every save reaches the server.** After opening the same file a second time with a download that failed, later saves were silently not sent. Two quick saves no longer go to the server at the same time: one after another, and the last one always arrives.
- **Closing a file tab asks first** when transfers are under way, an edit is not on the server yet, or a file is still open in the editor. The same for closing Orkestro, locking and restarting for another language.
- **Open Documentation no longer searches without an end** when a folder has links that lead round in a circle: each folder is searched once.
- **A VPN no longer stays connected** when its tab is closed right after the VPN came up.
- **An SSH tab closed while it was connecting** no longer leaves its session open until Orkestro closes.
- **Changing the master password:** when the connections file can't be written, its backups keep the old password too. Before, they already had the new one.
- **One damaged password no longer keeps the whole connections file from opening.**

**More reliable**

- **"Restore from a backup…"** on the screen shown when the connections file can't be opened. The file that doesn't open is kept next to the restored one.
- **Files opened from servers are deleted from the temporary folder** when their tab closes. One changed here and not sent, or still in use, stays and goes at a start a day later.
- **A network backup folder that doesn't answer no longer holds up the start.** It is looked for in the background for up to 5 seconds; until it is back, backups go to the default folder.
- **Closing an SSH tab no longer makes the window stand still** for up to a second.
- SSH.NET 2026.0.1: fixes for rare connection failures.
- **Backups made before an update are kept apart** (the last 3): several betas in a day pushed out the daily ones. "Keep" counts all the others.
- **Restoring a backup from another computer** keeps this computer's download folder and editor. Where none is chosen here, those of the backup are taken if they exist here.
- **Windows App SDK 2.7.2** (it was 1.8, which Microsoft no longer updates since September 2026): what Orkestro's windows are drawn with.

## 1.17-beta5

- **RDP: a refused sign-in is not repeated.** A tab bringing a dropped session back tried the same password up to 5 times even when it had been changed meanwhile, which could lock the account. The attempts now end at the first refusal, and the tab offers "Enter password…".
- **RDP: tabs wait for the VPN or the network**, up to 10 minutes, and connect as soon as it is back. They used to give up after 5 attempts. Orkestro does not dial the VPN for them by itself: press Reconnect on one tab, or connect the VPN in any other way, and the others follow. The time the computer sleeps does not count.
- **The list of connections: a row's icon opens "Edit…"**, connections and folders alike: a click on the selected row's (under the pointer it turns into an "i"), a double click on any other. A double click on the icon used to connect; the name works as before. Afterwards the keyboard and the selection go back to the tab on the screen.

## 1.17-beta4

- **SSH: type at once.** The keyboard is in the terminal as soon as a session opens, a new session of the same connection too; often a click into it was needed first. The same after the window was minimized, and after a click on the terminal's own tab.

## 1.17-beta3

- **No more white flash when an SSH tab is closed.** The closed terminal left the window before the next tab was drawn, and the light grey WinUI keeps under a terminal showed for a moment. It now leaves once the next tab is on the screen.

## 1.17-beta2

- **A smaller installer**: Orkestro no longer brings Microsoft's parts for AI, machine learning, search and widgets, which it never used. An update also removes them from the disk.
- **SSH, output without a pause** (a large file, a fast log): Ctrl+C ends it within about a second. Everything already received, however much, used to run on. Orkestro now takes no more from the server than the terminal shows. A long paste no longer makes the window stand still.
- **SSH: a terminal "as in the app"** follows when Orkestro switches between light and dark. Open terminals kept the colours they were opened with.
- **Backups and new versions no longer wait for a start.** An Orkestro that stays open makes its daily or weekly backup when it is due, and looks for a new version once a day. It tells about one in a notice under the connections, never with a question over a session.
- **Backups made before an update are kept apart** (the last 3): several betas in a day pushed out the daily ones. "Keep" counts all the others.
- **Restoring a backup from another computer** keeps this computer's download folder and editor. Where none is chosen here, those of the backup are taken if they exist here.
- Settings: "General" is highlighted when they open.

## 1.17-beta1

- **Windows App SDK 2.7.2** (it was 1.8, which Microsoft no longer updates since September 2026): what Orkestro's windows are drawn with. Everything should look and work as before.
- **FTP: a connection the server has ended is made again by itself.** Servers end idle connections after some minutes; then the next folder opened showed "Object reference not set to an instance of an object". If the server can't be reached, the tab says so in plain words.
- **An empty connection list tells the right way to add the first one**: a right-click in it, or the ☰ menu → Add. It spoke of a "+" button that the toolbar doesn't have out of the box.

## 1.16-beta1

**Fixed**

- **Remote Desktop: "Reconnect" uses the password as it is saved now.** After the password was changed in the connection, a tab already open still signed in with the old one.
- **FTP/SFTP, Edit: every save reaches the server.** After opening the same file a second time with a download that failed, later saves were silently not sent. Two quick saves no longer go to the server at the same time: one after another, and the last one always arrives.
- **Closing a file tab asks first** when transfers are under way, an edit is not on the server yet, or a file is still open in the editor. The same for closing Orkestro, locking and restarting for another language.
- **Open Documentation no longer searches without an end** when a folder has links that lead round in a circle: each folder is searched once.
- **A VPN no longer stays connected** when its tab is closed right after the VPN came up.
- **An SSH tab closed while it was connecting** no longer leaves its session open until Orkestro closes.
- **Changing the master password:** when the connections file can't be written, its backups keep the old password too. Before, they already had the new one.
- **One damaged password no longer keeps the whole connections file from opening.**

**More reliable**

- **"Restore from a backup…"** on the screen shown when the connections file can't be opened. The file that doesn't open is kept next to the restored one.
- **Files opened from servers are deleted from the temporary folder** when their tab closes. One changed here and not sent, or still in use, stays and goes at a start a day later.
- **A network backup folder that doesn't answer no longer holds up the start.** It is looked for in the background for up to 5 seconds; until it is back, backups go to the default folder.
- **Closing an SSH tab no longer makes the window stand still** for up to a second.
- SSH.NET 2026.0.1: fixes for rare connection failures.

## 1.15

- **A connection's right-click menu in the tree, in a new order** (as in Orkestro X 1.1): Copy user name, Copy password and the new **Copy address**; then Connect, Connect as… and the rest of connecting (Connect with mstsc for RDP; Connect (new session) and Open SFTP for SSH); Rename and Duplicate; Delete; and last Open Documentation (when turned on) and Edit…. The same for every kind of connection.
- **Copy address** copies the address, with ":port" when the port is not the usual one of that kind of connection (RDP 3389, SSH and SFTP 22, FTP 21, FTP with implicit TLS 990); an IPv6 address with a port goes in brackets: `[2001:db8::5]:3390`.
- SSH: "Connect again (new session)" is now **"Connect (new session)"**, and it is always in the menu, usable while a session of that connection is open.
- A folder's menu: Edit… is last, after Delete.
- A tab's right-click menu no longer has Copy user name, Copy password and Edit…: it keeps what is about the session — Reconnect, Send Ctrl+Alt+Del (RDP), Open SFTP (SSH), Info (RDP), Close.

## 1.14

- **Open Documentation** (as in Orkestro X 1.1): turn on Settings → General → Documentation → "Open server documentation" and add the folders where your servers' text files are. A connection's menu then begins with "Open Documentation": it finds the connection's file in those folders and their subfolders by the connection's saved password, then by its address (in the file's text and in its folder and file names), and opens it in the program Windows has for its type (Notepad when there is none). When several files are found, a list shows what each one has: password and address, address, or password only.
- Files of the chosen types are searched (txt, md out of the box; empty: every text file), up to 1 MB, in UTF-8, UTF-16 or Windows-1251; hidden files and files not downloaded from the cloud are left out. Several folders can be added at once.
- Every search starts anew: nothing is kept between searches, and the log gets one line with the number of files found and the time, never the password or file names. The folders and types are kept on this computer only, not in the connections file.
- The search reads thousands of files in a fraction of a second: folders at any depth and files are handled side by side on many threads.

## 1.14-beta4

- **"Looking for the documentation…" shows only when a search takes over half a second** (it showed on nearly every search, as Windows' antivirus looks at each file opened).
- **The log keeps one short line per search**: how many files were found and how long it took. The detailed numbers of the betas are gone.

## 1.14-beta3

- **Open Documentation reads Windows-1251 files faster**: whether a file is UTF-8 is now checked without an error for each file that isn't (each Windows-1251 file cost one).
- **The log line tells what reading took**, summed over the threads: opening the files (when the antivirus looks at them), reading and closing them, and checking their text.

## 1.14-beta2

- **Open Documentation searches faster**: every folder, at any depth, is listed on its own thread (1.14-beta1 did so only for the first level's folders, the rest one by one), files are read while folders are still being listed, and several threads work per processor core, as the search mostly waits for the disk, the network and the antivirus. A file another program keeps open is read too. The log line also tells how many folders were listed and how many threads worked.

## 1.14-beta1

- **Open Documentation** (as in Orkestro X 1.1): with Settings → General → Documentation → "Open server documentation" on, a connection's menu begins with "Open Documentation". It finds the connection's text file in the chosen folders and their subfolders, by the connection's saved password, then by its address (in the file's text and in its folder and file names), and opens it in the program Windows has for its type (Notepad when there is none). Several files: a list to choose from, with what each has. Files of the chosen types (txt, md out of the box; empty: every text file), up to 1 MB, in UTF-8, UTF-16 or Windows-1251; hidden files and files not downloaded from the cloud are left out. Nothing is kept between searches; the log gets one line of numbers per search, never the password or file names. The folders and types are kept on this computer only, not in the connections file.

## 1.13

- **Settings → Appearance → VPN panel: "Panel colour" comes first**, then "Style".

## 1.12

- **Settings → Appearance → Interface**: "Optimal", the sizes of Orkestro Classic's connection and settings windows (smaller text, rows and buttons), now out of the box; or "Like Windows", Windows' own sizes as until now. The row is right before the toolbar's.
- **The settings are fewer**: "Classic menus" is gone (the ☰ and right-click menus are always Orkestro Classic's, as they were out of the box), and so is "Accent colour" (always Windows' own).
- **The chosen section of the settings looks like the chosen row everywhere else**: a pale accent fill with an accent border, instead of Windows' grey with a blue bar.
- **Switches no longer "turn on" before the eyes** when a settings page, a connection's window or the VPN panel opens.
- **Check boxes are smaller**: 16 px instead of Windows' 20.
- **Settings → Backups opens at once**: the backups are checked in the background after the program opens, and each check is kept until it closes.
- **Remote Desktop: the warning about the server's certificate opens in the middle of the connection's area**, not in the top left corner, and so do the client's other windows.

## 1.12-beta4

- **The "Accent colour" setting is gone**: the accent is always Windows' own. A colour chosen before gives way to Windows' (its field stays in the file).
- **The chosen section of the settings looks like the chosen row everywhere else**: a pale accent fill with an accent border, in both Interface choices. It was Windows' grey, with a blue bar under "Like Windows".

## 1.12-beta3

- **Remote Desktop: the warning about the server's certificate opens in the middle of the connection's area** (with Check the certificate on), and so do the client's other windows. It opened in the top left corner: the session's window, by which the client places its windows, was put over the tab only after signing in; while connecting it was a small hidden window in the screen's corner. It is now over the tab from the start (hidden until the session is there). A window moved by hand stays where it was put.

## 1.12-beta2

- **Settings → Appearance → Interface** (was "Sizes in windows"): "Like Windows" (was "Standard") or "Optimal" (was "As in Orkestro Classic"), now **"Optimal" out of the box**; a choice made in 1.12-beta1 stays. The row has moved down, right before the toolbar; after a change the settings open again at it.
- **The "Classic menus" setting is gone**: the ☰ and right-click menus are always Orkestro Classic's (as they were out of the box), and the menus with icons are taken out.
- **Switches no longer "turn on" before the eyes** when a settings page, a connection's window or the VPN panel opens: Windows faded each switch's On look in every time it appeared.
- **Check boxes are smaller**: 16 px instead of Windows' 20, filled with the accent and a white tick when ticked (the toolbar's buttons in the settings, the lock screen, the export window).
- **Settings → Backups opens at once**: each backup was read and checked on every opening, and the list stayed empty meanwhile. The checks are now kept until the program closes (a backup is checked again when it or the keys change), run away from the window, and start in the background right after the program opens; "Backup from elsewhere" shows at once.

## 1.12-beta1

- **Settings → Appearance → Sizes in windows**, the first row: "Standard" (as until now, out of the box) or "As in Orkestro Classic" — the connection and settings windows in Orkestro Classic's sizes: text 13 in boxes, lists and buttons, hints 11, smaller header and tabs, lower rows, more room between groups, buttons 28 high and as wide as their words, a smaller Settings heading, and no blue bar at the chosen section. Corners and the boxes' widths stay as they are. Settings show the new sizes at once; a connection's window the next time it opens.

## 1.11

- The "Like old Windows" look of the 1.11 betas is taken out: Orkestro looks and works as in 1.10.

## 1.10

- **Remote Desktop: a "\" at the end of the Domain box is a separator, not part of the domain** — ".\" is taken as ".", "CORP\" as "CORP". Such a domain went to Windows whole, and "Connect with mstsc" got the user name with two backslashes (".\\user"). The connection itself stays as it is.
- **Import from Remote Desktop Connection Manager: an account of the server itself always comes in as ".\user" with no domain** — also when RDCMan has the domain ".", ".\", "[server]" or "[display]". A dot alone in the Domain box was easy to miss; ".\user" is sent to Windows as the user "user" of the domain ".", the same in Orkestro Classic and Orkestro X. Importing the same file into the same folder again brings connections imported before to this form. Other domains come in as they are.

## 1.9

- **"Connect again (new session)" only for SSH connections**, as in Orkestro Classic. A second Remote Desktop session of the same user took the first one over, so the item is gone from Remote Desktop and FTP connections.

## 1.8

- **Remote Desktop: a domain written in the user name wins over the Domain box**, as in Orkestro Classic. ".\user" (an account of the server itself) is sent to Windows as the user "user" of the domain ".", and "DOMAIN\user" as "user" of "DOMAIN". Before, the name went whole together with the Domain box, and such a sign-in failed — also for connections imported in 1.7 as ".\user". A name like "user@domain" goes without the Domain box.
- **Import from Remote Desktop Connection Manager**: a user name with its own domain no longer brings RDCMan's Domain box along (it was a stray "." next to ".\user").

## 1.7

- **Import from Remote Desktop Connection Manager**: a server's own account written there as the domain "[server]" or "[display]" comes in as ".\user" — Windows knew no such domain, and the sign-in failed. User names already given as ".\user" are kept as they are.

## 1.6

- **Backups: the last 14 are kept out of the box** (it was 7); a number chosen in the settings stays.
- **SSH with "Connect as…"**: without a password the program asks for it instead of trying to connect without one.
- The build now stops at any warning of the compiler, so none goes by unseen (the two there were are fixed).

## 1.5

- **The list of backups no longer disappears after restoring a backup** (from the list or from a file): the page
  was built twice in a row and its list could not go into the second card. Leaving the page and coming back
  showed it again.

## 1.4

- **Restore from file… also tries the password files next to the chosen file** (Connections-password-….txt): a
  whole backup folder copied from another computer opens without asking for its password. Those files are only
  read, neither changed nor copied, and their password is not kept; the restored connections are encrypted with
  this file's password, which does not change.

## 1.4-beta1

- **Restore from file… also tries the password files next to the chosen file** (Connections-password-….txt): a
  whole backup folder copied from another computer opens without asking. They are only read; the restored
  connections are encrypted with this file's password, which does not change.

## 1.3

- **Restore a backup from anywhere:** Settings → Backups, first row "Backup from elsewhere" → "Restore from file…":
  an .orkestro file from another folder or another computer. As with a backup of the list, the current connections
  file is saved as a copy first; the chosen file is only read.

## 1.3-beta1

- **Restore from file…** in Settings → Backups (first row of the list): a backup kept in another folder or brought
  from another computer.

## 1.2

- **Update no longer hangs on a fast line** (a terminal server): the download runs off the window, its progress
  shows a few times a second, and a download without data for 30 seconds ends with an error instead of waiting
  for ever. This works from the next update on: the one to this version is still downloaded by the version
  installed.
- **Import from the ☰ menu goes to the top of the list** by default; from a folder's menu, into that folder.
- **Icons of the list are blue out of the box** (they were grey).
- **Right click on the empty part of the list:** as every right-click menu, words only: "New folder", "New RDP
  connection", "New SSH connection", "New FTP/SFTP connection", and "Lock dragging" (the setting of Settings →
  Appearance) with its check mark at the right. The order of the list stays in the toolbar's button.

## 1.2-beta3

- **The list's empty-part menu starts its words at the left edge**, as every right-click menu (in 1.2 beta 2 an
  empty icon still kept its place and pushed them right).

## 1.2-beta2

- **Right click on the empty part of the list** looks as every right-click menu: words only, from the left
  edge (no icons, which pushed some words to the right); "New folder" first, then "New RDP connection", "New SSH
  connection", "New FTP/SFTP connection"; "Lock dragging" with its check mark at the right.

## 1.2-beta1

- **Update no longer hangs on a fast line** (a terminal server): the download stopped at the start and the window
  stopped answering. It now runs off the window, its progress shows a few times a second, and a download without
  data for 30 seconds ends with an error instead of waiting for ever. This works from the next update on: the one
  to this version is still downloaded by the version installed.
- **Import from the ☰ menu goes to the top of the list** by default (it took the folder chosen in the list);
  from a folder's menu, into that folder, as before.
- **Icons of the list are blue out of the box** (they were grey).
- **Right click on the empty part of the list:** "Lock dragging" (the setting of Settings → Appearance, with a
  check mark) instead of the order, which stays in the toolbar's button.

## 1.1

- **The connection and folder windows: every box starts at one line on every page**, all of one width (the ↺
  that puts a default back keeps its space at the left of each); the port box too, narrow as it is, now without
  the "Usually 3389." under it.
- **A folder's VPN is in a section of its own**, with a "VPN" heading, under the name.

## 1.1-beta3

- **No "Usually 3389." (or 22) under the port box.**

## 1.1-beta2

- **The port box starts at the same line as the other boxes** (it stuck out to the left in 1.1 beta 1); it stays
  narrow.

## 1.1-beta1

- **The connection and folder windows: every box starts at one line on every page**, and all are one width: the
  boxes without the ↺ (put the default back) keep its space too. Before, those were wider and started further
  left, so the two boxes of the VPN page did not line up. The port box stays as it was.
- **A folder's VPN is in a section of its own**, with a "VPN" heading, under the name.

## 1.0

Orkestro — a native Windows connection manager for Remote Desktop, SSH and FTP/SFTP. The first release for
everyone.

- **Remote Desktop** through Windows' own client, the one Remote Desktop Connection uses: NLA, certificates,
  clipboard, sound, high-DPI scaling. When a session ends, Windows' own words say why; a dropped session
  reconnects in its tab.
- **SSH** in a terminal with Windows Terminal's colours and font, search and text size; **files** over SFTP,
  FTPS and FTP: drag and drop with Explorer, editing in Notepad, permissions.
- **VPN without a separate step:** a VPN set up in Windows is chosen once on a folder; Orkestro brings it up
  before a session and can disconnect it after the last one.
- Connection tree with folders and search, sessions in tabs; colours you can set.
- Passwords encrypted (AES-256-GCM, Argon2id); backups; `.orkestro-share` files to share connections with
  Orkestro X for Mac and Orkestro Classic; Remote Desktop Manager import and export.
- **Updates itself:** Update downloads the new version, checks its SHA-256, installs it and starts Orkestro
  again. Betas of the next versions come only with Settings → General → Get beta versions.
- English and Russian.

**Installing:** run the installer. It installs for the current user, without administrator rights; Windows 10
1809 or later, or Windows 11, x64. It is not signed yet, so Windows may say "Windows protected your PC": click
"More info", then "Run anyway".

## 0.66

- **A Remote Desktop tab is grey while a dropped session is being brought back** ("Reconnecting…"), as an ended
  one; it is black again once connected. Meanwhile the server is not marked as connected in the list, and a
  double click on it or Reconnect in the tab's menu does what that screen's Reconnect does (it first drops the
  attempt under way).
- **Closing a terminal tab:** the terminal gives the keyboard to the tab shown instead before it goes, as when
  another tab is chosen. For the white flash seen when closing an SSH tab (a likely cause, not a confirmed one);
  the log now says whether the closed terminal had the keyboard and whether the window lost its active state
  just then.

## 0.65

- **Tabs: "Medium" width, now the default** (Settings → Appearance → Tabs → Tab width): every tab 180 px, as
  Orkestro Classic's tabs of one width were; all shrink alike when they don't fit. "All the same" (240 px) is
  now called "Like Windows"; "As wide as the title" stays.

## 0.64

- **An import never changes a VPN.** Folders and connections already in the list keep theirs, whatever the file
  says. A new folder or connection gets the file's VPN only when this computer has a VPN of that name (Settings →
  Network → VPN); otherwise none: a folder follows the folder above, a connection takes its folder's. "No VPN"
  comes as it is. The import window says which of the file's VPNs this computer has not.

## 0.63

From Orkestro X (the Mac app):

- **A shared file (.orkestro-share) brings only known settings.** Each with a value of its kind; a server check
  can come from a file only as "on" (a colleague's file no longer turns your check of a server's key or
  certificate off), and a file can no longer change an existing connection's place or kind.
- **No Remote Desktop Manager passwords left in the connections file.** Orkestro Classic kept the whole RDM
  record of an imported connection, RDM's own copy of its password included (which anyone can read: RDM's key
  is built into RDM). Opening the file now takes those out of it and of its backups; shared files carry none,
  and none are taken from them.
- **Closing the window with connections open asks first** ("Close 3 open connections?"); so do ☰ → Exit and
  Update.
- **Terminal:** Ctrl+= / Ctrl+- / Ctrl+0 make the text bigger, smaller, as it was, in every open terminal too
  (☰ → View shows the keys); Ctrl+Shift+F in a terminal finds text in it (Enter: next, Shift+Enter: previous,
  Esc: close), as in Windows Terminal. Elsewhere Ctrl+Shift+F is still the list's search.
- **Update installs without the installer's pages** (only its progress) and starts Orkestro again.
- **File transfers show their progress on the taskbar button**, as Explorer's copying does.
- **Import lists the connections it will change** before anything is imported: those already in the tree with
  the same name and address in the same folder (their user name, port, password and settings come from the
  file).
- "Release for everyone" takes the release's text from main (the beta's tag does not have it yet).

## 0.62

- **An ended session's tab icon is grey too**, as its title (0.61 greyed only the title: WinUI draws a tab's
  icon once, so the tab now gets a new icon in the grey colour, and the usual one back when it reconnects).

## 0.61

- **A tab whose session has ended is grey**: its title and icon take Windows' disabled colour (signed out,
  disconnected, failed); its × stays as it is.
- **A double click on a server in the list whose tab says "Session ended"** reconnects, as the screen's
  Reconnect button does (after a wrong password: Enter password…). A live tab is only brought forward.

## 0.60

- **Tabs shrink when they do not fit.** With tabs as wide as their titles, the longest titles are cut first
  (with "…") down to one common width, while short titles stay whole until that width comes down to them;
  at the narrowest a tab keeps its icon and its ×, and only then do the arrows appear. Tabs of one width
  now shrink down to the icon and the × too (they stopped at 100 pixels).
- Closing tabs one after another with the ×, the other tabs keep their widths while the pointer is on the
  tab bar, so the next × stays under the pointer.

## 0.59

- **Connect with mstsc** opens Windows' own Remote Desktop Connection window with its settings shown
  and the address, port and user name filled in, instead of connecting at once: press Connect when
  ready, changing any setting first. No password is put there; the VPN comes up first, as before.

## 0.58

- **Betas and releases**, as on the Mac. Every 0.N is a beta; from 1.0 on there are releases for
  everyone (1.0, 1.1 …) and the betas before each of them (1.1 beta 1, 1.1 beta 2 …).
  **Settings → Updates → Get beta versions**: off, only releases are offered. Untouched, it is on
  where a beta is installed, so whoever tests betas keeps getting them.
- **The installer's SHA-256** is under every release's text, and **Update** checks the downloaded
  installer against it: a file changed on its way is not started.
- The update window says when the new version is a beta; About shows "1.1 beta 2" for a beta.

## 0.57

- **The scroll bar of the connection list and of the search results shows only while the list scrolls**,
  as on the Mac, on every computer: with Windows' animation effects off its thin line stayed by the
  sidebar for good. To drag the bar, scroll a little first.

## 0.56

- **Enter presses the main button** of the connection, folder and settings windows (Save, Done) from any
  field: a number (the port), a list or a switch kept the key before, and the settings had no Enter at all.
  A button still presses itself on Enter, an open list picks its item, a field of several lines starts a
  new line.
- **Reconnect on the "Reconnecting" screen** works as Reconnect in the tab's menu: the attempts stop and
  the tab connects as any other connection, its VPN brought up if it has one. The attempts themselves
  still leave the VPN alone.

## 0.55

- **A dropped Remote Desktop session is brought back by the tab alone**: Microsoft's own reconnection
  is off, so its window no longer comes up in turn with the tab's screen (0.53). The tab connects anew
  with the same sign-in, and the server puts you back into your open session: up to 5 attempts, one
  every 5 seconds. **Reconnect** now always works: it starts a new attempt at once.
- **The reasons are in Microsoft's own words**, in English and Russian, as Windows has them ("another
  connection" in Russian as the Remote Desktop Connection window says it); the server's name is put
  where Windows leaves it out.

## 0.54

- **Updates install from the app**: "A newer version" now has **Update**. Orkestro downloads the
  installer itself (with its progress and Cancel), checks that it is complete, starts it and closes. Run
  from the browser's download bar, the installer sometimes did not start at the first click. If the
  download fails, the release's page can be opened instead.

## 0.53

- **Remote Desktop says why a session ended**, under "Session ended" / "Could not connect": signed in from
  another computer, disconnected or signed out by the administrator, idle, no such user, the computer not
  found or not answering (each cause on its own line), a timeout. Rarer reasons keep Windows' own text;
  signing out or disconnecting yourself says nothing more.
- **Wrong user name or password**: "Enter password…" opens the sign-in window with the user name filled
  in; what is typed is kept for this tab only, as with "Connect as…".
- **A dropped connection (the network, a VPN turned off) is brought back on the tab's own screen**
  instead of Microsoft's "Reconnecting" window: up to 5 attempts, one every 5 seconds, "Reconnect" for the
  next one at once, "Cancel" to stop.
- **Settings → Appearance → VPN panel**, a group of its own after the colours: Style and Panel colour.
  The panel's colour is now Windows' own out of the box (the tab bar's shade is still in the list).

## 0.52

- **Settings → Appearance → VPN panel colour**: a shade of the tab bar (as before, out of the box),
  Windows' own colour, a colour of the sidebar's list or a colour of your own.
- **Settings → Appearance → VPN panel**: a list (out of the box, as before 0.50) or cards (as in
  0.51). Both are as wide as Windows' own VPN panel.
- The **Dark sidebar edge** switch is gone: the edge is light, as it was with the switch off.

## 0.51

- **The VPN panel is as wide as Windows' own** (360, it was 342), and its cards go from edge to
  edge, without corners or sides: the names have more room.

## 0.50

- **The VPN panel looks like the settings**: the VPNs are in white cards with a line between the
  rows, "Connected" first and "Others" below, and "On" / "Off" before every switch. A message under a
  name (connecting, an error in red) stays as it was.

## 0.49

- **The dark grey line under the tab bar is always there** (in 0.48 it came only with the
  setting).
- **Settings → Appearance → Dark sidebar edge** (off by default, to try) now changes only the
  sidebar's edge: dark grey from the window's top to its bottom, meeting the line under the tabs.

## 0.48

- **Settings → Appearance → Dark dividing lines** (off by default, to try): a dark grey line under
  the tab bar, always, under the selected tab too, and the sidebar's edge in the same grey from the
  window's top to its bottom. A session's own windows and tabs are as light as the tab bar, and the
  two ran together.

## 0.47

- **A default password of its own for every connections file**, instead of `cloudforest`, which
  everyone had. The program makes it (20 letters and digits) and remembers it on this computer; it
  is kept next to the backups in `Connections-password-<computer>.txt` (the password only), so the
  backups still open if this computer's copy is lost. A file on `cloudforest` moves to a password of
  its own at the first start, its backups with it. The password file is checked at every start and
  before every backup, moves with the backups, and comes back if deleted; "Keep" never deletes it.
  Whoever has the backup folder can open the backups: Settings → Security says so.
- **Set your own password** removes the default password's file once every backup is re-encrypted,
  and offers to copy the previous password for backups copied elsewhere. "Back to the default
  password" is gone.
- **Restoring a backup never changes the file's password**: the backup is re-encrypted with the
  current one. A backup locked with a password the program doesn't know asks for it.
- **Backup folder**: Change… moves the backups (and the password file) without a question, and
  warns when the new folder already has backups ("Keep" counts them too). Backups made in the
  default folder while the chosen one couldn't be reached move back to it.

## 0.46

- **RDP tabs work on Windows Server 2019.** Its Remote Desktop client lists the newest control
  (MsRdpClient10) in the registry but doesn't make it, and the tab failed with "class not available".
  The program now tries each control for real, newest first (10, 9, 8, 7), and takes the first one
  this Windows makes; the log says which ones it skipped.

## 0.45

- **"Connect as…"** in the list's menu of RDP, SSH and FTP/SFTP connections (third, after Connect;
  RDP's "Connect with mstsc" moves down one): the sign-in is typed every time, never the saved one.
  The window comes with the user name and password empty (RDP: the domain only when the connection
  has it in its own field). Always a new tab, titled "name (user)"; Connect still goes to the tab
  signed in as saved. The VPN works as for Connect. On that tab Reconnect, Copy username, Copy
  password, Open SFTP and Open in terminal use what was typed, kept in memory until the tab closes.

## 0.44

- **Tab menus as in Orkestro X**: Copy username, Copy password; Edit…; Reconnect (RDP: Send
  Ctrl+Alt+Del; SSH: Open SFTP); then RDP's **Connection details** (what the session asked the
  server for: address, screen, scale, colour depth, NLA, console, clipboard, sound, performance;
  "Copy" takes it to the clipboard) and Close tab. "Close the other tabs" is gone.
- **"Connect with mstsc"** for RDP connections in the list (third, after Connect): the folder's VPN
  first, by the rules of a tab, then the address is checked, then Windows' Remote Desktop client
  opens with only the address and port. The program doesn't follow mstsc: the VPN stays up as if
  turned on in the VPN panel.
- **A password change never stops on one password that doesn't open**: a backup with such a
  password is left as it is and marked damaged in the list (it can still be restored); in the
  connections file such a password is left as it is, and the program names the connections whose
  password has to be typed again. When a backup is left so, the keys that open it stay.
- **The file is checked before it is written**: every password must open with the current key
  (those that already didn't when the file was read excepted), or nothing is written and the file
  on the disk stays as it was. On the Mac a copy kept from before a password change was written
  over the file once; this app never kept one, and now it couldn't write one either.
- **"Lock" is hidden while the default password is used**: everyone knows that one.
- **"Keep the last N" counts every backup together**, "Before version …" and "Before restore"
  included (they were kept apart, up to 5 more; and they cut the others to 7 whatever the setting
  said).
- **The log keeps the lines before the last 1 MB** in `orkestro.old.log`, instead of starting over
  empty.
- Two backups made within one millisecond no longer get the same name (the second failed).

## 0.43

- **Another folder for the backups**: Settings → Backups → "Change…". The backups made so far
  move there (copied first; the old ones go only when every copy is there); the program's other
  files are not touched. The folder is kept on this computer only. When it can't be reached (a
  drive taken out, a network down), backups are made in Documents\Orkestro\Backups meanwhile, and
  Settings says so. Choosing Documents\Orkestro\Backups goes back to it.
- **Ctrl+Alt+Del is sent once its menu has closed**, instead of after a fixed 250 ms that a slow
  close could outlast.

## 0.42

- **There is always a password, as in Orkestro X**: the connections file and the backups are
  always encrypted with the master password, the default one (`cloudforest`) until you set your
  own. A file without a password (a new installation, or one from before) is moved to the default
  password at the first start, after a backup, with every backup the old keys open; `vault.key`
  and the old keys are removed. No question, and no window at the first start any more.
- **This computer remembers the password** in `master.key` (a copy of its key, a plain file in the
  program's folder, as on the Mac; 0.40-0.41's copy encrypted by Windows becomes it). When it is
  gone or doesn't fit, the default password is tried first; with your own password the program
  asks once, says why, and remembers it again.
- **Settings → Security**: with the default password, "Set your own password"; with your own,
  "Change password", "Back to the default password" (both ask for the current one) and "Remember
  the password on this computer" (off: `master.key` is removed and the password is asked at every
  start).
- **Exporting** (with the passwords inside) asks for the master password when this computer
  doesn't remember it.

## 0.41

- **The RDP, SSH and SFTP icons are as tall as the folder**: in the tree's rows of 22 px they lost
  their top and bottom lines (they were as tall as their box, as Windows 11's monitor is), and in
  Settings they stood out. Same width as before; the FTP disk lines up with them, and a connected
  server's pale green fills the new drawings.
- **"Not now" when the master password is asked for at the start**: the program then opens
  without it and doesn't ask again; Settings → Security turns it on. Esc does the same.

## 0.40

- **A master password from the first start**: a new installation, and the first start of this
  version without one, ask to set it, and the program opens once it is set. The connections file
  and every backup are then locked by the password, not by a key kept only on this computer (a
  key that was lost with its folder took the file and the backups with it). Turned off in
  Settings → Security, it is not asked for again.
- **This computer remembers the master password** (on by default): a copy of its key, encrypted by
  Windows for your account (as the Remote Desktop client's saved passwords), so it is not typed
  at every start. The password itself is kept nowhere. When the copy is gone or doesn't fit
  (Windows reinstalled, the folder removed, another computer), the program asks for the password
  once, says why, and remembers it again. Settings → Security → "Remember the password on this
  computer" turns it off.

## 0.39

- **"New folder" has Orkestro's own icon**, drawn on its folder after Windows 11's: the folder
  with a round plus in its corner. On the toolbar, in the "Add" menus and on the file tab.

## 0.38

- **All of Orkestro's connection icons are one set, as large in their box as Windows' own**:
  - the folder is full size;
  - the VPN shield has a keyhole, as Windows 11's;
  - RDP has Orkestro's own monitor, drawn after Windows 11's (also on Windows 10). It is used in the
    tree, on the tabs, in the menus, on the toolbar, in Settings and in the connection window, and a
    connected server's screen is still pale green;
  - "Collapse all folders" uses the new folder;
  - SSH, FTP and SFTP are redrawn full size, with lines as thick as the others'.
- **The icons stand in the middle of their place**: the font told Windows to move each one left
  by its blank margin (the shield stood 2 px left of the middle). The VPN button without a name
  has the same room at both sides of its shield.
- **The sidebar's edge and the line under the tabs meet in one clean corner**, in one colour: the
  line under the tabs no longer sticks out 2 px over the sidebar, and both lines are drawn over
  the tab bar's colour, so they look alike.

## 0.37

- **The VPN icon is a shield on Windows 10 too**: Orkestro's own, drawn as its other own icons
  (Windows 10 has another drawing under Windows' VPN icon). On the tab bar and in Settings → VPN.
- **Folders have Orkestro's own icon, drawn after Windows 11's**, everywhere: the tree, the
  folder window, the import and export windows, the file tab. Windows 10's folder icon is
  another, taller drawing, and at rows of 22 and 24 px its top and bottom were cut.
- **The VPN panel stays under its button** when the window goes under the taskbar or off the
  screen: it is as tall as the room on the screen, not as the window (Windows moved a taller one
  up, away from the button).

## 0.36

- **The program starts again** (0.35 closed at once: it asked Windows for its resources before
  Windows had them ready). Everything of 0.35 is in it.
- An error at the very start of the program now goes into its log, and every build runs the
  program on Windows: no release is published when it does not get to its window or writes an
  error at its start.

## 0.35

- **A thin line between the sidebar and the sessions' area**, in Windows' divider colour: they no
  longer run together on Windows 11.
- **The connections' tree is spaced as in Orkestro Classic**: the arrow near the row's edge and
  the icon right after it (the icon stood 44 px from the edge, now about 24).
- **The menus' highlighted item and the drop-down lists' chosen one look as the tree's selected
  row**: a pale fill of the accent colour with an accent border.
- **The VPN panel** starts just under the tab bar (it covered its foot), has the 8 px corners of
  the menus, and with the tab bar "As in Windows" it is white as they are (it was grey). Its
  colour still follows the tab bar's otherwise.
- **The VPN icon on the tab bar is as large as the toolbar's icons.**
- **The line under a field in use is 1 px** (it was 2).
- **Remote Desktop: the desktop background is on out of the box** (a choice made before stays).
- **Removed: "Tab bar across the full width" and the toolbar's size** (always the medium one).

## 0.34

- **The VPN panel takes a light shade of the tab bar's colour** (Settings → Appearance → Tab
  bar colour): a blue tab bar, a light blue panel; a custom colour, a light shade of it; in the
  dark theme a dark shade. With the tab bar "As in Windows" it keeps Windows' own colour, as the
  menus do.
- **"Switch off another company's VPN" is off out of the box** (Settings → VPN): Windows keeps
  several VPNs up at once. A choice made before stays as it is.

## 0.33

- **The VPN panel opens every time**, not only the first time (0.32: its list was put into a new
  scroller at each opening, which Windows refused, and the button did nothing). What goes wrong
  when it opens is now in the log.

## 0.32

- **The VPN button on the tab bar is always there** (Settings → VPN → Show on the tab bar): its
  icon alone when no VPN is up, the name of the VPN that is (without "VPN:"), or "Several VPNs".
  A click opens the VPN panel, down to the bottom of the window: every VPN of Windows, the
  connected ones first, each with a switch. On connects it (with the sign-in Windows keeps for
  it, or Windows' own sign-in window), off disconnects it; the others stay up. A long name
  wraps; what went wrong is said under the name.
- **The installer shows its folder with a "Change…" button**, at the first installation and at
  every update ("Ready to install"). By default the folder stays as it is; a folder not called
  Orkestro gets an "Orkestro" folder inside it. Moved at an update, the old program folder is
  removed (connections, settings and backups are kept apart and stay as they are).

## 0.31

- **Import and export windows, as in Orkestro Classic.** Importing asks where to put the file's
  connections (the top of the list or any folder; by default the folder of the menu, or the one
  chosen in the list) and what to take: everything in the file or the checked folders.
  Exporting asks for the whole tree or the checked folders; opened from a folder's menu that
  folder is checked and named ("The folder … and everything in it"). An Orkestro file's
  password is asked in the same window. The same for Orkestro, Remote Desktop Manager and RDCMan
  files.
- **Import from RDCMan** (Remote Desktop Connection Manager, Microsoft Sysinternals, .rdg):
  groups become folders, servers Remote Desktop connections with their name, address, port,
  user, domain and password, also when a group or server takes them from the one above it or
  from a profile. RDCMan's passwords are encrypted by Windows for the user who saved them: they
  come along on that computer, for that Windows user; otherwise the connections come without
  them, and the count is shown.
- **"No VPN" for a folder inside another**, as in Orkestro X 0.54. A folder inside another offers
  "As the folder above (its VPN)", "No VPN" and the VPNs: with "No VPN" the connections in it and
  in its folders go without VPN, whatever the folders above have. A folder at the top is as
  before. In the file it is the folder's "vpnMode": "none" (as for connections); .orkestro-share
  files carry it too.
- **The window no longer looks inactive while a Remote Desktop session has the keyboard.** The
  session needs the keyboard (Ctrl+V and the other keys go to the server), and Windows drew
  Orkestro as a window in the background: its title bar buttons and the Mica material stay
  active now, until another program takes the keyboard.

## 0.30

- **Names in the list are no longer cut at the bottom** (g, p, q, y) at rows under 28 px, and
  their letters stand in the middle of the row. The font's line keeps its spare room above the
  letters, so the letters stood 2 px low and the highlight border cut their tails: now the middle
  of the capitals is the middle of the row (0.29 removed only Windows' own padding).

## 0.29

- **Names in the list are no longer cut at the bottom** (g, p, q, y) with a row height under 28 px,
  and the text stands in the middle of its row. Windows' own padding inside a row (3 px above,
  5 px below) was still there and pushed the text down.

## 0.28

- **Opening an SSH, SFTP or FTP tab no longer crashes the program** (0.27). Their icons were given
  to the tab as drawings, and a tab makes its icon more than once: Windows refused the second one.
  Orkestro's own icons are now a font, as Windows' own icons are, which can be shown anywhere as
  often as needed.
- **The SSH, FTP, SFTP and "Collapse all folders" icons are as large as Windows' own** (they were
  smaller than the icons next to them).

## 0.27

- **The file list sorts by any column**, as in Orkestro Classic: a click on a column's name
  sorts by it, another click the other way round (▲ ▼). Folders stay first.
- **One icon for each kind of connection, everywhere** (the list, tabs, menus, the connection
  window, settings): FTP a disk, SFTP the disk with a lock (an FTP/SFTP connection with the SFTP
  protocol, and an SSH connection's Open SFTP), SSH a terminal window with ">_" (no longer Windows'
  console with "C:\"). They are drawn here, in the thin lines of Windows' own icons.
- **"Collapse all folders" is a folder with a minus**, as in Orkestro Classic.
- **The toolbar out of the box, as in Orkestro Classic**: Settings, Collapse all folders, Edit,
  Copy username, Copy password. Set once for everyone by this update; your own choice after it stays.

## 0.26

- **Settings → FTP/SFTP**, as in Orkestro Classic:
  - where downloads go: the Downloads folder, another folder, or asked every time;
  - an upload whose name is taken: replace, ask (out of the box) or skip;
  - a double-click on a file: open in its program (out of the box), edit text and download the
    rest, always edit, or always download; the program for "Edit" (Notepad out of the box);
  - hidden files (shown out of the box, as you chose in Orkestro Classic) and transfers at the
    same time, 1 to 4 (4 out of the box);
  - the protocol of new FTP/SFTP connections; the FTPS certificate check (it was in SSH).
- **Open SFTP** in an SSH connection's right-click menu: the same server's files in a tab, with no
  FTP connection of its own.

## 0.25

- **FTP and SFTP connections open.** A file tab, as in Orkestro Classic: the server's folders
  with back, forward, up, refresh and the path; a new folder, upload and hidden files; the list
  with name, size, date, permissions and owner; the transfers at the bottom.
  - SFTP (over SSH), FTPS with explicit or implicit TLS, and plain FTP. An empty username signs
    in to FTP anonymously; a missing password is asked for.
  - Double-click: a folder opens, a file opens in its program. Edit opens a file in Notepad and
    sends it back on every save.
  - Right-click: Edit, Open, Download (into Downloads; a finished download shows in Explorer on a
    click), Rename, Permissions, Copy path, Open in terminal (SFTP: an SSH tab in that folder),
    Delete.
  - Files and folders dropped from Explorer are uploaded; dragged to Explorer, they are
    downloaded there.
  - Its VPN comes up first, as for the other connections. SFTP checks the server's key like SSH;
    FTPS can check the certificate (Settings, off out of the box, as in Orkestro Classic).
  - New connections: Add → FTP/SFTP connection, with the protocol, the start folder and the
    security check in the connection's settings.
- **The selected row is easier to see**: a pale accent fill with an accent border, no bar at the
  left. In the connection list, the search results and the file list.

## 0.24

- **Closing the shown Remote Desktop tab no longer flickers.** The closed session's window stayed on
  the screen until the session ended and was drawn once more while ending; over the tab shown
  instead (usually the last tab: the newest window lies over the others) that showed as a flicker,
  now and then. Now the window leaves the screen first, then the session ends.
- **No "Session ended" flash when the server sends the connection on.** A server of a farm (with a
  connection broker) may hand the connection to another server while connecting: the client
  reports a disconnect and is connected a moment later by itself. The end is now shown only if
  nothing comes within a second.
- **Terminal text no longer flickers when you come back to an SSH tab after a while.** A hidden
  terminal tab was hidden for good, and after half a minute or so its picture was dropped and drawn
  again when shown. Hidden terminals are now kept drawn, out of sight.

## 0.23

- **Updating no longer asks where to install.** An update goes into the folder of the installed
  copy, without the "folder already exists" question, and skips the desktop icon and "Ready to
  install" pages. The first installation is as before.
- **Remote Desktop sign-in: username, password, then domain.**
- **Tab bar colours.** "As in Windows" first, "Grey" (as before 0.21) second, "White" third; the
  other colours are calmer.
- **Classic menus** (Settings → Appearance, on out of the box): the ☰ menu and the right-click
  menu of the list are those of Orkestro Classic, with its items, names and keys, without icons.
  Off: the menus as before, with icons. Menus are always compact now; that switch is gone.
  - Keys while the list has the keyboard: Ctrl+O edits, Ctrl+D duplicates a connection, F2
    renames. Ctrl+, opens the settings.
  - "Import…" takes both Orkestro files and Remote Desktop Manager files.
- **Settings → Appearance, simpler.** Letter spacing, text contrast and labels under the toolbar
  icons are gone; row heights are 22, 24 and 28 (a list set to 32 or 36 takes 28).
- **Toolbar buttons.** The list shows only the buttons on the toolbar; unticking one takes it off
  the toolbar and into "Add a button", from where it comes back.
- **Connected servers stand out in the list**, as in Orkestro Classic: the name in bold, the icon
  green with a pale green inside. A server counts as connected from its VPN and sign-in steps on,
  until its session ends or fails.
- **The list follows the tabs**, as in Orkestro Classic: choosing a tab selects its server, opens
  the folders above it (they stay open) and scrolls to it; clicking the shown tab again does the
  same. Not while a name is being typed. A click on a connected server in the list shows its tab.

## 0.22

As in Orkestro X 0.48–0.51.

- **A VPN that cannot come up is not dialled over and over.** VPNs come up one at a time; before,
  every attempt stayed in that line and dialled, whatever happened meanwhile.
  - No network: the VPN is not dialled. The tab says "No network connection" at once. (A network
    whose way to the internet is down still counts as a network: then the dial runs.)
  - A cancelled attempt stops: closing the tab or pressing Reconnect takes its attempt out of the
    line; one that is dialling stops at once.
  - Tabs of one VPN share one dial: tabs waiting for a VPN that does not come up get its error
    together, instead of dialling one after another.
  - The wait ends when Windows gives the dialling up, and when Windows' sign-in window (a VPN
    without a saved password) is closed without connecting. Before, the program waited up to a
    minute or two, and the other tabs' VPNs waited with it.
- **A connection without a saved username or password first checks that the address answers.**
  Before, the window asking for them came first, even before the VPN, and only after typing did
  the tab say that the server does not answer or the name is not found. Now the VPN comes up, the
  address is checked, and only then are they asked for; a server that is not there fails at once.
  With the username and password saved nothing changes. For RDP and SSH.
- **Turning the master password off asks for it.** Before, a question was enough, so anyone at the
  unlocked computer could put the key back on the disk. A wrong password changes nothing.
- **Connection settings: ↺ next to a field with its own value.** A click puts the field back to
  "Default (…)" (the VPN: "As the folder's (…)"). Fields that follow the default show it in grey.
  Those fields are 22 narrower to make room for the arrow.

## 0.21

- Colours as in Windows by default: the tab bar is Windows' own window material (Mica, as in File
  Explorer and Notepad: tinted by the desktop picture, grey while the window is not active), the
  sidebar, the selected tab and the sessions' area a light layer over it. Settings → Appearance:
  "As in Windows" (was "Standard") for the tab bar, and a new first choice for the sidebar. Without
  Mica (Windows 10) the grey tab bar and white sidebar as before.
- The tab strip is as high as Windows' window buttons: 32 (tabs 30 with 2 above them), as in File
  Explorer (30) and Notepad (29). Version 0.19 had made it higher (44) by a wrong measurement.
- The tab strip keeps its height without tabs: no line across the top of the window, and the
  whole empty strip moves the window (it moved only by that line).
- The sessions' area has a square corner (it was rounded until a Remote Desktop picture covered it).
- The first tab no longer shows grey with a white corner for a moment: the Remote Desktop control is
  made once the tab is drawn. The log says how long making it took.
- Tabs: a tab dropped after the last tab goes to the end (the empty part of the strip moves the
  window, and Windows took nothing dropped there; while a tab is dragged it does not). The dragged
  tab is the one pressed (WinUI named the first tab, whatever tab was dragged). No flash of another
  session when a dragged tab is dropped.
- Reconnect over a working session shows the "connecting" page instead of an empty white window.
- No "window has already been closed" error in the log when Orkestro closes.

## 0.20

- Fix: Orkestro 0.19 closed when a Remote Desktop tab was closed. The session was ended inside
  the moment WinUI draws a frame; it is ended right after the frame now. The log notes a closed
  tab and the end of its session.
- The first tab is 3 closer to the sidebar (4 stay for the rounded foot of a selected tab).

## 0.19

- Remote Desktop: the screen's scale goes to the server together with the connection, as Remote
  Desktop Connection does. It used to be sent after signing in, three times in the first seconds,
  and each time the server built its picture again — a likely cause of the picture arriving in
  black and white blocks for a couple of seconds. A session that connects behind another tab has
  its window from the start (off the screen) instead of a hidden one drawn from nothing when its
  tab is first selected. The log notes the window's and the desktop's size.
- VPN: closing Orkestro disconnects the VPNs its sessions used (the disconnect was started in the
  background and ended with the program). After the last tab the disconnect is checked: asked
  again while the VPN is still there, and looked at once more three seconds later. The log says
  how many tabs hold a VPN, and when a connection has none.
- No blink when the selected tab is closed, or when another tab takes the place of a Remote
  Desktop session: what comes instead is drawn first, the session's own window or terminal goes a
  few frames later. An SSH tab shows its terminal once it is ready (no white frame before it).
- The connection list is brought up to date in place: a setting of Settings → Appearance, a
  rename, a move or a new connection no longer makes every row again (the whole list blinked).
- Tabs are as high as in File Explorer: 40 with 4 above them (32 with 8 before).
- Tab dragging: the part of the tab strip that moves the window is told to Windows again whenever
  it moved (WinUI does it only when its size changes), and the log notes every press on a tab.

## 0.18

- VPN fix: the connected VPNs are seen now (Windows refused the structure the list was asked
  with, error 632, so none ever counted as connected): the VPN shows on the tab bar, is
  disconnected after its last session and when Orkestro closes, and another company's VPN is
  disconnected first (with a question, if Settings → VPN says so).
- Remote Desktop windows are no longer hidden and shown again (a window shown again is drawn
  empty for a moment — that flickered when a tab was closed, a dialog or the connection window
  closed, and in the settings). They stay shown and only leave the screen, so they come back at
  once with their picture. Only the selected session is on the screen: a new tab shows its
  "connecting" status at once, and "Session ended — Reconnect" is no longer under another session.
- Changing a setting no longer makes the connection list and the toolbar again unless their own
  settings changed.
- Tabs: dragging moves the other tabs apart again, and a tab dropped on the strip after the last
  tab goes to the end. The log notes each drag.
- Menus in the order of Orkestro Classic. Right-click on a connection: Properties, Connect, Copy
  user name / password, Rename, Duplicate, Delete; on a folder: Properties, Add, Rename, Import,
  Export, Delete. ☰: Add, import and export, Close tab, Edit, View (hide the sidebar,
  Ctrl+Shift+S; terminal text size), Tools, Help, Settings, Check for updates, Exit. Rename (F2)
  is typed right in the list.

## 0.17

- Fix: the dark theme of the settings and the connection window (the cards and hints took the
  colours of Windows' theme, not of the theme chosen in Orkestro).
- Settings → General as in Orkestro Classic: language, theme, and Updates — check at start
  (on/off) and Check now.
- Settings → Appearance grouped as in Orkestro Classic: Colours, Connection list, Text, Icons,
  Tabs, Toolbar. New: Accent colour (as in Windows, eight colours or a custom one; after a
  restart), a colour for icons in one colour, and a custom colour for icons by type.
  "Compact view" is now "Compact menus".
- A setting's hint runs under the whole row (name and box), as in Orkestro Classic.
- VPN, as in Orkestro Classic for Windows, with the VPN connections of Windows (Settings →
  Network → VPN): a folder chooses its VPN (its window), a connection follows its folder, goes
  without VPN or chooses another (VPN tab). Before a session connects, its VPN comes up with the
  sign-in Windows keeps (else Windows' own window asks for it) and Orkestro waits until the route
  to the server goes through it. Settings → VPN: disconnect after the last session, disconnect when
  Orkestro closes, show on the tab bar, disconnect another company's VPN, ask before switching.
  The connected VPNs show at the right of the tab bar; a click disconnects.

## 0.16

- Settings and connection window look as in Orkestro Classic: text 14 px, rows 40 px, a grey hint
  under a setting's name, every list and box at the right of one width (settings 250 px, connection
  window 310 px), text boxes with the even border of the lists (no dark line under them), copy and
  show buttons inside the box, cards with 8 px corners, the chosen tab without a frame, and "On" /
  "Off" before a switch. Shorter names: "NLA (Network Level Authentication)", "Connect to the console (/admin)".
  Compact view now makes the menus smaller only.
- Remote Desktop performance settings: Settings → RDP → Performance (font smoothing on; desktop
  composition, visual styles, desktop background, menu animations and window contents while
  dragging off), and a connection's own choice on the Display tab of its window.

## 0.15

- The picture shown in place of a Remote Desktop session (under the settings, the connection
  window and dialogs) is taken from the session's window itself: a menu closing over it, or a
  tooltip, is no longer in it.
- Settings and connection window in Orkestro Classic's sizes: settings 780×650 (sections column
  190 px, sections 34 px high), connection window 600×540, the same in the compact view (it makes
  the rows lower only). A folder's window stays small, 480×240: it has the name only.
- Rows with an on/off switch are as high as rows with a list (Windows' switch kept 10 px free
  above and below it).

## 0.14

- Fix: right-click menus (on the connection list and on tabs) no longer go under a Remote
  Desktop session. Since 0.10 the selected session's window was lifted to the very top, above the
  program's menus; now the other sessions' windows are put right under it instead, and switching
  between sessions still doesn't blink.
- Connection list: row height 22 px is back (22, 24, 28, 32, 36); out of the box the list looks
  as in Orkestro Classic — text 13 px, rows 22 px (was 14 px and 24 px). Sizes chosen in
  Settings → Appearance stay as they are.

## 0.13

- The settings and the connection window are drawn inside the main window now, in the middle over
  a darkened window, with the same look (icon, tabs, cards, Cancel and Save). Meanwhile a Remote
  Desktop session shows its picture, as under a dialog. Separate windows of 0.11–0.12 fought with
  the sessions' windows over which one is on top: the connection window disappeared and the
  program seemed to hang. That way of showing them is gone.
- Esc closes them; Enter saves the connection window.

## 0.12

- Fix: the connection window (Edit in the right-click menu) no longer disappears behind the main
  window or a session, and the program no longer locks up after it — the main window is usable
  again however the connection window is closed (Cancel, Save, Esc or its close button).
- The settings and connection windows open after the menu they were chosen in has closed; while
  the connection window is open it comes back to the front if the main window is clicked.
- Settings → Appearance → Connection list → "Lock dragging in the list": when on, servers and
  folders cannot be moved with the mouse by accident. Off out of the box.

## 0.11

- Settings open in a window of their own (as in Orkestro Classic), above the sessions: a Remote
  Desktop session stays visible and working under it, and changes of Appearance show at once.
  The settings of a group are rows of one card divided by thin lines; "Done" closes the window.
- The connection window is a window of its own too: the connection's icon, name and kind at the
  top, its settings on tabs — General, Sign-in and Display for Remote Desktop, General, Sign-in and
  Terminal for SSH — with Cancel and Save at the bottom. The password can be shown and copied, the
  user name copied; "Forget" removes the saved password on Save. A folder gets a small window
  with its name only.
- Both windows open in the middle of the main window and keep the size they were left at.
  Compact view makes their rows lower and puts the hints into the tooltip of an ⓘ.

## 0.10

- Connection list: the row height of Settings → Appearance now works (24, 28, 32 or 36 px);
  out of the box the list is compact, 24 px.
- Remote Desktop: switching between session tabs no longer blinks — the other sessions' windows
  stay behind the selected one instead of being hidden and drawn again.
- Remote Desktop: "Send Ctrl+Alt+Del" works — the keys go straight into the session.
- Connection window: everything below the password is under "Advanced settings" (closed when the
  window opens; the link says how many of them are changed).
- Settings → Appearance → Compact view (on out of the box): smaller menus, lower settings cards
  with hints in a tooltip, and a connection window with the names at the left of the boxes.

## 0.9

- Dialogs (Edit, settings…) open in front of a Remote Desktop session again, and switching between
  session tabs no longer blinks.
- Right-click on any tab: Reconnect, Close tab, Close other tabs; on Remote Desktop tabs also
  Send Ctrl+Alt+Del.
- SSH: a thin scrollbar that shows only when the mouse is over the terminal.
- Tabs appear at once and can be dragged to a new place.
- New settings section "Appearance" (the settings of Orkestro Classic that fit a Windows app):
  theme, sidebar and tab bar colours (or a custom colour), tab bar across the full width; text
  size, weight, letter spacing, contrast, row height, icon size and icon colours of the
  connection list; tab width, company (folder) shown small on tabs, its length and brackets;
  toolbar size, labels and buttons (choose them and drag to change their order). Theme,
  connection order and tab width moved here from "General". Out of the box everything looks as
  before.

## 0.8

Back to the look of 0.3 (WinUI, Windows' own controls), with every Remote Desktop and SSH fix made
since then.

- The interface is again the one of 0.3: the tree, tabs and menus of WinUI, settings in a tab with
  their sections on the left, the connection editor of 0.3. The web interface of 0.6–0.7 is gone.
- Remote Desktop: the picture is Windows' client window kept over the tab (0.4); it follows the
  window and hides when the window is minimized.
- Remote Desktop: the scale is sent to the server after signing in, and again a little later, so
  it no longer stays at 100 %.
- Remote Desktop: a dialog or another tab over a session shows its last picture, not an empty
  area; switching tabs doesn't blink.
- Remote Desktop: the performance settings (desktop background, visual styles, font smoothing…)
  are applied. Right-click on a Remote Desktop tab → Send Ctrl+Alt+Del.
- SSH: the terminal takes the keyboard at once (0.4).
- ☰ menu: import from Remote Desktop Manager (.rdm, passwords included), export for it, and
  "Check for updates". At start Orkestro looks for a newer version and offers it once.

## 0.7

More like a Windows program, fewer signs of a web page.

- Right-click menus are Windows' own menus (as the ☰ menu).
- Windows 11's Mica background shows through the sidebar and the tab bar (unless a colour is
  chosen for them in Settings → Appearance).
- Settings open in a window of their own.
- Windows 11 controls: the toggle switch with On / Off, corners of 4 px (8 px for dialogs), a line
  under text fields, thin scroll bars that widen under the pointer, Windows-style tooltips.
- The window appears once it has drawn itself: no empty window at start.
- Remote Desktop: the scale is sent to the server every time (it often stayed at 100 %); dialogs
  over a session show its last picture instead of an empty area; switching between sessions no
  longer blinks.
- "Password copied" shows at once (it showed a minute later). The Notifications section is gone:
  its settings were about Orkestro Classic's own RDP file copying; Windows' client copies files
  itself, with Explorer's progress window.
- The sidebar's resize handle lies inside the sidebar (half of it was under the Remote Desktop
  picture).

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
