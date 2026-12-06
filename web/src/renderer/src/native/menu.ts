// The ☰ menu (the window has no menu row, like Chrome) and the app's shortcuts. The menu is
// shown by Windows itself (a real Windows menu, as in Orkestro Classic for Windows); its items
// and texts come from here, so every string stays in the interface's dictionary.

import type { MenuCommand } from '@shared/ipc'
import type { MenuEntry, MenuItem } from '../components/ContextMenu'
import { call, currentStrings, emit, send } from './host'

/** One item of a Windows menu: a command, a submenu or a separator. */
export interface NativeMenuItem {
  id?: string
  label?: string
  /** Shortcut shown at the right ("Ctrl+Shift+N"). */
  accel?: string
  items?: NativeMenuItem[]
  separator?: true
  disabled?: boolean
}

const SEP: NativeMenuItem = { separator: true }

/** Items of the ☰ menu: File's items, then Edit / View / Tools / Help, then Settings and Exit. */
export function menuItems(): NativeMenuItem[] {
  const L = currentStrings()
  const M = L.menu
  const Tr = L.tree
  return [
    {
      label: Tr.add,
      items: [
        { id: 'cmd:new-folder', label: Tr.addFolder },
        SEP,
        { id: 'cmd:new-rdp', label: Tr.addRdp, accel: 'Ctrl+Shift+N' },
        { id: 'cmd:new-ssh', label: Tr.addSsh, accel: 'Ctrl+Alt+Shift+N' },
        { id: 'cmd:new-ftp', label: Tr.addFtp }
      ]
    },
    SEP,
    { id: 'cmd:import-rdm', label: M.importAny },
    { id: 'cmd:export-rdm', label: M.exportRdm },
    { id: 'cmd:export-share', label: M.exportShare },
    SEP,
    { id: 'cmd:close-tab', label: M.closeTab, accel: 'Ctrl+Shift+W' },
    SEP,
    {
      label: M.edit,
      items: [
        { id: 'edit:undo', label: M.undo, accel: 'Ctrl+Z' },
        { id: 'edit:redo', label: M.redo, accel: 'Ctrl+Y' },
        SEP,
        { id: 'edit:cut', label: M.cut, accel: 'Ctrl+X' },
        { id: 'edit:copy', label: M.copy, accel: 'Ctrl+C' },
        { id: 'edit:paste', label: M.paste, accel: 'Ctrl+V' },
        { id: 'edit:selectAll', label: M.selectAll, accel: 'Ctrl+A' },
        SEP,
        { id: 'cmd:find', label: M.find, accel: 'Ctrl+Shift+F' },
        SEP,
        { id: 'cmd:rename', label: M.rename },
        { id: 'cmd:delete', label: M.delete }
      ]
    },
    {
      label: M.view,
      items: [
        { id: 'cmd:toggle-sidebar', label: M.toggleSidebar, accel: 'Ctrl+Shift+S' },
        { id: 'cmd:toggle-home', label: M.toggleHome, accel: 'Ctrl+Shift+H' },
        SEP,
        { id: 'cmd:font-bigger', label: M.fontBigger, accel: 'Ctrl+=' },
        { id: 'cmd:font-smaller', label: M.fontSmaller, accel: 'Ctrl+-' },
        { id: 'cmd:font-reset', label: M.fontReset, accel: 'Ctrl+0' },
        SEP,
        { id: 'app:fullscreen', label: M.fullScreen, accel: 'F11' }
      ]
    },
    { label: M.tools, items: [{ id: 'cmd:send-cad', label: M.sendCad }] },
    {
      label: M.help,
      items: [
        { id: 'cmd:about', label: M.about },
        { id: 'app:github', label: M.github },
        SEP,
        { id: 'app:log', label: M.showLog }
      ]
    },
    SEP,
    { id: 'cmd:settings', label: M.settings, accel: 'Ctrl+,' },
    { id: 'cmd:check-updates', label: M.checkUpdates },
    SEP,
    { id: 'app:exit', label: M.exit, accel: 'Alt+F4' }
  ]
}

/** Run a menu item by its id. */
export async function runMenuItem(id: string): Promise<void> {
  const [kind, name] = id.split(':') as [string, string]
  if (kind === 'cmd') return emit('app.menu', name as MenuCommand)
  if (kind === 'edit') return editCommand(name)
  if (name === 'fullscreen') send('app.fullScreen')
  else if (name === 'github') send('app.github')
  else if (name === 'log') send('app.showLog')
  else if (name === 'exit') send('app.quit')
}

/** Edit menu items work on the focused field (or the terminal), as the keys would. */
async function editCommand(name: string): Promise<void> {
  if (name === 'paste') {
    const text = await call<string>('app.readClipboard').catch(() => '')
    if (text) document.execCommand('insertText', false, text)
    return
  }
  document.execCommand(name)
}

/** Show the ☰ menu at this point of the page (CSS pixels). */
export async function popupMenu(x: number, y: number): Promise<void> {
  const d = window.devicePixelRatio || 1
  const chosen = await call<string | null>('app.popupMenu', { x: Math.round(x * d), y: Math.round(y * d), items: menuItems() }).catch(
    () => null
  )
  if (chosen) await runMenuItem(chosen)
}

/**
 * A context menu of the page (tree, tabs, toolbar…) as a real Windows menu at this point (CSS
 * pixels); the chosen item, or null. alignRight: the point is the menu's right edge.
 */
export async function showNativeMenu(x: number, y: number, entries: MenuEntry[], alignRight: boolean): Promise<MenuItem | null> {
  const byId = new Map<string, MenuItem>()
  const convert = (list: MenuEntry[]): NativeMenuItem[] =>
    list.map((e) => {
      if (e === 'separator') return SEP
      if (e.submenu) return { label: e.label, items: convert(e.submenu), disabled: e.disabled }
      const id = `item:${byId.size}`
      byId.set(id, e)
      return { id, label: e.label, accel: e.shortcut, disabled: e.disabled }
    })
  const items = convert(entries)
  const d = window.devicePixelRatio || 1
  const chosen = await call<string | null>('app.popupMenu', {
    x: Math.round(x * d),
    y: Math.round(y * d),
    alignRight,
    items
  }).catch(() => null)
  return chosen ? (byId.get(chosen) ?? null) : null
}

/** The app's shortcuts (Ctrl+Shift+… like Windows Terminal, so Ctrl+W, Ctrl+F… stay with a terminal). */
const SHORTCUTS: { key: string; ctrl: boolean; shift: boolean; alt: boolean; id: string }[] = [
  { key: 'N', ctrl: true, shift: true, alt: false, id: 'cmd:new-rdp' },
  { key: 'N', ctrl: true, shift: true, alt: true, id: 'cmd:new-ssh' },
  { key: 'W', ctrl: true, shift: true, alt: false, id: 'cmd:close-tab' },
  { key: ',', ctrl: true, shift: false, alt: false, id: 'cmd:settings' },
  { key: 'F', ctrl: true, shift: true, alt: false, id: 'cmd:find' },
  { key: 'S', ctrl: true, shift: true, alt: false, id: 'cmd:toggle-sidebar' },
  { key: 'H', ctrl: true, shift: true, alt: false, id: 'cmd:toggle-home' },
  { key: '=', ctrl: true, shift: false, alt: false, id: 'cmd:font-bigger' },
  { key: '=', ctrl: true, shift: true, alt: false, id: 'cmd:font-bigger' },
  { key: '+', ctrl: true, shift: false, alt: false, id: 'cmd:font-bigger' },
  { key: '-', ctrl: true, shift: false, alt: false, id: 'cmd:font-smaller' },
  { key: '0', ctrl: true, shift: false, alt: false, id: 'cmd:font-reset' },
  { key: 'F11', ctrl: false, shift: false, alt: false, id: 'app:fullscreen' }
]

/** The key of a shortcut: letters by their place on the keyboard (any layout), others by name. */
function keyName(e: KeyboardEvent): string {
  if (/^Key[A-Z]$/.test(e.code)) return e.code.slice(3)
  if (/^Digit\d$/.test(e.code)) return e.code.slice(5)
  if (e.code === 'Equal') return '='
  if (e.code === 'Minus' || e.code === 'NumpadSubtract') return '-'
  if (e.code === 'NumpadAdd') return '+'
  if (e.code === 'Comma') return ','
  return e.key
}

export function installShortcuts(): void {
  window.addEventListener(
    'keydown',
    (e) => {
      const k = keyName(e)
      const hit = SHORTCUTS.find((s) => s.key === k && s.ctrl === e.ctrlKey && s.shift === e.shiftKey && s.alt === e.altKey && !e.metaKey)
      if (!hit) return
      e.preventDefault()
      e.stopPropagation()
      if (e.repeat && !hit.id.startsWith('cmd:font')) return
      void runMenuItem(hit.id)
    },
    true
  )
}
