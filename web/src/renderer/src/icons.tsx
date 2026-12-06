// Icons: the Lucide set (lucide-react, ISC license). Line weight follows the setting:
// Regular / Bold / Heavy.
import type { IconWeight, NodeKind } from '@shared/model'

/** Palette like macOS Accent color. -1 = system accent. */
export const ICON_PALETTE = [
  { name: 'Blue', color: '#007aff' },
  { name: 'Purple', color: '#a550a7' },
  { name: 'Pink', color: '#f74f9e' },
  { name: 'Red', color: '#ff5257' },
  { name: 'Orange', color: '#f7821b' },
  { name: 'Yellow', color: '#ffc600' },
  { name: 'Green', color: '#62ba46' },
  { name: 'Graphite', color: '#8c8c8c' }
]

import type { LucideIcon } from 'lucide-react'
import {
  ArrowDownAZ,
  ArrowLeft,
  ArrowRight,
  ArrowUp,
  ArrowUpFromLine,
  Bell,
  ChevronDown,
  ChevronUp,
  Globe,
  LockKeyhole,
  Palette,
  FolderOpen,
  FolderPlus,
  HardDrive,
  RefreshCw,
  ChevronRight,
  Copy,
  Ellipsis,
  Eye,
  EyeOff,
  Folder,
  FolderMinus,
  House,
  KeyRound,
  Monitor,
  Pencil,
  Plus,
  RotateCcw,
  Search,
  Settings,
  Menu as MenuLines,
  SquareTerminal,
  Trash2,
  User,
  X
} from 'lucide-react'

/** Regular is a little lighter than Lucide's own 2 px, closer to macOS. */
const STROKE: Record<IconWeight, number> = { regular: 1.6, bold: 2, heavy: 2.5 }

interface P {
  size?: number
  weight?: IconWeight
  color?: string
  className?: string
}

function make(Icon: LucideIcon) {
  return function OrkIcon({ size = 18, weight = 'regular', color = 'currentColor', className }: P) {
    return <Icon size={size} color={color} strokeWidth={STROKE[weight]} absoluteStrokeWidth={false} className={className} aria-hidden />
  }
}

export const FolderIcon = make(Folder)
export const RdpIcon = make(Monitor)
export const SshIcon = make(SquareTerminal)
export const FtpIcon = make(HardDrive)
/** File tab (SFTP / FTP). */
export const FilesIcon = make(FolderOpen)
export const BackIcon = make(ArrowLeft)
export const ForwardIcon = make(ArrowRight)
export const UpIcon = make(ArrowUp)
export const RefreshIcon = make(RefreshCw)
export const NewFolderIcon = make(FolderPlus)
export const UploadIcon = make(ArrowUpFromLine)
export const PlusIcon = make(Plus)
export const ChevronUpIcon = make(ChevronUp)
export const ChevronDownIcon = make(ChevronDown)
export const TrashIcon = make(Trash2)
export const GearIcon = make(Settings)
export const MenuIcon = make(MenuLines)
export const BellIcon = make(Bell)
export const PaletteIcon = make(Palette)
export const LockIcon = make(LockKeyhole)
export const GlobeIcon = make(Globe)
export const SortIcon = make(ArrowDownAZ)
/** Collapse all folders. */
export const CollapseIcon = make(FolderMinus)
export const SearchIcon = make(Search)
export const HomeIcon = make(House)
export const CloseIcon = make(X)
export const ResetIcon = make(RotateCcw)
export const UserIcon = make(User)
export const KeyIcon = make(KeyRound)
/** Edit (connection or folder properties). */
export const EditIcon = make(Pencil)
export const MoreIcon = make(Ellipsis)
export const EyeIcon = make(Eye)
export const EyeOffIcon = make(EyeOff)
export const CopyIcon = make(Copy)

const Chevron = make(ChevronRight)
export const ChevronIcon = ({ open, ...p }: P & { open: boolean }) => (
  <span style={{ display: 'inline-flex', transform: open ? 'rotate(90deg)' : undefined, transition: 'transform 0.12s' }}>
    <Chevron {...p} />
  </span>
)

/**
 * A connection that is open or being opened: green outline with a light green tint inside, so
 * the icon keeps its shape and its line style. Same geometry as Lucide's Monitor and SquareTerminal.
 */
const LIVE_STROKE = '#28b14c'
const LIVE_TINT = 'rgba(48, 209, 88, 0.18)'

function LiveIcon({ kind, size = 18, weight = 'regular' }: P & { kind: 'rdp' | 'ssh' }) {
  const sw = STROKE[weight]
  return (
    <svg
      width={size}
      height={size}
      viewBox="0 0 24 24"
      fill="none"
      stroke={LIVE_STROKE}
      strokeWidth={sw}
      strokeLinecap="round"
      strokeLinejoin="round"
      aria-hidden
    >
      {kind === 'rdp' ? (
        <>
          <rect x="2" y="3" width="20" height="14" rx="2" fill={LIVE_TINT} />
          <path d="M8 21h8M12 17v4" />
        </>
      ) : (
        <>
          <rect x="3" y="3" width="18" height="18" rx="2" fill={LIVE_TINT} />
          <path d="m7 11 2-2-2-2M11 13h4" />
        </>
      )}
    </svg>
  )
}

export function NodeIcon({ kind, live, ...p }: P & { kind: NodeKind; live?: boolean }) {
  if (live && kind === 'ftp') {
    const { size = 18, weight = 'regular', className } = p
    return <HardDrive size={size} color={LIVE_STROKE} fill={LIVE_TINT} strokeWidth={STROKE[weight]} className={className} aria-hidden />
  }
  if (live && (kind === 'rdp' || kind === 'ssh')) return <LiveIcon kind={kind} {...p} />
  if (kind === 'folder') return <FolderIcon {...p} />
  if (kind === 'rdp') return <RdpIcon {...p} />
  if (kind === 'ftp') return <FtpIcon {...p} />
  return <SshIcon {...p} />
}
