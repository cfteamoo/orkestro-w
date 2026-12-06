import { useEffect, useState } from 'react'
import { useStore } from './store'
import { useThemeEffect, useChromeEffect } from './theme'
import { Sidebar } from './components/Sidebar'
import { Main } from './components/Main'
import { ConnectionDialog } from './components/ConnectionDialog'
import { SettingsDialog, describeUpdate } from './components/SettingsDialog'
import { Modal } from './components/ui'
import { confirmDelete } from './components/Tree'
import { ConnectionInfoDialog } from './components/ConnectionInfo'
import { sendCtrlAltDel } from './components/RdpView'
import { RdmImportDialog, RdmExportDialog } from './components/RdmDialogs'
import { FolderDialog } from './components/FolderDialog'
import { FileTransfer } from './components/FileTransfer'
import { FIND_EVENT } from './components/Terminal'
import { DEFAULT_SETTINGS } from '@shared/model'
import type { ConnectionNode, FolderNode } from '@shared/model'
import { tr, useT } from './i18n'
import { useAltOpensMenu } from './components/WinMenuButton'
import { IS_WIN } from './platform'
import { IS_SETTINGS_WINDOW, on, send } from './native/host'

export function App() {
  useThemeEffect()
  useChromeEffect()
  useAltOpensMenu(IS_WIN)
  const phase = useStore((s) => s.phase)
  const vault = useStore((s) => s.vault)
  const sidebarVisible = useStore((s) => s.sidebarVisible)
  const editing = useStore((s) => s.nodes.find((n) => n.id === s.editingId))
  const settingsOpen = useStore((s) => s.settingsOpen)
  const settingsAsked = useStore((s) => s.settingsAsked)
  const aboutOpen = useStore((s) => s.aboutOpen)
  const importFlow = useStore((s) => s.importFlow)
  const exportFlow = useStore((s) => s.exportFlow)
  const L = useT()
  useEffect(() => {
    if (IS_SETTINGS_WINDOW) send('app.setTitle', L.menu.settings.replace(/[….]+$/, ''))
  }, [L])

  useEffect(() => {
    const st = useStore.getState()
    void st.init()
    st.refreshVpns() // properties dialogs then show the VPN list at once
    // Focus on an ordinary control (a field, a dialog, the tree): ⌘ shortcuts belong to the app
    // again. This also covers a session view removed while it had focus (no blur fires then).
    const onFocusIn = (e: FocusEvent) => {
      const t = e.target
      if (!(t instanceof Element) || !t.closest('[data-session-keys]')) window.orkestro.app.keysToMenu()
    }
    document.addEventListener('focusin', onFocusIn)
    const offAccent = window.orkestro.app.onAccentChange((accent) => useStore.setState({ accent }))
    const offStatus = window.orkestro.ssh.onStatus((e) => useStore.getState().setTabStatus(e))
    const offRdpStatus = window.orkestro.rdp.onStatus((e) => useStore.getState().setTabStatus(e))
    const offRdpInfo = window.orkestro.rdp.onInfo((e) => useStore.getState().setTabInfo(e.sessionId, e.text))
    const offFiles = window.orkestro.rdp.onFiles((e) => useStore.getState().setFileTransfer(e))
    const offVpnStep = window.orkestro.vpn.onStep((e) => useStore.getState().setVpnStep(e.sessionId, e.step))
    const offTrust = window.orkestro.trust.onAsk((e) => useStore.getState().setTrustAsk(e.sessionId, e.request))
    const offVpnActive = window.orkestro.vpn.onActive((activeVpns) => useStore.setState({ activeVpns }))
    void window.orkestro.vpn.refresh() // the VPNs connected before this page loaded
    const offFull = window.orkestro.app.onFullScreen((fullScreen) => useStore.setState({ fullScreen }))
    const offFilesStatus = window.orkestro.files.onStatus((e) => useStore.getState().setTabStatus(e))
    const offFilesJob = window.orkestro.files.onTransfer((e) => useStore.getState().setFileJob(e))
    // Windows app: another program changed the connections file and it was read again.
    // Orkestro for Windows, the settings window: the section asked for, the window's title.
    const offSection = IS_SETTINGS_WINDOW
      ? on<string | null>('settings.section', (section) => useStore.getState().setSettingsOpen(true, section ?? undefined))
      : () => {}
    if (IS_SETTINGS_WINDOW) useStore.getState().setSettingsOpen(true, location.hash.split(':')[1] || undefined)
    const offReloaded = window.orkestro.vault.onReloaded(() => {
      if (useStore.getState().phase !== 'ready') return
      void window.orkestro.vault.state().then((st) => useStore.setState({ nodes: st.nodes, settings: st.settings }))
    })
    const offMenu = window.orkestro.app.onMenu((cmd) => {
      const s = useStore.getState()
      if (s.phase !== 'ready') return
      const sel = s.nodes.find((n) => n.id === s.selectedId)
      switch (cmd) {
        case 'new-folder': return s.addFolder()
        case 'new-rdp': return s.addConnection('rdp')
        case 'new-ssh': return s.addConnection('ssh')
        case 'new-ftp': return s.addConnection('ftp')
        case 'settings': return s.setSettingsOpen(true)
        case 'about': return s.setAboutOpen(true)
        case 'toggle-sidebar': return s.toggleSidebar()
        case 'toggle-home': return s.toggleHome()
        case 'close-tab': return s.activeTab !== 'home' && s.closeTab(s.activeTab)
        case 'find': return void window.dispatchEvent(new CustomEvent(FIND_EVENT, { detail: s.activeTab }))
        case 'font-bigger': return s.updateSettings({ sshFontSize: Math.min(32, s.settings.sshFontSize + 1) })
        case 'font-smaller': return s.updateSettings({ sshFontSize: Math.max(9, s.settings.sshFontSize - 1) })
        case 'font-reset': return s.updateSettings({ sshFontSize: DEFAULT_SETTINGS.sshFontSize })
        case 'rename': return sel && s.setRenaming(sel.id)
        case 'delete': return sel && confirmDelete(sel, s.nodes) && s.remove(sel.id)
        case 'import-rdm': return void s.importRdm()
        case 'export-rdm': return s.exportRdm()
        case 'export-share': return s.exportShare()
        case 'send-cad': {
          const t = s.tabs.find((x) => x.id === s.activeTab)
          if (t?.kind !== 'rdp' || t.status !== 'ready') return s.showToast(tr().tools.notRdp)
          sendCtrlAltDel(t.id)
          return s.showToast(tr().tools.cadSent)
        }
        case 'check-updates':
          void window.orkestro.updates.check().then((info) => {
            useStore.setState({ updateInfo: info })
            const L = tr()
            if (info.newer && info.url && window.confirm(`${describeUpdate(info, L)}. ${L.app.openDownloadPage}`)) {
              void window.orkestro.app.openExternal(info.download ?? info.url)
            } else if (!info.newer) {
              window.alert(describeUpdate(info, L))
            }
          })
      }
    })
    return () => {
      document.removeEventListener('focusin', onFocusIn)
      offAccent()
      offMenu()
      offStatus()
      offRdpStatus()
      offRdpInfo()
      offFiles()
      offVpnStep()
      offTrust()
      offVpnActive()
      offFull()
      offFilesStatus()
      offFilesJob()
      offReloaded()
      offSection()
    }
  }, [])

  // Quiet update check on launch.
  const checkUpdates = useStore((s) => s.settings.checkUpdates)
  const [updateNote, setUpdateNote] = useState<{ latest: string; url: string } | null>(null)
  useEffect(() => {
    if (phase !== 'ready' || !checkUpdates || IS_SETTINGS_WINDOW) return
    void window.orkestro.updates.check().then((info) => {
      useStore.setState({ updateInfo: info })
      if (info.newer && info.latest && info.url) setUpdateNote({ latest: info.latest, url: info.download ?? info.url })
    })
  }, [phase, checkUpdates])

  if (phase === 'loading') return <div className="drag h-full" />
  if (phase === 'locked') return <UnlockScreen />
  if (phase === 'error')
    return (
      <div className="drag flex h-full items-center justify-center p-10">
        <div className="no-drag max-w-[460px] text-center">
          <div className="mb-2 text-[15px] font-semibold">{L.app.openFailed}</div>
          <div className="mb-4" style={{ color: 'var(--text-2)' }}>{vault?.error}</div>
          <div className="text-[11px]" style={{ color: 'var(--text-3)' }}>{vault?.path}</div>
        </div>
      </div>
    )

  const updateBanner = updateNote ? (

          <div className="flex items-center justify-between gap-3 px-4 py-2 text-[12px]" style={{ background: 'var(--sel-unfocused)' }}>
            <span>{L.app.updateAvailable(updateNote.latest)}</span>
            <span className="flex gap-2">
              <button className="mac-button primary" onClick={() => window.orkestro.app.openExternal(updateNote.url)}>{L.common.download}</button>
              <button className="mac-button" onClick={() => setUpdateNote(null)}>{L.common.later}</button>
            </span>
          </div>
  ) : null

  return (
    <div className="flex h-full">
      {IS_SETTINGS_WINDOW ? (
        // Orkestro for Windows: the settings window shows only the settings.
        <div className="min-w-0 flex-1">
          <SettingsDialog key={settingsAsked} windowed />
        </div>
      ) : (
        <>
          {sidebarVisible && <Sidebar />}
          <div className="flex min-w-0 flex-1 flex-col">
            {/* Windows: the top row is the tab bar, with Windows' own buttons over its right end; the
                update note goes under it (Main), so its buttons are never under Windows' buttons. */}
            {!IS_WIN && updateBanner}
            <Main below={IS_WIN ? updateBanner : null} />
          </div>
        </>
      )}
      {editing && editing.kind !== 'folder' && <ConnectionDialog key={editing.id} node={editing as ConnectionNode} />}
      {editing && editing.kind === 'folder' && <FolderDialog key={editing.id} node={editing as FolderNode} />}
      {settingsOpen && !IS_SETTINGS_WINDOW && <SettingsDialog />}
      {aboutOpen && <AboutDialog />}
      <NoticeDialog />
      <ConnectPrompt />
      <Notifications />
      <ConnectionInfoDialog />
      {importFlow && <RdmImportDialog key={`${importFlow.picked.token}-${!!importFlow.picked.needPassword}`} />}
      {exportFlow && <RdmExportDialog />}
    </div>
  )
}

function ConnectPrompt() {
  const pc = useStore((s) => s.pendingConnect)
  const L = useT()
  const [username, setUsername] = useState('')
  const [domain, setDomain] = useState('')
  const [password, setPassword] = useState('')
  useEffect(() => {
    setUsername(pc?.username ?? '')
    setDomain(pc?.domain ?? '')
    setPassword('')
  }, [pc])
  if (!pc) return null
  return (
    <Modal width={400} onClose={() => useStore.getState().cancelConnect()}>
      <form
        className="px-6 pb-5 pt-6"
        onSubmit={(e) => {
          e.preventDefault()
          useStore.getState().connectWith(username, password, domain)
        }}
      >
        <div className="mb-3 text-[15px] font-semibold">{pc.name}</div>
        <p className="mb-3 text-[12px]" style={{ color: 'var(--text-2)' }}>
          {L.prompt.note}
        </p>
        {/* Labels on the left; saved values filled in; the cursor goes to the first empty field. */}
        <div className="grid grid-cols-[auto_1fr] items-center gap-x-3 gap-y-2">
          <label className="text-[12px]" style={{ color: 'var(--text-2)' }}>
            {L.prompt.username}
          </label>
          <input autoFocus={!pc.username} className="mac-field w-full" value={username} onChange={(e) => setUsername(e.target.value)} />
          {pc.needPassword && (
            <>
              <label className="text-[12px]" style={{ color: 'var(--text-2)' }}>
                {L.prompt.password}
              </label>
              <input
                autoFocus={!!pc.username}
                type="password"
                className="mac-field w-full"
                value={password}
                onChange={(e) => setPassword(e.target.value)}
              />
            </>
          )}
          {pc.kind === 'rdp' && (
            <>
              <label className="text-[12px]" style={{ color: 'var(--text-2)' }}>
                {L.prompt.domain}
              </label>
              <input
                className="mac-field w-full"
                // DOMAIN\user in the username wins: the domain field is greyed out then.
                disabled={username.includes('\\')}
                value={username.includes('\\') ? username.slice(0, username.indexOf('\\')) : domain}
                onChange={(e) => setDomain(e.target.value)}
              />
            </>
          )}
        </div>
        <div className="mt-3 flex justify-end gap-2">
          <button type="button" className="mac-button" onClick={() => useStore.getState().cancelConnect()}>
            {L.common.cancel}
          </button>
          <button type="submit" className="mac-button primary">
            {L.prompt.connect}
          </button>
        </div>
      </form>
    </Modal>
  )
}

function NoticeDialog() {
  const notice = useStore((s) => s.notice)
  if (!notice) return null
  const color = notice.tone === 'error' ? '#ff3b30' : notice.tone === 'warn' ? '#ff9f0a' : 'var(--accent)'
  return (
    <Modal width={420} onClose={() => useStore.getState().dismissNotice()}>
      <div className="px-6 pb-5 pt-6">
        <div className="mb-2 text-[15px] font-semibold" style={{ color }}>
          {notice.title}
        </div>
        {notice.lines.map((l, i) => (
          <p key={i} className="mb-1 text-[13px]" style={{ color: 'var(--text-2)' }}>
            {l}
          </p>
        ))}
        <div className="mt-4 flex justify-end">
          <button className="mac-button primary" onClick={() => useStore.getState().dismissNotice()}>
            OK
          </button>
        </div>
      </div>
    </Modal>
  )
}

function UnlockScreen() {
  const [pw, setPw] = useState('')
  const [err, setErr] = useState<string | null>(null)
  const [busy, setBusy] = useState(false)
  const L = useT()
  return (
    <div className="drag flex h-full items-center justify-center" style={{ background: 'var(--sidebar)' }}>
      <form
        className="no-drag flex w-[300px] flex-col items-center gap-3"
        onSubmit={async (e) => {
          e.preventDefault()
          setBusy(true)
          setErr(await useStore.getState().unlock(pw))
          setBusy(false)
        }}
      >
        <img src="./icon.png" alt="" className="h-[72px] w-[72px]" onError={(e) => (e.currentTarget.style.display = 'none')} />
        <div className="text-[15px] font-semibold">Orkestro</div>
        <input
          autoFocus
          type="password"
          placeholder={L.app.masterPassword}
          className="mac-field w-full"
          value={pw}
          onChange={(e) => {
            setPw(e.target.value)
            setErr(null)
          }}
        />
        {err && <div className="text-[12px]" style={{ color: '#ff3b30' }}>{err}</div>}
        <button className="mac-button primary w-full" disabled={busy || !pw}>
          {L.app.unlock}
        </button>
      </form>
    </div>
  )
}

function AboutDialog() {
  const info = useStore((s) => s.appInfo)
  const close = () => useStore.getState().setAboutOpen(false)
  const L = useT()
  return (
    <Modal width={320} onClose={close}>
      <div className="flex flex-col items-center gap-1 px-6 pb-5 pt-6 text-center">
        <img src="./icon.png" alt="" className="mb-2 h-[80px] w-[80px]" onError={(e) => (e.currentTarget.style.display = 'none')} />
        <div className="text-[15px] font-semibold">Orkestro</div>
        <div style={{ color: 'var(--text-2)' }}>{L.app.version(info?.version ?? '')}</div>
        <button
          className="mt-2 text-[12px] underline"
          style={{ color: 'var(--accent)' }}
          onClick={() => info && window.orkestro.app.openExternal(info.repoUrl)}
        >
          {info?.repoUrl.replace('https://', '')}
        </button>
        <button className="mac-button mt-4" onClick={close}>
          {L.common.close}
        </button>
      </div>
    </Modal>
  )
}

/**
 * Notifications in the bottom-right corner, 60 px up: clear of a remote Windows taskbar (40 px
 * on Windows 10, 48 on 11). Short messages on top, the active RDP tab's file card below.
 */
function Notifications() {
  const toast = useStore((s) => s.toast)
  const rdpTab = useStore((s) => {
    const t = s.tabs.find((x) => x.id === s.activeTab)
    return t?.kind === 'rdp' ? t.id : null
  })
  return (
    <div className="pointer-events-none fixed bottom-[60px] right-3 z-50 flex w-[320px] flex-col gap-2">
      {toast && (
        <div
          data-native-overlay=""
          className="rounded-[10px] px-3.5 py-[11px] text-[12px] shadow-lg"
          style={{
            background: 'color-mix(in srgb, var(--card) 96%, transparent)',
            border: '0.5px solid var(--card-border)',
            color: 'var(--text)',
            backdropFilter: 'blur(12px)'
          }}
        >
          {toast}
        </div>
      )}
      {rdpTab && <FileTransfer sessionId={rdpTab} />}
    </div>
  )
}
