// window.orkestro for the Windows app: the same API as Orkestro Classic's preload, served by the
// app around this page (C#: vault, backups, SSH, Remote Desktop) through ./host. Imported first,
// before the interface itself.

import type { OrkestroApi, VaultInfo, VaultState, FilesResult } from '@shared/ipc'
import type { Settings, TreeNode } from '@shared/model'
import { call, send, on, setLang, tr, IS_SETTINGS_WINDOW } from './host'
import { migrateNodes, migrateSettings } from './migrate'
import { popupMenu, installShortcuts } from './menu'
import { installWindow } from './window'
import * as rdm from './rdm'
import { installTooltips } from './tooltips'
import './native.css'

const none = () => () => {}

/** Files (FTP/SFTP) are not in this version yet: every call says so. */
function filesNotYet<T>(): Promise<FilesResult<T>> {
  return Promise.resolve({ ok: false, error: tr('@native.filesNotYet') })
}

async function vaultState(): Promise<VaultState> {
  const st = await call<{ nodes: TreeNode[]; settings: Partial<Settings> }>('vault.state')
  const settings = migrateSettings(st.settings)
  setLang(settings.language)
  return { nodes: migrateNodes(st.nodes, settings.rdpHighDpi), settings }
}

const api: OrkestroApi = {
  app: {
    info: () => call('app.info'),
    accentColor: () => call('app.accent'),
    openExternal: async (url) => {
      if (typeof url === 'string' && /^https?:\/\//i.test(url)) await call('app.openExternal', url)
    },
    showVaultInFinder: () => call('app.showVault'),
    copyText: (text) => call('app.copyText', String(text ?? '')),
    onMenu: (cb) => on('app.menu', cb),
    onAccentChange: (cb) => on('app.accent', cb),
    onFullScreen: (cb) => on('app.fullScreenChanged', cb),
    pickApp: () => call('app.pickApp'),
    pickFolder: () => call('app.pickFolder'),
    keysToMenu: () => {},
    popupMenu: (x, y) => void popupMenu(x, y),
    dialogShown: (open) => send('app.dialog', !!open),
    tabBarColor: (color) => send('app.tabBarColor', color)
  },
  vault: {
    open: async () => {
      try {
        const info = await call<VaultInfo & { language?: string }>('vault.open')
        setLang(info.language)
        return info
      } finally {
        // The window is shown once the page has drawn itself (no empty window at start).
        requestAnimationFrame(() => requestAnimationFrame(() => send('app.ready')))
      }
    },
    unlock: (pw) => call('vault.unlock', pw),
    state: vaultState,
    saveNodes: (nodes) => call('vault.saveNodes', nodes),
    saveSettings: (settings) => {
      setLang(settings.language)
      return call('vault.saveSettings', settings)
    },
    encrypt: (pt) => call('vault.encrypt', pt),
    copyPassword: (nodeId, sessionId) => call('vault.copyPassword', nodeId, sessionId ?? null),
    reveal: (secret) => call('vault.reveal', secret),
    enableMasterPassword: (pw) => call('vault.enableMaster', pw),
    disableMasterPassword: () => call('vault.disableMaster'),
    changeMasterPassword: (current, pw) => call('vault.changeMaster', current, pw),
    onReloaded: (cb) => on('vault.reloaded', cb)
  },
  updates: {
    check: () => call('updates.check')
  },
  trust: {
    get: (kind, host, port) => call('trust.get', kind, String(host), Number(port)),
    forget: (kind, host, port) => call('trust.forget', kind, String(host), Number(port)),
    answer: (sessionId, accept, remember) => send('trust.answer', sessionId, !!accept, !!remember),
    onAsk: (cb) => on('trust.ask', cb)
  },
  rdm: {
    pick: () => rdm.pick(),
    import: (token, target, checked) => rdm.importPicked(token, target, checked),
    export: (folderIds, name) => rdm.exportRdmFile(folderIds, name),
    unlockShare: (token, password) => rdm.unlockShare(token, password),
    exportShare: (folderIds, password, name) => rdm.exportShareFile(folderIds, password, name)
  },
  ssh: {
    open: (req) => call('ssh.open', req),
    input: (sessionId, data) => send('ssh.input', sessionId, data),
    resize: (sessionId, cols, rows) => send('ssh.resize', sessionId, cols, rows),
    close: (sessionId) => send('ssh.close', sessionId),
    onData: (cb) => on('ssh.data', cb),
    onStatus: (cb) => on('ssh.status', cb)
  },
  files: {
    open: () => filesNotYet(),
    list: () => filesNotYet(),
    mkdir: () => filesNotYet(),
    rename: () => filesNotYet(),
    remove: () => filesNotYet(),
    chmod: () => filesNotYet(),
    download: () => filesNotYet(),
    upload: () => filesNotYet(),
    pickLocal: () => Promise.resolve([]),
    openFile: () => filesNotYet(),
    cancel: () => {},
    close: () => {},
    showInFinder: () => {},
    pathForFile: () => '',
    onTransfer: none,
    onStatus: none
  },
  vpn: {
    list: () => Promise.resolve([]),
    disconnect: () => Promise.resolve(),
    refresh: () => Promise.resolve(),
    onStep: none,
    onActive: none
  },
  backups: {
    list: () => call('backups.list'),
    now: () => call('backups.now'),
    restore: (name) => call('backups.restore', name),
    showInFinder: () => call('backups.show'),
    status: () => call('backups.status'),
    onChanged: (cb) => on('backups.changed', cb)
  },
  rdp: {
    open: (req) => call('rdp.open', req),
    // The picture is Windows' own client: mouse and keys go to it directly.
    mouse: () => {},
    key: () => {},
    unicode: () => {},
    syncLocks: () => {},
    xmouse: () => {},
    wheel: () => {},
    resize: () => {},
    focus: (sessionId, focused) => send('rdp.focus', sessionId, !!focused),
    close: (sessionId) => send('rdp.close', sessionId),
    onFrame: none,
    onStatus: (cb) => on('rdp.status', cb),
    onInfo: (cb) => on('rdp.info', cb),
    onCursor: none,
    filesDownload: () => {},
    filesDismiss: () => {},
    onFiles: none,
    place: (sessionId, rect) => send('rdp.place', sessionId, rect),
    sendCad: (sessionId) => send('rdp.sendCad', sessionId)
  }
}

window.orkestro = api
document.documentElement.classList.add('native')
installWindow()
// The settings window has no tabs or tree: the app's shortcuts belong to the main window.
if (!IS_SETTINGS_WINDOW) installShortcuts()
installTooltips()
// Windows 11: the window's Mica background shows through the sidebar and the tab bar.
void call<{ mica: boolean }>('app.window')
  .then((w) => document.documentElement.classList.toggle('mica', !!w.mica))
  .catch(() => undefined)
