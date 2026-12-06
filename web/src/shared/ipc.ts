// Contract between main and renderer. The renderer only sees this API (via preload), no Node.

import type { FilesProto, RemoteEntry } from './files'
import type { TreeNode, Settings } from './model'

export interface VaultInfo {
  status: 'locked' | 'unlocked'
  hasMasterPassword: boolean
  path: string
  /** Error while opening (corrupt file, missing key, etc.). */
  error?: string
}

export interface VaultState {
  nodes: TreeNode[]
  settings: Settings
}

export interface AppInfo {
  version: string
  name: string
  repoUrl: string
}

/** Why the last backup attempt failed: no space, no access, or anything else. */
export type BackupError = 'no-space' | 'no-access' | 'other'

export type SaveResult = { ok: true } | { ok: false; error: BackupError; message: string }

export interface BackupStatus {
  enabled: boolean
  /** Time of the newest automatic or manual backup, null if there is none. */
  last: number | null
  error: BackupError | null
}

export interface UpdateInfo {
  ok: boolean
  current: string
  latest?: string
  newer?: boolean
  url?: string
  /** Direct link to the .dmg of the release, when it has one. */
  download?: string
  error?: string
}

export type MenuCommand =
  | 'new-folder'
  | 'new-rdp'
  | 'new-ssh'
  | 'new-ftp'
  | 'settings'
  | 'about'
  | 'check-updates'
  | 'toggle-sidebar'
  | 'toggle-home'
  | 'close-tab'
  | 'find'
  | 'font-bigger'
  | 'font-smaller'
  | 'font-reset'
  | 'delete'
  | 'rename'
  | 'import-rdm'
  | 'export-rdm'
  | 'send-cad'
  | 'export-share'

export interface ImportSummary {
  ok: boolean
  canceled?: boolean
  error?: string
  /** The file was exported from RDM with a password (not supported). */
  protectedFile?: boolean
  folders?: number
  rdp?: number
  ssh?: number
  ftp?: number
  /** Existing connections updated (same name and address in the same folder). */
  updated?: number
  passwordsImported?: number
  passwordsFailed?: number
  skipped?: { name: string; type: string }[]
}

export interface RdmPicked {
  ok: boolean
  canceled?: boolean
  error?: string
  protectedFile?: boolean
  /** An .orkestro-share file: its password is needed (unlockShare). */
  needPassword?: boolean
  wrongPassword?: boolean
  token?: string
  fileName?: string
  /** Folder paths in the file (segments). */
  folders?: string[][]
  rdp?: number
  ssh?: number
  ftp?: number
}

export interface ExportSummary {
  ok: boolean
  canceled?: boolean
  error?: string
  path?: string
  passwordsWritten?: number
}

export type BackupKind = 'auto' | 'manual' | 'update' | 'restore'

/**
 * Whether a backup can be opened here: 'key' — with this computer's key, 'master' — with that
 * backup's master password, 'otherKey' — made with another key (another computer, a reinstall, or
 * before the master password was turned on), 'damaged' — not a readable Orkestro file.
 */
export type BackupAccess = 'key' | 'master' | 'otherKey' | 'damaged'

export interface BackupInfo {
  name: string
  kind: BackupKind
  /** App version for 'update' backups. */
  version?: string
  /** ms since epoch. */
  time: number
  size: number
  access: BackupAccess
}

/** What a server identity question is about: RDP and FTPS certificates, SSH (and SFTP) keys. */
export type TrustService = 'rdp' | 'ftps' | 'ssh'

/** A server's certificate or key is new or changed: the session's tab asks the user. */
export interface TrustRequest {
  sessionId: string
  service: TrustService
  state: 'new' | 'changed'
  host: string
  port: number
  fingerprint: string
  /** The remembered one, when it changed. */
  oldFingerprint?: string
  keyType?: string
  subject?: string
  issuer?: string
  /** ISO date the certificate expires. */
  validTo?: string
  /** The certificate is for another name than the address. */
  mismatch?: boolean
}

export interface OrkestroApi {
  app: {
    info(): Promise<AppInfo>
    accentColor(): Promise<string>
    openExternal(url: string): Promise<void>
    showVaultInFinder(): Promise<void>
    /** Put plain text on the system clipboard. */
    copyText(text: string): Promise<void>
    onMenu(cb: (cmd: MenuCommand) => void): () => void
    onAccentChange(cb: (color: string) => void): () => void
    /** The window entered or left full screen (the traffic lights are hidden there). */
    onFullScreen(cb: (full: boolean) => void): () => void
    /** Choose an application (for Edit in the file tab); null if cancelled. */
    pickApp(): Promise<string | null>
    /** Choose a folder (download folder setting); null if cancelled. */
    pickFolder(): Promise<string | null>
    /** Focus is on an ordinary control: ⌘ shortcuts go to the app's menu (not to a session). */
    keysToMenu(): void
    /** Windows: open the app menu (the ☰ button) at this point of the window. */
    popupMenu(x: number, y: number): void
    /** Windows: a dialog opened (true) or the last one closed (false). */
    dialogShown(open: boolean): void
    /** Windows: the tab bar's colour (#rrggbb), or null for the standard one. */
    tabBarColor(color: string | null): void
  }
  vault: {
    open(): Promise<VaultInfo>
    unlock(password: string): Promise<{ ok: boolean; error?: string }>
    state(): Promise<VaultState>
    /** Saved, or why not (disk full, no access…) — the UI tells the user. */
    saveNodes(nodes: TreeNode[]): Promise<SaveResult>
    saveSettings(settings: Settings): Promise<SaveResult>
    /** Encrypt a password in main; the renderer only keeps the encrypted form. */
    encrypt(plaintext: string): Promise<import('./model').Secret>
    /** Decrypt a connection's password in main and put it on the clipboard (never reaches the UI). */
    /** Copy a connection's password; `sessionId` = the RDP tab that may receive it. */
    copyPassword(nodeId: string, sessionId?: string): Promise<{ ok: boolean; error?: string }>
    /** Decrypt a stored password to show it in the properties dialog (eye icon). */
    reveal(secret: import('./model').Secret): Promise<string | null>
    enableMasterPassword(password: string): Promise<void>
    disableMasterPassword(): Promise<void>
    /** The current password is checked first (WrongPasswordError). */
    changeMasterPassword(current: string, password: string): Promise<void>
    /** Windows app: the file was read again (another program changed it); take its state again. */
    onReloaded(cb: () => void): () => void
  }
  updates: {
    check(): Promise<UpdateInfo>
  }
  trust: {
    /** The remembered certificate (tls) or key (ssh) of a server, for the properties dialog. */
    get(kind: 'tls' | 'ssh', host: string, port: number): Promise<import('./model').TrustEntry | null>
    forget(kind: 'tls' | 'ssh', host: string, port: number): Promise<void>
    /** The user's answer to a question shown in a session's tab. */
    answer(sessionId: string, accept: boolean, remember: boolean): void
    /** A question for a session's tab; request null = it is no longer needed. */
    onAsk(cb: (e: { sessionId: string; request: TrustRequest | null }) => void): () => void
  }
  rdm: {
    /** Choose and read an .rdm file; returns its folders for the import dialog. */
    pick(): Promise<RdmPicked>
    /** Import the picked file into a folder (null = root); checked = file folder paths or null for all. */
    import(token: string, targetParentId: string | null, checked: string[] | null): Promise<ImportSummary>
    /** Export the whole tree (null) or these folders. */
    export(folderIds: string[] | null, defaultName?: string): Promise<ExportSummary>
    /** Decrypt a picked .orkestro-share file. */
    unlockShare(token: string, password: string): Promise<RdmPicked>
    /** Export for another Orkestro, encrypted with a password. */
    exportShare(folderIds: string[] | null, password: string, defaultName?: string): Promise<ExportSummary>
  }
  ssh: {
    /** Open a session. username/password are one-time values if the connection has none. */
    open(req: SshOpenRequest): Promise<{ ok: boolean; error?: string }>
    input(sessionId: string, data: string): void
    resize(sessionId: string, cols: number, rows: number): void
    close(sessionId: string): void
    onData(cb: (e: { sessionId: string; data: string }) => void): () => void
    onStatus(cb: (e: SshStatusEvent) => void): () => void
  }
  files: {
    /** Connect; returns the folder to show first. */
    open(req: FilesOpenRequest): Promise<FilesResult<string>>
    list(sessionId: string, path: string): Promise<FilesResult<RemoteEntry[]>>
    mkdir(sessionId: string, path: string): Promise<FilesResult<void>>
    rename(sessionId: string, from: string, to: string): Promise<FilesResult<void>>
    remove(sessionId: string, items: { path: string; dir: boolean }[]): Promise<FilesResult<void>>
    chmod(sessionId: string, path: string, mode: number): Promise<FilesResult<void>>
    /** Download into the folder from the settings (or one picked now); returns it, '' if the pick was cancelled. */
    download(sessionId: string, items: { path: string; entry: RemoteEntry }[]): Promise<FilesResult<string>>
    /**
     * Upload into a remote folder. Names already there follow the setting (replace / ask / skip);
     * with "ask" and no `decision`, nothing is uploaded and the clashing names come back.
     */
    upload(
      sessionId: string,
      localPaths: string[],
      remoteDir: string,
      decision?: 'replace' | 'skip'
    ): Promise<FilesResult<{ conflicts: string[] }>>
    /** "Upload…": pick local files and folders. */
    pickLocal(): Promise<string[]>
    /** Open in the default app (edit = default text editor, saved changes go back to the server). */
    openFile(sessionId: string, path: string, entry: RemoteEntry, edit: boolean): Promise<FilesResult<void>>
    cancel(sessionId: string, transferId: string): void
    close(sessionId: string): void
    showInFinder(path: string): void
    /** Local path of a file dropped from Finder. */
    pathForFile(file: File): string
    onTransfer(cb: (e: FilesTransferEvent) => void): () => void
    onStatus(cb: (e: SshStatusEvent) => void): () => void
  }
  vpn: {
    /** VPN services from System Settings (modems hidden, full names). */
    list(): Promise<import('./vpn').VpnService[]>
    disconnect(name: string): Promise<void>
    /** Send the connected VPNs to onActive now, even if they haven't changed. */
    refresh(): Promise<void>
    onStep(cb: (e: { sessionId: string; step: import('./vpn').VpnStep | null }) => void): () => void
    /** The VPNs connected now, whoever connected them. */
    onActive(cb: (names: string[]) => void): () => void
  }
  backups: {
    list(): Promise<{ dir: string; items: BackupInfo[] }>
    now(): Promise<void>
    /** Restore a backup by file name (the current file is backed up first). */
    restore(name: string): Promise<{ ok: boolean; error?: string }>
    showInFinder(): Promise<void>
    /** Last regular backup and the error of the last attempt, for the Home status line. */
    status(): Promise<BackupStatus>
    onChanged(cb: () => void): () => void
  }
  rdp: {
    open(req: RdpOpenRequest): Promise<{ ok: boolean; error?: string }>
    mouse(sessionId: string, flags: number, x: number, y: number): void
    key(sessionId: string, flags: number, code: number): void
    unicode(sessionId: string, flags: number, code: number): void
    /** Lock keys as on the Mac (Caps Lock state from the last event). */
    syncLocks(sessionId: string, capsLock: boolean): void
    /** Back / forward mouse buttons: PTR_XFLAGS_* flags. */
    xmouse(sessionId: string, flags: number, x: number, y: number): void
    /** delta in RDP units (120 = one notch; positive = up / right). */
    wheel(sessionId: string, delta: number, horizontal: boolean): void
    /** Ask the server to resize the remote desktop (Display Control); scale factors for High DPI. */
    resize(sessionId: string, width: number, height: number, desktopScale?: number, deviceScale?: number): void
    /** While an RDP view has focus, menu shortcuts (⌘N, ⌘W, ⌘C…) go to the server. */
    focus(sessionId: string, focused: boolean): void
    close(sessionId: string): void
    onFrame(cb: (e: RdpFrameEvent) => void): () => void
    onStatus(cb: (e: RdpStatusEvent) => void): () => void
    onInfo(cb: (e: { sessionId: string; text: string }) => void): () => void
    onCursor(cb: (e: RdpCursorEvent) => void): () => void
    /** Download the large file set copied on the server (small ones download by themselves). */
    filesDownload(sessionId: string): void
    filesDismiss(sessionId: string): void
    onFiles(cb: (e: RdpFileEvent) => void): () => void
    /**
     * Windows app: where the session's picture goes, in device pixels of the page (null = hidden).
     * The picture is Windows' own Remote Desktop window, placed over this part of the page.
     */
    place(sessionId: string, rect: { x: number; y: number; w: number; h: number; dpr: number } | null): void
    /** Windows app: send Ctrl+Alt+Del to the server. */
    sendCad(sessionId: string): void
  }
}

interface RdpFileCounts {
  sessionId: string
  direction: 'download' | 'upload'
  label: string
  done: number
  total: number
}

/** Clipboard file transfer state for the UI (one transfer per session). */
export type RdpFileEvent =
  | { sessionId: string; kind: 'offer'; label: string; files: number; bytes: number }
  | (RdpFileCounts & { kind: 'progress' })
  | (RdpFileCounts & { kind: 'done' })
  | { sessionId: string; kind: 'error'; message: string }
  | { sessionId: string; kind: 'clear' }

export interface RdpOpenRequest {
  sessionId: string
  nodeId: string
  width: number
  height: number
  username?: string
  /** Windows scale for the opening size (see remoteGeometry). */
  desktopScale?: number
  deviceScale?: number
  /** Domain typed in the connect prompt (else the saved one). */
  domain?: string
  password?: string
}

export interface RdpStatusEvent {
  sessionId: string
  status: 'connecting' | 'ready' | 'closed' | 'error'
  message?: string
  /** Ended because this VPN went down (the tab says so, with Reconnect). */
  vpn?: string
}

export type RdpCursorEvent =
  | { sessionId: string; kind: 'cursor-new'; id: number; w: number; h: number; hotX: number; hotY: number; rgba: Uint8Array }
  | { sessionId: string; kind: 'cursor-set'; id: number }
  | { sessionId: string; kind: 'cursor-hide' }
  | { sessionId: string; kind: 'cursor-default' }

export type RdpFrameEvent =
  | { sessionId: string; kind: 'size'; w: number; h: number }
  | { sessionId: string; kind: 'frame'; tiles: { x: number; y: number; w: number; h: number; data: Uint8Array }[] }

export interface SshOpenRequest {
  sessionId: string
  nodeId: string
  cols: number
  rows: number
  username?: string
  password?: string
  /** Folder to cd into once the shell is up ("Open in Terminal" from the file tab). */
  cwd?: string
}

/** File tab (SFTP on an SSH connection, or an FTP connection). */
export interface FilesOpenRequest {
  sessionId: string
  nodeId: string
  proto: FilesProto
  username?: string
  password?: string
}

export type FilesResult<T> = { ok: true; value: T } | { ok: false; error: string }

/** One row in the transfers panel: a file or a whole folder. */
export interface FilesTransferEvent {
  sessionId: string
  id: string
  dir: 'up' | 'down'
  name: string
  /** Remote folder (uploads) or local folder (downloads). */
  target: string
  done: number
  total: number
  state: 'queued' | 'running' | 'done' | 'error' | 'canceled'
  error?: string
  startedAt?: number
  /** Download to open in an app, or upload of a file edited locally. */
  purpose?: 'open' | 'edit'
  /** Downloads: the local file or folder (for "Show in Finder"). */
  local?: string
}

export interface SshStatusEvent {
  sessionId: string
  status: 'connecting' | 'ready' | 'closed' | 'error'
  message?: string
  /** Ended because this VPN went down (the tab says so, with Reconnect). */
  vpn?: string
}

export const IPC = {
  appInfo: 'app:info',
  accent: 'app:accent',
  openExternal: 'app:open-external',
  showVault: 'app:show-vault',
  copyText: 'app:copy-text',
  keysToMenu: 'app:keys-to-menu',
  popupMenu: 'app:popup-menu',
  dialogShown: 'app:dialog-shown',
  tabBarColor: 'app:tab-bar-color',
  vaultCopyPassword: 'vault:copy-password',
  vaultReveal: 'vault:reveal',
  menu: 'app:menu',
  accentChanged: 'app:accent-changed',
  fullScreen: 'app:full-screen',
  vaultOpen: 'vault:open',
  vaultUnlock: 'vault:unlock',
  vaultState: 'vault:state',
  vaultSaveNodes: 'vault:save-nodes',
  vaultSaveSettings: 'vault:save-settings',
  vaultEncrypt: 'vault:encrypt',
  vaultEnableMaster: 'vault:enable-master',
  vaultDisableMaster: 'vault:disable-master',
  vaultChangeMaster: 'vault:change-master',
  updatesCheck: 'updates:check',
  rdmPick: 'rdm:pick',
  rdmUnlockShare: 'rdm:unlock-share',
  rdmExportShare: 'rdm:export-share',
  rdmImport: 'rdm:import',
  rdmExport: 'rdm:export',
  sshOpen: 'ssh:open',
  sshInput: 'ssh:input',
  sshResize: 'ssh:resize',
  sshClose: 'ssh:close',
  sshData: 'ssh:data',
  sshStatus: 'ssh:status',
  filesOpen: 'files:open',
  filesList: 'files:list',
  filesMkdir: 'files:mkdir',
  filesRename: 'files:rename',
  filesRemove: 'files:remove',
  filesChmod: 'files:chmod',
  filesDownload: 'files:download',
  filesUpload: 'files:upload',
  filesPickLocal: 'files:pick-local',
  appPickApp: 'app:pick-app',
  appPickFolder: 'app:pick-folder',
  filesOpenFile: 'files:open-file',
  filesCancel: 'files:cancel',
  filesClose: 'files:close',
  filesShow: 'files:show',
  filesTransfer: 'files:transfer',
  filesStatus: 'files:status',
  backupsList: 'backups:list',
  backupsNow: 'backups:now',
  backupsRestore: 'backups:restore',
  backupsShow: 'backups:show',
  backupsStatus: 'backups:status',
  backupsChanged: 'backups:changed',
  rdpOpen: 'rdp:open',
  rdpMouse: 'rdp:mouse',
  rdpKey: 'rdp:key',
  rdpUnicode: 'rdp:unicode',
  rdpSyncLocks: 'rdp:sync-locks',
  rdpXmouse: 'rdp:xmouse',
  rdpWheel: 'rdp:wheel',
  rdpClose: 'rdp:close',
  rdpFrame: 'rdp:frame',
  rdpStatus: 'rdp:status',
  rdpResize: 'rdp:resize',
  rdpFocus: 'rdp:focus',
  rdpInfo: 'rdp:info',
  rdpCursor: 'rdp:cursor',
  rdpFilesDownload: 'rdp:files-download',
  rdpFilesDismiss: 'rdp:files-dismiss',
  rdpFiles: 'rdp:files',
  vpnList: 'vpn:list',
  vpnDisconnect: 'vpn:disconnect',
  vpnRefresh: 'vpn:refresh',
  vpnStep: 'vpn:step',
  vpnActive: 'vpn:active',
  trustGet: 'trust:get',
  trustForget: 'trust:forget',
  trustAnswer: 'trust:answer',
  trustAsk: 'trust:ask'
} as const

export const REPO_OWNER = 'cfteamoo'
export const REPO_NAME = 'orkestro'
export const REPO_URL = `https://github.com/${REPO_OWNER}/${REPO_NAME}`
