import { useMemo, useRef, useEffect, useState, Fragment, type ReactNode } from 'react'
import { useStore } from '../store'
import { searchNodes, ancestry } from '@shared/tree'
import { HomeIcon, SearchIcon, NodeIcon, CloseIcon, SshIcon, RdpIcon, FilesIcon } from '../icons'
import { FilesView } from './FilesView'
import { formatWhen } from '../format'
import { useIconColor, useChromeColors, tabBarVars } from '../theme'
import { toolbarRowHeight } from '@shared/toolbar'
import { TerminalView, FIND_EVENT } from './Terminal'
import { RdpView } from './RdpView'
import { ContextMenu, type MenuEntry } from './ContextMenu'
import type { Tab } from '../store'
import type { TreeNode } from '@shared/model'
import type { BackupStatus } from '@shared/ipc'
import { useT } from '../i18n'
import { dropTarget, dropBefore, type DropAt } from '../tabDrop'
import { tabCompanies, TAB_COMPANY_WIDTH } from '@shared/tabCompany'
import { IS_WIN } from '../platform'
import { WinMenuButton } from './WinMenuButton'

/** Room for the window's traffic lights when the sidebar (which normally leaves it) is hidden. */
// Room for the macOS window buttons when the sidebar is hidden (none on Windows: its frame is above).
const LIGHTS_W = IS_WIN ? 0 : 78

/**
 * Workspace: tab bar + content. Home comes first unless hidden (View → Toggle Home Screen);
 * SSH and RDP sessions get their own tabs.
 */
/** "Connections: 48 · RDP 30 · SSH 10 · SFTP 5 · FTP 3" (no folders; types without any left out). */
function connectionStats(nodes: TreeNode[], L: ReturnType<typeof useT>): string {
  let rdp = 0
  let ssh = 0
  let sftp = 0
  let ftp = 0
  for (const n of nodes) {
    if (n.kind === 'rdp') rdp++
    else if (n.kind === 'ssh') ssh++
    else if (n.kind === 'ftp') {
      if (n.encryption === 'sftp') sftp++
      else ftp++
    }
  }
  const total = rdp + ssh + sftp + ftp
  if (total === 0) return L.home.noConnections
  const parts: [string, number][] = [
    ['RDP', rdp],
    ['SSH', ssh],
    ['SFTP', sftp],
    ['FTP', ftp]
  ]
  return [L.home.total(total), ...parts.filter(([, n]) => n > 0).map(([t, n]) => `${t} ${n}`)].join('  ·  ')
}

/** `below`: shown under the tab bar (Windows: the update note, out from under Windows' buttons). */
export function Main({ below = null }: { below?: React.ReactNode } = {}) {
  const allTabs = useStore((s) => s.tabs)
  const activeTab = useStore((s) => s.activeTab)
  const activeVpns = useStore((s) => s.activeVpns)
  const showVpns = useStore((s) => s.settings.vpnShowInTabBar)
  const showHome = useStore((s) => s.settings.showHome)
  const sidebarVisible = useStore((s) => s.sidebarVisible)
  const chrome = useChromeColors()
  const tbSize = useStore((s) => s.settings.toolbarSize)
  const tbLabels = useStore((s) => s.settings.toolbarLabels)
  const fullScreen = useStore((s) => s.fullScreen)
  const tabs = useMemo(() => (showHome ? allTabs : allTabs.filter((t) => t.kind !== 'home')), [allTabs, showHome])
  // The company (the connection's folder) on tabs, small at the top right (Settings → Appearance).
  const allNodes = useStore((s) => s.nodes)
  const companyMode = useStore((s) => s.settings.tabCompanyMode)
  const companyPlain = useStore((s) => s.settings.tabCompanyPlain)
  const companyWidth = TAB_COMPANY_WIDTH[useStore((s) => s.settings.tabCompanyWidth)]
  // Orkestro for Windows: tab size and the × side (Settings → Appearance → Tabs).
  const tabWidthMode = useStore((s) => s.settings.tabWidthMode)
  const tabCloseSide = useStore((s) => s.settings.tabCloseSide)
  const fixedTabs = IS_WIN && tabWidthMode === 'fixed'
  const closeRight = IS_WIN && tabCloseSide === 'right'
  const companies = useMemo(
    () => tabCompanies(allTabs, allNodes, companyMode, companyPlain),
    [allTabs, allNodes, companyMode, companyPlain]
  )
  const homeHidden = !showHome && activeTab === 'home'
  // Home hidden while it was the active tab: show the last session instead.
  useEffect(() => {
    if (homeHidden && tabs.length) useStore.getState().setActiveTab(tabs[tabs.length - 1]!.id)
  }, [homeHidden, tabs])
  // The tree follows the tabs: the current session's connection is selected, its folders opened.
  // Choosing the shown tab again (focus request) brings the selection back to it too.
  const focusAsks = useStore((s) => s.sessionFocus?.n ?? 0)
  useEffect(() => {
    const st = useStore.getState()
    const nodeId = st.tabs.find((t) => t.id === activeTab)?.nodeId
    if (nodeId && !st.renamingId) st.revealNode(nodeId)
  }, [activeTab, focusAsks])
  const { setActiveTab, closeTab } = useStore.getState()
  const L = useT()
  const [tabMenu, setTabMenu] = useState<{ x: number; y: number; tab: Tab } | null>(null)
  // The menu under a VPN button in the tab bar (x = the button's right edge).
  const [vpnMenu, setVpnMenu] = useState<{ x: number; y: number; name: string } | null>(null)
  useEffect(() => {
    if (vpnMenu && !activeVpns.includes(vpnMenu.name)) setVpnMenu(null) // that VPN went down meanwhile
  }, [activeVpns, vpnMenu])

  // Tab drag with the pointer, not HTML5 drag and drop: the tab bar is the window's drag area,
  // and macOS delivers no drops there. A press on a tab becomes a drag after a few pixels; the
  // pointer is captured, so the drag goes on over the free space, the content below and outside
  // the window. The tab follows the pointer, a marker shows where it lands (before/after a tab;
  // id null = past the last tab, at the end), Esc cancels.
  const bar = useRef<HTMLDivElement>(null)
  const press = useRef<{ id: string; el: HTMLElement; pointerId: number; x: number; y: number; dragging: boolean } | null>(null)
  const [dragId, setDragId] = useState<string | null>(null)
  const [dropAt, setDropAt] = useState<DropAt | null>(null)
  const endDrag = () => {
    if (press.current) press.current.el.style.transform = ''
    press.current = null
    setDragId(null)
    setDropAt(null)
  }
  /** Where the dragged tab lands for the pointer at x (see tabDrop.ts). */
  const dropAtPointer = (x: number, dragged: string): DropAt => {
    const boxes = Array.from(bar.current?.querySelectorAll<HTMLElement>('[data-tab]') ?? []).map((el) => {
      const r = el.getBoundingClientRect()
      return { id: el.dataset.tab!, left: r.left, right: r.right, home: el.dataset.home !== undefined }
    })
    return dropTarget(boxes, x, dragged)
  }
  const dropTab = (id: string, at: DropAt) => {
    const before = dropBefore(tabs.map((x) => x.id), id, at)
    if (before !== undefined) useStore.getState().moveTab(id, before)
  }
  useEffect(() => {
    if (!dragId) return
    const onKey = (e: KeyboardEvent) => {
      if (e.key !== 'Escape') return
      e.preventDefault()
      e.stopPropagation()
      endDrag()
    }
    const onBlur = () => endDrag()
    window.addEventListener('keydown', onKey, true)
    window.addEventListener('blur', onBlur)
    return () => {
      window.removeEventListener('keydown', onKey, true)
      window.removeEventListener('blur', onBlur)
    }
  }, [dragId])
  // The marker for "at the end" goes after the last tab other than the dragged one.
  const endTabId = [...tabs].reverse().find((x) => x.id !== dragId)?.id

  // Copy username / password first, then Reconnect and Connection Info, then Close.
  const tabMenuItems = (t: Tab): MenuEntry[] => {
    const st = useStore.getState()
    const node = st.nodes.find((n) => n.id === t.nodeId)
    const conn = node && node.kind !== 'folder' ? node : null
    return [
      { label: L.tabs.copyUsername, disabled: !conn?.username, onClick: () => conn && st.copyUsername(conn.id) },
      {
        label: L.tabs.copyPassword,
        disabled: !conn?.password,
        onClick: () => conn && void st.copyPassword(conn.id, t.kind === 'rdp' ? t.id : undefined)
      },
      'separator',
      { label: L.tabs.reconnect, onClick: () => st.reconnectTab(t.id) },
      ...(t.kind === 'rdp' ? ([{ label: L.tabs.info, onClick: () => st.setInfoTab(t.id) }] as MenuEntry[]) : []),
      ...(t.kind === 'ssh' && conn ? ([{ label: L.tabs.openSftp, onClick: () => st.openSftp(conn.id) }] as MenuEntry[]) : []),
      'separator',
      { label: L.tabs.close, onClick: () => closeTab(t.id) }
    ]
  }

  return (
    <main className="flex h-full min-w-0 flex-1 flex-col" style={{ background: 'var(--main-bg, var(--content))' }}>
      <div
        ref={bar}
        className="drag flex h-[38px] shrink-0 items-stretch"
        style={{
          // Settings → Appearance → Theme; a dark colour brings white text (tabBarVars).
          ...tabBarVars(chrome.tabBar),
          // In full width the bar lines up with the sidebar's top row (a taller toolbar).
          height: chrome.fullWidth && sidebarVisible ? toolbarRowHeight(tbSize, tbLabels) : undefined,
          borderBottom: '1px solid var(--separator)',
          // Grey by default on both platforms (since 1.33); on Windows one strip with Windows' buttons
          // over its right end (shared/winTitleBar.ts; the main process gets the chosen colour too).
          background: chrome.tabBar.bg ?? 'var(--win-tabbar)',
          paddingLeft: !sidebarVisible && !fullScreen ? LIGHTS_W : undefined,
          // Windows: room for its minimize / maximize / close drawn over the right end of the bar.
          // (The Windows app sets --win-caption-w; Electron's window has env(titlebar-area-*).)
          paddingRight: IS_WIN ? 'var(--win-caption-w, calc(100vw - env(titlebar-area-x, 0px) - env(titlebar-area-width, 100vw)))' : undefined
        }}
      >
        {IS_WIN && !sidebarVisible && (
          <div className="flex shrink-0 items-center px-[6px]">
            <WinMenuButton size={18} width={32} height={30} />
          </div>
        )}
        {tabs.map((t) => {
          const act = t.id === activeTab
          const err = t.status === 'error' ? t.statusMessage || L.tabs.connectionError : undefined
          const company = companies.get(t.id)
          const companyMax = companyWidth === null ? 'calc(100% - 14px)' : `min(${companyWidth}px, calc(100% - 14px))`
          return (
            <div
              key={t.id}
              data-tab={t.id}
              data-home={t.kind === 'home' ? '' : undefined}
              title={err ?? (t.kind === 'home' ? L.tabs.home : company ? `${t.title} — ${company}` : t.title)}
              onPointerDown={(e) => {
                if (e.button !== 0 || e.ctrlKey || t.kind === 'home') return
                if ((e.target as HTMLElement).closest('button')) return // the × closes the tab
                press.current = { id: t.id, el: e.currentTarget, pointerId: e.pointerId, x: e.clientX, y: e.clientY, dragging: false }
                e.currentTarget.setPointerCapture(e.pointerId)
              }}
              onPointerMove={(e) => {
                const p = press.current
                if (!p || p.id !== t.id || p.pointerId !== e.pointerId) return
                const dx = e.clientX - p.x
                if (!p.dragging) {
                  if (Math.hypot(dx, e.clientY - p.y) < 4) return
                  p.dragging = true
                  setDragId(p.id)
                }
                p.el.style.transform = `translateX(${dx}px)`
                const at = dropAtPointer(e.clientX, p.id)
                setDropAt((cur) => (cur && cur.id === at.id && cur.side === at.side ? cur : at))
              }}
              onPointerUp={(e) => {
                const p = press.current
                if (!p || p.id !== t.id || p.pointerId !== e.pointerId) return
                const at = p.dragging ? dropAtPointer(e.clientX, p.id) : null
                endDrag()
                if (at) dropTab(p.id, at)
              }}
              onPointerCancel={endDrag}
              onLostPointerCapture={(e) => {
                if (press.current?.pointerId === e.pointerId) endDrag()
              }}
              // Left click only: a right click (or ⌃-click) opens the tab's menu without switching.
              onMouseDown={(e) => {
                if (e.button === 0 && !e.ctrlKey) setActiveTab(t.id)
              }}
              onContextMenu={(e) => {
                e.preventDefault()
                if (t.kind !== 'home') setTabMenu({ x: e.clientX, y: e.clientY, tab: t })
              }}
              // Flat tabs as wide as their titles (up to 220 px), thin lines between them; the active
              // one is accent-tinted and underlined (see .tab-flat in styles.css). When they don't
              // fit, they shrink and the titles end with "…".
              // With a company the title moves down a little to leave the top for it.
              // Windows can have tabs of one width (180 px, all shrinking alike when they don't fit)
              // and the × always shown at the right, as Windows apps have them.
              className={`tab-flat no-drag group relative flex shrink items-center gap-[6px] text-[12px] ${fixedTabs ? 'w-[180px] min-w-[60px]' : 'min-w-[46px] max-w-[220px]'} ${closeRight ? 'pl-[10px] pr-[6px]' : 'px-[12px]'}${company ? ' pt-[6px]' : ''}${act ? ' active' : ''}${dragId === t.id ? ' z-10' : ''}`}
              style={{ opacity: t.status === 'closed' ? 0.5 : dragId === t.id ? 0.8 : 1 }}
            >
              <span className="relative flex h-4 w-4 shrink-0 items-center justify-center">
                <span className={t.kind === 'home' || closeRight ? '' : 'group-hover:invisible'}>
                  {t.kind === 'home' ? (
                    <HomeIcon size={15} />
                  ) : t.kind === 'rdp' ? (
                    <RdpIcon size={15} />
                  ) : t.kind === 'files' ? (
                    <FilesIcon size={15} />
                  ) : (
                    <SshIcon size={15} />
                  )}
                </span>
                {t.kind !== 'home' && !closeRight && (
                  <button
                    onMouseDown={(e) => {
                      e.stopPropagation()
                      closeTab(t.id)
                    }}
                    className="absolute inset-0 hidden items-center justify-center rounded-[3px] group-hover:flex hover:bg-[var(--hover)]"
                  >
                    <CloseIcon size={12} weight="bold" />
                  </button>
                )}
              </span>
              {company ? (
                <>
                  <span className={`flex min-w-0 flex-col${closeRight ? ' flex-1' : ''}`}>
                    <span className="truncate">{t.title}</span>
                    {/* An unseen copy of the company widens a short tab so the company fits. */}
                    <span aria-hidden className="invisible h-0 truncate text-[9.5px]" style={{ maxWidth: companyWidth ?? undefined }}>
                      {company}
                    </span>
                  </span>
                  <span
                    className={`pointer-events-none absolute top-[1.5px] truncate text-[9.5px] font-normal leading-[12px] ${closeRight ? 'right-[30px]' : 'right-[7px]'}`}
                    style={{ maxWidth: companyMax, color: 'var(--text-2)' }}
                  >
                    {company}
                  </span>
                </>
              ) : (
                <span className={`truncate${closeRight ? ' flex-1' : ''}`}>{t.kind === 'home' ? L.tabs.home : t.title}</span>
              )}
              {closeRight && t.kind !== 'home' && (
                <button
                  onMouseDown={(e) => {
                    e.stopPropagation()
                    closeTab(t.id)
                  }}
                  title={L.tabs.close}
                  className="flex h-[18px] w-[18px] shrink-0 items-center justify-center rounded-[4px] hover:bg-[var(--hover)]"
                >
                  <CloseIcon size={12} weight="bold" />
                </button>
              )}
              {dropAt && (dropAt.id === t.id || (dropAt.id === null && t.id === endTabId)) && (
                <span
                  className="pointer-events-none absolute top-[6px] bottom-[6px] w-[2px] rounded"
                  style={{ background: 'var(--accent)', [dropAt.id !== null && dropAt.side === 'before' ? 'left' : 'right']: -1 }}
                />
              )}
            </div>
          )
        })}
        {/* The free space after the tabs (at least 36 px) drags the window; a tab released over it
            goes to the end. */}
        <div className="min-w-[36px] flex-1" style={{ borderLeft: tabs.length ? '1px solid var(--separator)' : undefined }} />
        {/* The connected VPNs at the right, without a line before them (they are not a tab). */}
        {showVpns && activeVpns.length > 0 && (
          <div className="flex shrink-0 items-center gap-1 px-2">
            {activeVpns.map((name) => (
              <button
                key={name}
                title={L.tabs.vpnTitle(name)}
                // Pressed: the menu drops down right under the button (pressed again: it closes). The
                // press doesn't reach the menu's "click outside" handler, which would close and reopen it.
                onMouseDown={(e) => {
                  if (e.button !== 0) return
                  e.stopPropagation()
                  const r = e.currentTarget.getBoundingClientRect()
                  setVpnMenu((m) => (m?.name === name ? null : { x: r.right, y: r.bottom + 4, name }))
                }}
                className="no-drag flex h-[24px] items-center gap-[6px] rounded-[6px] px-2 text-[11px] hover:bg-[var(--hover)]"
                style={{ color: 'var(--text-2)' }}
              >
                <span className="h-[7px] w-[7px] rounded-full" style={{ background: 'var(--live)' }} />
                <span className="max-w-[140px] truncate">{name}</span>
              </button>
            ))}
          </div>
        )}
      </div>
      {below}

      {tabMenu && <ContextMenu x={tabMenu.x} y={tabMenu.y} items={tabMenuItems(tabMenu.tab)} onClose={() => setTabMenu(null)} />}
      {vpnMenu && (
        <ContextMenu
          x={vpnMenu.x}
          y={vpnMenu.y}
          alignRight
          width={270}
          // Choosing the item is the confirmation: the VPN goes down at once.
          items={[
            {
              label: L.tabs.vpnDisconnect(vpnMenu.name),
              title: L.tabs.vpnDisconnect(vpnMenu.name),
              wrap: true,
              onClick: () => void window.orkestro.vpn.disconnect(vpnMenu.name)
            }
          ]}
          onClose={() => setVpnMenu(null)}
        />
      )}
      <div className="native-content relative min-h-0 flex-1 overflow-hidden">
        {showHome ? (
          <div className="absolute inset-0" style={{ display: activeTab === 'home' ? 'block' : 'none', background: 'var(--pane)' }}>
            <HomeView />
          </div>
        ) : (
          homeHidden &&
          tabs.length === 0 && (
            // Home is off and nothing is open: how many connections there are, by type, on Home's grey.
            // Not a window-drag area: Electron gives such areas the clicks meant for dialogs above
            // them (1.27: Properties and Settings could not be clicked).
            <div className="flex h-full items-center justify-center text-[13px]" style={{ color: 'var(--text-3)', background: 'var(--pane)' }}>
              {connectionStats(allNodes, L)}
            </div>
          )
        )}
        {tabs
          .filter((t) => t.kind !== 'home')
          .map((t) => (
            <div key={t.id} className="absolute inset-0" style={{ display: t.id === activeTab ? 'block' : 'none' }}>
              {t.kind === 'ssh' ? (
                <TerminalView tab={t} active={t.id === activeTab} />
              ) : t.kind === 'files' ? (
                <FilesView tab={t} active={t.id === activeTab} />
              ) : (
                <RdpView tab={t} active={t.id === activeTab} />
              )}
            </div>
          ))}
      </div>
    </main>
  )
}

function HomeView() {
  const nodes = useStore((s) => s.nodes)
  const query = useStore((s) => s.query)
  const { setQuery, select, openEditor, connectNode } = useStore.getState()
  const iconColor = useIconColor()
  const L = useT()
  const results = useMemo(() => searchNodes(nodes, query), [nodes, query])
  const inputRef = useRef<HTMLInputElement>(null)

  // Edit → Find (⌘F) on Home: the search field.
  useEffect(() => {
    const onFind = (e: Event) => {
      if ((e as CustomEvent<string>).detail === 'home') inputRef.current?.focus()
    }
    window.addEventListener(FIND_EVENT, onFind)
    return () => window.removeEventListener(FIND_EVENT, onFind)
  }, [])

  const count = (kind: TreeNode['kind']) => nodes.filter((n) => n.kind === kind).length
  const rdp = count('rdp')
  const ssh = count('ssh')
  const ftp = count('ftp')
  const total = rdp + ssh + ftp

  const openResult = (id: string) => {
    const n = nodes.find((x) => x.id === id)
    if (!n) return
    if (n.kind === 'folder') select(n.id)
    else connectNode(n.id)
  }

  return (
    <div className="flex h-full flex-col">
      <div className="scroll-stable-both min-h-0 flex-1 overflow-y-auto">
        <div className="mx-auto max-w-[640px] px-6 pt-10">
          <div className="relative">
            <span className="absolute left-[9px] top-1/2 -translate-y-1/2" style={{ color: 'var(--text-2)' }}>
              <SearchIcon size={15} />
            </span>
            <input
              ref={inputRef}
              value={query}
              onChange={(e) => setQuery(e.target.value)}
              onKeyDown={(e) => {
                if (e.key === 'Escape') setQuery('')
                if (e.key === 'Enter' && results[0]) openResult(results[0].id)
              }}
              placeholder={L.home.search}
              className="mac-field w-full !h-[30px] !pl-[30px] !text-[14px]"
            />
          </div>

          {query.trim() ? (
            <div className="mt-4">
              {results.length === 0 && (
                <div className="py-6 text-center" style={{ color: 'var(--text-2)' }}>
                  {L.home.nothingFound}
                </div>
              )}
              {results.map((n) => {
                const path = ancestry(nodes, n.id)
                  .slice(0, -1)
                  .map((a) => a.name)
                  .join(' › ')
                const sub = [n.kind !== 'folder' ? n.host : null, path].filter(Boolean).join(' — ')
                return (
                  <div
                    key={n.id}
                    onClick={(e) => {
                      select(n.id)
                      // Every second click in a row opens (quick repeated double clicks aren't lost).
                      if (e.detail >= 2 && e.detail % 2 === 0) openResult(n.id)
                    }}
                    className="flex items-center gap-3 rounded-[6px] px-3 py-[6px] hover:bg-[var(--hover)]"
                  >
                    <NodeIcon kind={n.kind} size={18} color={iconColor(n.kind)} />
                    <div className="min-w-0 flex-1">
                      <div className="truncate">{n.name || L.common.unnamed}</div>
                      <div className="truncate text-[11px]" style={{ color: 'var(--text-2)' }}>
                        {sub}
                      </div>
                    </div>
                  </div>
                )
              })}
            </div>
          ) : (
            <div className="mt-10 text-center" style={{ color: 'var(--text-2)' }}>
              {total === 0
                ? L.home.noConnections
                : [
                    L.home.total(total),
                    `RDP ${rdp}`,
                    `SSH ${ssh}`,
                    ...(ftp ? [`${L.settings.typeNames.ftp} ${ftp}`] : []),
                    L.home.folders(count('folder'))
                  ].join('  ·  ')}
            </div>
          )}
        </div>
      </div>
      <HomeStatus />
    </div>
  )
}

/**
 * Small grey line at the bottom of Home: last backup, version, VPN. Nothing runs in the background:
 * the backup state is read when Home opens and when main reports a backup.
 */
function HomeStatus() {
  const L = useT()
  const lang = useStore((s) => s.settings.language)
  const backupEnabled = useStore((s) => s.settings.backupEnabled)
  const appInfo = useStore((s) => s.appInfo)
  const update = useStore((s) => s.updateInfo)
  const activeVpns = useStore((s) => s.activeVpns)
  const nodes = useStore((s) => s.nodes)
  const [backup, setBackup] = useState<BackupStatus | null>(null)

  useEffect(() => {
    const load = () => void window.orkestro.backups.status().then(setBackup)
    load()
    return window.orkestro.backups.onChanged(load)
  }, [backupEnabled])

  // VPN is shown only when some folder or connection uses one.
  const usesVpn = useMemo(() => nodes.some((n) => (n.kind === 'folder' ? !!n.vpn : n.vpnMode === 'custom' && !!n.vpn)), [nodes])

  const parts: ReactNode[] = []
  if (backup) {
    if (!backup.enabled) parts.push(L.home.backupOff)
    else if (backup.error)
      parts.push(
        <button
          key="backup"
          className="no-drag hover:underline"
          style={{ color: 'var(--warn)' }}
          onClick={() => useStore.getState().setSettingsOpen(true, 'security')}
        >
          ⚠ {L.home.backupFailed(L.home.backupWhy[backup.error])}
        </button>
      )
    else parts.push(backup.last ? L.home.backupAt(formatWhen(backup.last, lang, L)) : L.home.backupNone)
  }
  if (update?.newer && update.latest && update.url) {
    const url = update.download ?? update.url
    parts.push(
      <button
        key="update"
        className="hover:underline"
        style={{ color: 'var(--accent)' }}
        onClick={() => void window.orkestro.app.openExternal(url)}
      >
        {L.home.updateAvailable(update.latest)}
      </button>
    )
  } else if (appInfo) parts.push(update?.ok ? L.home.latest(appInfo.version) : L.home.version(appInfo.version))
  if (usesVpn)
    parts.push(
      activeVpns.length ? (
        <span key="vpn">
          VPN: <span style={{ color: 'var(--live)' }}>{L.home.vpnOn(activeVpns.join(', '))}</span>
        </span>
      ) : (
        L.home.vpnOff
      )
    )

  return (
    <div
      className="flex shrink-0 flex-wrap items-center justify-center gap-x-2 px-4 py-[7px] text-[11px]"
      style={{ color: 'var(--text-3)', borderTop: '1px solid var(--separator)' }}
    >
      {parts.map((p, i) => (
        <Fragment key={i}>
          {i > 0 && <span>·</span>}
          {p}
        </Fragment>
      ))}
    </div>
  )
}
