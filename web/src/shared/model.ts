// Orkestro data model, shared by main and renderer.
// Stored in ~/Documents/Orkestro/Connections.orkestro (JSON).

import type { SidebarColor, TabBarColor } from './theme'
import type { Lang } from './i18n'
import type { TabCompanyMode, TabCompanyWidth } from './tabCompany'

export type NodeKind = 'folder' | 'rdp' | 'ssh' | 'ftp'

/** Inheritable setting value: 'default' takes it from the parent (folder → global). */
export type Inherited<T> = T | 'default'

export interface BaseNode {
  id: string
  kind: NodeKind
  name: string
  parentId: string | null
  /** Position among siblings in manual sort order. */
  order: number
}

export interface FolderNode extends BaseNode {
  kind: 'folder'
  collapsed?: boolean
  /** RDP graphics mode for connections below; 'default' inherits from the parent folder / global. */
  gfx?: GfxMode | 'default'
  /** VPN service (name from System Settings) that connections below bring up first. */
  vpn?: string
}

/** RDP graphics mode: auto = GFX + H.264, noh264 = GFX + RemoteFX, classic = no GFX pipeline. */
export type GfxMode = 'auto' | 'noh264' | 'classic'
export const GFX_MODES: GfxMode[] = ['auto', 'noh264', 'classic']

/** RDP performance flags (Default / On / Off per connection). */
export type PerfKey = 'font' | 'comp' | 'themes' | 'wallpaper' | 'menuanim' | 'fulldrag'
export const PERF_KEYS: PerfKey[] = ['font', 'comp', 'themes', 'wallpaper', 'menuanim', 'fulldrag']

/** Mac modifier keys and what they become on the remote side. */
export type ModKey = 'shift' | 'ctrl' | 'alt' | 'cmd'
export type ModTarget = 'shift' | 'ctrl' | 'alt' | 'win' | 'none'
export const MOD_KEYS: ModKey[] = ['shift', 'ctrl', 'alt', 'cmd']

/** How a connection picks its VPN: follow the folder, none, or its own service. */
export type VpnMode = 'folder' | 'none' | 'custom'

export type ScrollSpeed = 'slow' | 'normal' | 'fast'

/** Windows display scale used in High DPI mode, %. */
/** RDP desktop size: follow the window, or a fixed resolution (fitted into the window). */
export type RdpResolution = 'window' | '1280x720' | '1366x768' | '1600x900' | '1920x1080' | '2560x1440'
export const RDP_RESOLUTIONS: RdpResolution[] = ['window', '1280x720', '1366x768', '1600x900', '1920x1080', '2560x1440']
export type RdpColorDepth = 32 | 24 | 16 | 15
export type RdpSound = 'local' | 'remote' | 'off'
/** Keyboard input: keys (scancodes, the server's layout) or characters (the Mac layout, as Unicode). */
export type RdpInputMode = 'keys' | 'chars'
/** Picture scale steps offered per connection (the global setting is a 50–200 slider). */
export const RDP_ZOOMS = [50, 75, 90, 100, 110, 125, 150, 175, 200]

/** Encrypted field. Passwords are always stored like this in the file. */
export interface Secret {
  /** base64 ciphertext (AES-256-GCM). */
  ct: string
  /** base64 nonce (12 bytes). */
  iv: string
  /** base64 auth tag (16 bytes). */
  tag: string
}

export interface RdpNode extends BaseNode {
  kind: 'rdp'
  host: string
  port: number
  username: string
  domain: string
  password: Secret | null
  gfx?: GfxMode | 'default'
  /** Per-connection performance flag overrides; missing = global default. */
  perf?: Partial<Record<PerfKey, 'on' | 'off'>>
  /** Per-connection modifier overrides; missing = global default. */
  mods?: Partial<Record<ModKey, ModTarget>>
  vpnMode?: VpnMode
  vpn?: string
  /** High DPI (Retina) override; missing = global. */
  highDpi?: 'on' | 'off'
  /** Picture scale override, % (50–200); missing = global. */
  zoom?: number
  resolution?: RdpResolution
  colorDepth?: RdpColorDepth
  clipboard?: 'on' | 'off'
  sound?: RdpSound
  nla?: 'on' | 'off'
  /** Console (admin) session, like mstsc /admin. */
  console?: boolean
  /** Keyboard input override; missing = global. */
  input?: RdpInputMode
  /** Server certificate check override; missing = global. */
  certCheck?: 'on' | 'off'
  /** Fields from an imported .rdm that Orkestro doesn't manage yet — written back on export. */
  foreign?: Record<string, unknown>
}

export type TermTheme = 'app' | 'dark' | 'light'

export interface SshNode extends BaseNode {
  kind: 'ssh'
  host: string
  port: number
  username: string
  password: Secret | null
  /** Terminal colors for this connection; 'default' = as in the app settings. */
  termTheme?: TermTheme | 'default'
  /** Server key check override; missing = global. */
  hostKeyCheck?: 'on' | 'off'
  vpnMode?: VpnMode
  vpn?: string
  foreign?: Record<string, unknown>
}

/**
 * Protocol of a file connection (kind 'ftp', shown as "FTP/SFTP"): SFTP (servers with file access
 * over SSH only), FTPS with explicit TLS (port 21), implicit TLS (port 990), or plain FTP.
 * Stored in `encryption` for compatibility with 1.15.
 */
export type FtpEncryption = 'sftp' | 'explicit' | 'implicit' | 'none'
export const FTP_ENCRYPTIONS: FtpEncryption[] = ['sftp', 'explicit', 'implicit', 'none']
export const FTP_PORT = 21
export const FTPS_IMPLICIT_PORT = 990
export const SFTP_PORT = 22

/** Standard port of a file-connection protocol. */
export function ftpPort(p: FtpEncryption): number {
  return p === 'sftp' ? SFTP_PORT : p === 'implicit' ? FTPS_IMPLICIT_PORT : FTP_PORT
}

export type FilesDownloadMode = 'downloads' | 'ask' | 'custom'
export type FilesConflict = 'replace' | 'ask' | 'skip'
export type FilesDoubleClick = 'auto' | 'edit' | 'download'

export interface FtpNode extends BaseNode {
  kind: 'ftp'
  host: string
  port: number
  username: string
  password: Secret | null
  encryption: FtpEncryption
  /** Folder opened first; empty = the server's default. */
  startDir?: string
  /** FTPS certificate check override; missing = global. */
  certCheck?: 'on' | 'off'
  /** SFTP: server key check override; missing = global (the SSH setting). */
  hostKeyCheck?: 'on' | 'off'
  vpnMode?: VpnMode
  vpn?: string
  foreign?: Record<string, unknown>
}

export type ConnectionNode = RdpNode | SshNode | FtpNode

/** A server whose certificate (TLS: RDP, FTPS) or key (SSH, SFTP) the user accepted for good. */
export interface TrustEntry {
  kind: 'tls' | 'ssh'
  host: string
  port: number
  /** TLS: SHA-256 of the certificate, AA:BB:…; SSH: SHA256:base64, as OpenSSH shows it. */
  fingerprint: string
  /** SSH key type (ssh-ed25519 …). */
  keyType?: string
  subject?: string
  issuer?: string
  /** ISO date the certificate expires. */
  validTo?: string
  /** ISO date it was accepted. */
  savedAt: string
}
export type TreeNode = FolderNode | ConnectionNode

export type Theme = 'system' | 'light' | 'dark'
export type IconWeight = 'regular' | 'bold' | 'heavy'
export type SortMode = 'az' | 'manual'

/** Kept for reading old files: replaced by listRowHeight (compact = 24, regular = 28). */
export type Density = 'compact' | 'regular'
export type Contrast = 'high' | 'normal'
export type ListFontWeight = 'regular' | 'medium' | 'semibold'
export type ListLetterSpacing = 'normal' | 'tight' | 'tighter'
export type ListRowHeight = 22 | 24 | 28
export type ListTextRendering = 'macos' | 'thin'
export type ListIconSize = 16 | 18 | 20
/** single = every icon in one color; type = folders, RDP and SSH each have their own. */
export type IconColorMode = 'single' | 'type'
/** Small was removed in 1.25 (saved 'small' becomes medium). */
export type ToolbarSize = 'medium' | 'large'
export type BackupFrequency = 'daily' | 'weekly' | 'launch'

/** Sidebar toolbar buttons. */
export type ToolbarButton =
  | 'new-rdp'
  | 'new-ssh'
  | 'new-ftp'
  | 'new-folder'
  | 'properties'
  | 'copy-user'
  | 'copy-pass'
  | 'delete'
  | 'sort'
  | 'settings'
  | 'collapse'
export const ALL_TOOLBAR_BUTTONS: ToolbarButton[] = [
  'new-rdp',
  'new-ssh',
  'new-ftp',
  'new-folder',
  'properties',
  'copy-user',
  'copy-pass',
  'delete',
  'sort',
  'settings',
  'collapse'
]
/** Buttons added in each toolbar version; appended once to toolbars saved by older versions. */
export const TOOLBAR_ADDED: Record<number, ToolbarButton[]> = {
  2: ['properties', 'copy-user', 'copy-pass'],
  3: ['collapse']
}
export const TOOLBAR_VERSION = 3

export const SIDEBAR_MIN = 220
export const SIDEBAR_MAX = 520

/** Which file transfers are shown: all, those over 1 MB, or none (errors always are). */
export type TransferNotice = 'all' | 'large' | 'never'
/** Sizes over this count as large for TransferNotice 'large'. */
export const LARGE_TRANSFER = 1024 * 1024
/** Choices for Settings → Notifications → download right away (MB; 0 = always ask). */
export const AUTO_DOWNLOAD_CHOICES = [1, 10, 50, 100, 0] as const

/** Shown for a transfer of `bytes` (finished or under way) with this setting. */
export function showTransfer(mode: TransferNotice, bytes: number): boolean {
  return mode === 'all' || (mode === 'large' && bytes > LARGE_TRANSFER)
}

export interface Settings {
  /** Interface language. */
  language: Lang
  theme: Theme
  /** Icon color in the list: palette index; -1 = macOS system accent; -2 = iconCustomColor. */
  iconColor: number
  /** Your own icon color (#rrggbb, picked in the macOS Colors window); '' = none yet. */
  iconCustomColor: string
  iconWeight: IconWeight
  sort: SortMode
  density: Density
  contrast: Contrast
  /** Connection list text size, px (11–15). */
  listFontSize: number
  listFontWeight: ListFontWeight
  listLetterSpacing: ListLetterSpacing
  listRowHeight: ListRowHeight
  listTextRendering: ListTextRendering
  listIconSize: ListIconSize
  iconColorMode: IconColorMode
  /** Icon colors by type (palette index; -1 = system accent), used when iconColorMode = 'type'. */
  typeColors: Record<NodeKind, number>
  /** Your own color per kind (index -2 in typeColors); '' = none yet. */
  typeCustomColors: Record<NodeKind, string>
  /** Sidebar toolbar button size, and labels under the icons. */
  toolbarSize: ToolbarSize
  toolbarLabels: boolean
  /** Visible toolbar buttons, in order. */
  toolbar: ToolbarButton[]
  /** Toolbar layout version (used to append newly added buttons once). */
  toolbarVersion: number
  /** Sidebar width in px (user-resizable). */
  sidebarWidth: number
  /** Home tab (search and totals); View → Toggle Home Screen. */
  showHome: boolean
  /** File tabs (SFTP / FTP). */
  filesDownloadMode: FilesDownloadMode
  /** Used when filesDownloadMode is 'custom'. */
  filesDownloadDir: string
  /** Upload of a file or folder whose name is already in the remote folder. */
  filesConflict: FilesConflict
  /** auto: text files open for editing, binary files are downloaded. */
  filesDoubleClick: FilesDoubleClick
  /** App used by Edit; empty = the default text editor of macOS. */
  filesEditor: string
  filesShowHidden: boolean
  /** Transfers running at the same time, 1–4. */
  filesParallel: number
  /** Protocol of new FTP/SFTP connections. */
  ftpDefaultProtocol: FtpEncryption
  /** Default terminal colors. */
  terminalTheme: TermTheme
  /** SSH terminal text size, px. */
  sshFontSize: number
  /** Lines kept above the screen. */
  sshScrollback: number
  /** Option works as Meta (Alt) in the terminal. */
  sshOptionMeta: boolean
  /** Check SSH and SFTP server keys (remember them, warn when one changes). */
  sshHostKeyCheck: boolean
  /** Check FTPS server certificates. */
  ftpsCertCheck: boolean
  /** RDP: global graphics mode. */
  rdpGfx: GfxMode
  /** RDP: global performance flags. */
  rdpPerf: Record<PerfKey, boolean>
  /** RDP: what each Mac modifier sends. */
  rdpMods: Record<ModKey, ModTarget>
  /** RDP High DPI: the server gets the full Retina resolution and a Windows scale factor. */
  rdpHighDpi: boolean
  /** Picture scale, % (50–200): how big things look on the server. */
  rdpZoom: number
  rdpResolution: RdpResolution
  rdpColorDepth: RdpColorDepth
  /** Shared clipboard (text and files). */
  rdpClipboard: boolean
  rdpSound: RdpSound
  /** Network Level Authentication. */
  rdpNla: boolean
  /** Check RDP server certificates. */
  rdpCertCheck: boolean
  /** Keyboard input in RDP: keys (as before) or characters in the Mac layout. */
  rdpInput: RdpInputMode
  /** Trackpad scrolling speed in RDP sessions. */
  scrollSpeed: ScrollSpeed
  /**
   * Disconnect a VPN when its last session closes: one Orkestro brought up, or one connected by
   * hand that a session went through.
   */
  vpnDisconnectAfterLast: boolean
  /** Disconnect such VPNs when quitting. */
  vpnDisconnectOnQuit: boolean
  /** Show the connected VPNs (whoever connected them) at the right of the tab bar; a click disconnects. */
  vpnShowInTabBar: boolean
  /** Before a company's VPN comes up, take another company's VPN down (off: leave it to macOS). */
  vpnSwitchOthers: boolean
  /** Ask before taking another company's VPN down. */
  vpnAskSwitch: boolean
  /** Company (the connection's folder) on tabs: always, only where names repeat, never. */
  tabCompanyMode: TabCompanyMode
  /** How wide the company on a tab may be. */
  tabCompanyWidth: TabCompanyWidth
  /** "Company (admin)" shown as "Company". */
  tabCompanyPlain: boolean
  /** Windows: tabs as wide as their titles, or all of one width (180 px). */
  tabWidthMode: 'dynamic' | 'fixed'
  /** Windows: the tab's ×, always shown at the right, or at the left over the icon on hover (as on the Mac). */
  tabCloseSide: 'right' | 'left'
  /** Appearance → Theme: the sidebar's colour (light theme). */
  sidebarColor: SidebarColor
  /** #rrggbb for sidebarColor 'custom'. */
  sidebarCustomColor: string
  /** Appearance → Theme: the tab bar's colour (light theme; dark colours are kept, darker, in the dark one). */
  tabBarColor: TabBarColor
  /** #rrggbb for tabBarColor 'custom'. */
  tabBarCustomColor: string
  /** Windows: the tab bar's colour continues over the sidebar's top row. */
  tabBarFullWidth: boolean
  /** RDP file copies: when the card at the bottom right of the tab shows (errors always show). */
  rdpTransferCard: TransferNotice
  /** RDP: server copies up to this many MB download right away; 0 = always ask. */
  rdpAutoDownloadMb: number
  /** File tabs: which transfers the Transfers panel under the list shows (errors always show). */
  filesTransferPanel: TransferNotice
  /** A macOS notification when a download finishes while Orkestro is in the background. */
  notifyDownloads: boolean
  /** Transfer progress on the Dock icon. */
  dockProgress: boolean
  /** Check for updates on launch. */
  checkUpdates: boolean
  /** Automatic backups of the connections file (Settings → Security → Backup). */
  backupEnabled: boolean
  backupFrequency: BackupFrequency
  /** Automatic/manual backups kept. */
  backupKeep: number
  /** Master password enabled (the key is derived from it and never stored). */
  masterPassword: boolean
}

export const DEFAULT_SETTINGS: Settings = {
  language: 'en',
  theme: 'system',
  iconColor: -1,
  iconCustomColor: '',
  iconWeight: 'regular',
  sort: 'az',
  density: 'compact',
  contrast: 'high',
  listFontSize: 13,
  listFontWeight: 'regular',
  listLetterSpacing: 'normal',
  listRowHeight: 24,
  listTextRendering: 'macos',
  listIconSize: 18,
  iconColorMode: 'single',
  typeColors: { folder: 0, rdp: 4, ssh: 6, ftp: 1 },
  typeCustomColors: { folder: '', rdp: '', ssh: '', ftp: '' },
  toolbarSize: 'medium',
  toolbarLabels: false,
  // The owner's choice (5 Dec 2026), like the other defaults marked so below.
  toolbar: ['settings', 'collapse', 'properties', 'copy-user', 'copy-pass'],
  toolbarVersion: TOOLBAR_VERSION,
  sidebarWidth: 280,
  showHome: false, // owner's choice
  filesDownloadMode: 'downloads',
  filesDownloadDir: '',
  filesConflict: 'ask', // owner's choice
  filesDoubleClick: 'auto',
  filesEditor: '',
  filesShowHidden: true, // owner's choice
  filesParallel: 4, // owner's choice
  ftpDefaultProtocol: 'explicit',
  terminalTheme: 'dark', // owner's choice
  sshFontSize: 13,
  sshScrollback: 10000,
  sshOptionMeta: false,
  sshHostKeyCheck: false,
  ftpsCertCheck: false,
  rdpGfx: 'noh264', // owner's choice
  rdpPerf: { font: true, comp: false, themes: false, wallpaper: false, menuanim: false, fulldrag: false }, // owner's choice
  rdpMods: { shift: 'shift', ctrl: 'ctrl', alt: 'alt', cmd: 'ctrl' },
  rdpHighDpi: true, // owner's choice
  rdpZoom: 100,
  rdpResolution: 'window',
  rdpColorDepth: 32,
  rdpClipboard: true,
  rdpSound: 'off', // owner's choice
  rdpNla: true,
  rdpCertCheck: false,
  rdpInput: 'keys',
  scrollSpeed: 'normal',
  vpnDisconnectAfterLast: true,
  vpnDisconnectOnQuit: true,
  vpnShowInTabBar: true,
  vpnSwitchOthers: true,
  vpnAskSwitch: false, // owner's choice
  tabCompanyMode: 'same',
  tabCompanyWidth: 'medium',
  tabCompanyPlain: true,
  tabWidthMode: 'dynamic', // owner's choice
  tabCloseSide: 'right', // owner's choice
  sidebarColor: 'white', // owner's choice (like the left side of Explorer)
  sidebarCustomColor: '',
  tabBarColor: 'standard',
  tabBarCustomColor: '',
  tabBarFullWidth: false,
  rdpTransferCard: 'all',
  rdpAutoDownloadMb: 10,
  filesTransferPanel: 'never', // owner's choice
  notifyDownloads: true,
  dockProgress: true,
  checkUpdates: true,
  backupEnabled: true,
  backupFrequency: 'daily',
  backupKeep: 7,
  masterPassword: false
}

/** File schema version. Bumped by migrations. */
export const SCHEMA_VERSION = 2

export interface VaultData {
  schema: number
  nodes: TreeNode[]
  settings: Settings
}

export function emptyVault(): VaultData {
  return { schema: SCHEMA_VERSION, nodes: [], settings: { ...DEFAULT_SETTINGS } }
}

/** A per-connection on/off override, else the global setting. */
export function checkOn(override: 'on' | 'off' | undefined, global: boolean): boolean {
  return override === 'on' ? true : override === 'off' ? false : global
}
