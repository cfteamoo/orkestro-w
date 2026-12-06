// Settings and connections as Orkestro Classic reads them (its vault/format.ts): every setting the
// file doesn't have yet gets its default, and the few old ones are converted. The Windows app keeps
// the file's JSON as it is; the interface sees it the way Classic would.

import { migrateThemeColors } from '@shared/theme'
import { type TreeNode, type Settings, type ToolbarButton, DEFAULT_SETTINGS, TOOLBAR_ADDED, TOOLBAR_VERSION } from '@shared/model'

export function migrateSettings(saved: Partial<Settings> | null | undefined): Settings {
  const savedSettings = saved ?? {}
  const settings: Settings = {
    ...DEFAULT_SETTINGS,
    ...savedSettings,
    rdpPerf: { ...DEFAULT_SETTINGS.rdpPerf, ...(savedSettings.rdpPerf ?? {}) },
    rdpMods: { ...DEFAULT_SETTINGS.rdpMods, ...(savedSettings.rdpMods ?? {}) },
    typeColors: { ...DEFAULT_SETTINGS.typeColors, ...(savedSettings.typeColors ?? {}) }
  }
  Object.assign(settings, migrateThemeColors(settings))
  if ((settings.toolbarSize as string) === 'small') settings.toolbarSize = 'medium'
  const legacy = savedSettings as Partial<Settings> & { rdpScale?: number }
  if (savedSettings.rdpZoom === undefined && legacy.rdpScale && savedSettings.rdpHighDpi) settings.rdpZoom = legacy.rdpScale / 2
  delete (settings as { rdpScale?: number }).rdpScale
  if (savedSettings.listRowHeight === undefined && savedSettings.density === 'regular') settings.listRowHeight = 28
  delete (settings as { sshCmdKey?: unknown }).sshCmdKey
  const savedVersion = savedSettings.toolbarVersion ?? 1
  if (savedSettings.toolbar && savedVersion < TOOLBAR_VERSION) {
    const added: ToolbarButton[] = []
    for (let v = savedVersion + 1; v <= TOOLBAR_VERSION; v++) added.push(...(TOOLBAR_ADDED[v] ?? []))
    settings.toolbar = [...savedSettings.toolbar, ...added.filter((b) => !savedSettings.toolbar!.includes(b))]
    settings.toolbarVersion = TOOLBAR_VERSION
  }
  return settings
}

export function migrateNodes(nodes: TreeNode[] | null | undefined, globalHighDpi: boolean): TreeNode[] {
  if (!Array.isArray(nodes)) return []
  return nodes.map((n) => {
    if (n.kind === 'ssh' && 'cmdKey' in n) {
      const { cmdKey: _cmdKey, ...rest } = n as TreeNode & { cmdKey?: unknown }
      return rest as TreeNode
    }
    const old = n as TreeNode & { scale?: number }
    if (n.kind !== 'rdp' || old.scale === undefined) return n
    const { scale, ...rest } = old
    const hidpi = n.highDpi === 'on' || (n.highDpi === undefined && globalHighDpi)
    return (hidpi && n.zoom === undefined ? { ...rest, zoom: scale / 2 } : rest) as TreeNode
  })
}
