import { useRef, useState } from 'react'
import type { ToolbarButton } from '@shared/model'
import { toolbarMetrics, toolbarRowHeight } from '@shared/toolbar'
import { SIDEBAR_MIN, SIDEBAR_MAX } from '@shared/model'
import { useStore } from '../store'
import { useT } from '../i18n'
import { Tree, confirmDelete } from './Tree'
import { ContextMenu } from './ContextMenu'
import { RdpIcon, SshIcon, FolderIcon, TrashIcon, SortIcon, GearIcon, EditIcon, UserIcon, KeyIcon, MoreIcon, CollapseIcon, FtpIcon } from '../icons'
import { IS_WIN } from '../platform'
import { WinMenuButton } from './WinMenuButton'
import { useChromeColors, tabBarVars } from '../theme'
import { STRONG_DIVIDER } from '@shared/theme'

/** Toolbar icons; labels come from the dictionary (L.toolbar). */
export const TOOLBAR_ICON: Record<ToolbarButton, (p: { size: number }) => React.ReactNode> = {
  'new-rdp': (p) => <RdpIcon {...p} />,
  'new-ssh': (p) => <SshIcon {...p} />,
  'new-ftp': (p) => <FtpIcon {...p} />,
  'new-folder': (p) => <FolderIcon {...p} />,
  properties: (p) => <EditIcon {...p} />,
  'copy-user': (p) => <UserIcon {...p} />,
  'copy-pass': (p) => <KeyIcon {...p} />,
  delete: (p) => <TrashIcon {...p} />,
  sort: (p) => <SortIcon {...p} />,
  settings: (p) => <GearIcon {...p} />,
  collapse: (p) => <CollapseIcon {...p} />
}

/** Buttons that act on the selected connection (disabled when a folder or nothing is selected). */
const NEEDS_CONNECTION: ToolbarButton[] = ['copy-user', 'copy-pass']

export function runToolbar(btn: ToolbarButton): void {
  const s = useStore.getState()
  const sel = s.nodes.find((n) => n.id === s.selectedId)
  switch (btn) {
    case 'new-rdp':
      return s.addConnection('rdp')
    case 'new-ssh':
      return s.addConnection('ssh')
    case 'new-ftp':
      return s.addConnection('ftp')
    case 'new-folder':
      return s.addFolder()
    case 'properties':
      if (sel) s.openEditor(sel.id)
      return
    case 'copy-user':
      if (sel && sel.kind !== 'folder') s.copyUsername(sel.id)
      return
    case 'copy-pass':
      if (sel && sel.kind !== 'folder') void s.copyPassword(sel.id)
      return
    case 'delete':
      if (sel && confirmDelete(sel, s.nodes)) s.remove(sel.id)
      return
    case 'sort':
      return s.updateSettings({ sort: s.settings.sort === 'az' ? 'manual' : 'az' })
    case 'settings':
      return s.setSettingsOpen(true)
    case 'collapse':
      return s.collapseAll()
  }
}

// Space for the macOS window buttons (traffic lights); Windows has its own frame above.
const LIGHTS_W = IS_WIN ? 8 : 76


/** Sidebar: one solid panel without lines; user-resizable; toolbar overflows into a ⋯ menu. */
export function Sidebar() {
  const L = useT()
  const toolbar = useStore((s) => s.settings.toolbar)
  const tbSize = useStore((s) => s.settings.toolbarSize)
  const tbLabels = useStore((s) => s.settings.toolbarLabels)
  const tb = toolbarMetrics(tbSize, tbLabels)
  const sort = useStore((s) => s.settings.sort)
  const savedWidth = useStore((s) => s.settings.sidebarWidth)
  const selectedIsConnection = useStore((s) => {
    const n = s.nodes.find((x) => x.id === s.selectedId)
    return !!n && n.kind !== 'folder'
  })
  const [dragWidth, setDragWidth] = useState<number | null>(null)
  const [more, setMore] = useState<{ x: number; y: number } | null>(null)
  const moreRef = useRef<HTMLButtonElement>(null)

  const width = dragWidth ?? savedWidth

  // How many buttons fit next to the traffic lights; the rest go to ⋯.
  // Windows: the ☰ menu button takes one slot at the left.
  const slots = Math.max(1, Math.floor((width - LIGHTS_W - 10 - (IS_WIN ? tb.w + 2 : 0)) / (tb.w + 2)))
  const overflow = toolbar.length > slots
  const visible = overflow ? toolbar.slice(0, slots - 1) : toolbar
  const hidden = overflow ? toolbar.slice(slots - 1) : []

  const startResize = (e: React.MouseEvent) => {
    e.preventDefault()
    const startX = e.clientX
    const startW = width
    let last = startW
    const onMove = (ev: MouseEvent) => {
      last = Math.min(SIDEBAR_MAX, Math.max(SIDEBAR_MIN, startW + ev.clientX - startX))
      setDragWidth(last)
    }
    const onUp = () => {
      window.removeEventListener('mousemove', onMove)
      window.removeEventListener('mouseup', onUp)
      document.body.style.cursor = ''
      setDragWidth(null)
      useStore.getState().updateSettings({ sidebarWidth: Math.round(last) })
    }
    document.body.style.cursor = 'col-resize'
    window.addEventListener('mousemove', onMove)
    window.addEventListener('mouseup', onUp)
  }

  const chrome = useChromeColors()
  const rowH = toolbarRowHeight(tbSize, tbLabels)
  const hasSelection = useStore((s) => !!s.selectedId && s.nodes.some((n) => n.id === s.selectedId))
  const isDisabled = (b: ToolbarButton) =>
    (NEEDS_CONNECTION.includes(b) && !selectedIsConnection) || (b === 'properties' && !hasSelection)

  return (
    <aside className="relative flex h-full shrink-0 flex-col" style={{ width, background: 'var(--sidebar)' }}>
      {/* A light sidebar (white by default) would merge with the content: a visible line at its
          edge, starting under the top row when the tab bar runs over it. */}
      {chrome.divider && (
        <div
          className="pointer-events-none absolute bottom-0 right-0 z-10 w-px"
          style={{ top: chrome.fullWidth ? rowH : 0, background: STRONG_DIVIDER }}
        />
      )}
      <div
        className="drag flex shrink-0 items-center justify-end gap-[2px] pr-[8px]"
        style={{
          paddingLeft: LIGHTS_W,
          height: rowH,
          // Windows, Settings → Theme → Tab bar across the full width: the top row is part of the tab
          // bar (its colour and bottom line); the buttons stay where they are, at the right edge.
          ...(chrome.fullWidth
            ? {
                ...tabBarVars(chrome.tabBar),
                background: chrome.tabBar.bg ?? 'var(--win-tabbar)',
                borderBottom: '1px solid var(--separator)'
              }
            : {})
        }}
      >
        {IS_WIN && <WinMenuButton size={tb.icon} width={tb.w} height={tb.h} />}
        {visible.map((btn) => {
          const on = btn === 'sort' && sort === 'manual'
          const disabled = isDisabled(btn)
          return (
            <button
              key={btn}
              title={L.toolbar[btn]}
              disabled={disabled}
              onClick={() => runToolbar(btn)}
              className="no-drag flex flex-col items-center justify-center gap-[2px] rounded-[6px] enabled:hover:bg-[var(--hover)]"
              style={{ width: tb.w, height: tb.h, color: on ? 'var(--accent)' : 'var(--text-2)', opacity: disabled ? 0.35 : 1 }}
            >
              {TOOLBAR_ICON[btn]({ size: tb.icon })}
              {tbLabels && <span className="max-w-full truncate px-[2px] text-[10px] leading-none">{L.toolbarShort[btn]}</span>}
            </button>
          )
        })}
        {overflow && (
          <button
            ref={moreRef}
            title={L.toolbar.more}
            onClick={() => {
              const r = moreRef.current!.getBoundingClientRect()
              setMore({ x: r.left, y: r.bottom + 4 })
            }}
            className="no-drag flex flex-col items-center justify-center gap-[2px] rounded-[6px] hover:bg-[var(--hover)]"
            style={{ width: tb.w, height: tb.h, color: 'var(--text-2)' }}
          >
            <MoreIcon size={tb.icon} />
            {tbLabels && <span className="text-[10px] leading-none">{L.toolbar.more}</span>}
          </button>
        )}
      </div>
      <Tree />
      {/* Resize handle on the right edge (invisible; the panel itself stays one solid surface). */}
      <div
        onMouseDown={startResize}
        onDoubleClick={() => useStore.getState().updateSettings({ sidebarWidth: 280 })}
        className="no-drag absolute right-0 top-0 z-20 h-full w-[5px] translate-x-[2px]"
        style={{ cursor: 'col-resize' }}
        title={L.toolbar.resize}
      />
      {more && (
        <ContextMenu
          x={more.x}
          y={more.y}
          onClose={() => setMore(null)}
          items={hidden.map((b) => ({
            label: L.toolbar[b],
            disabled: isDisabled(b),
            onClick: () => runToolbar(b)
          }))}
        />
      )}
    </aside>
  )
}
