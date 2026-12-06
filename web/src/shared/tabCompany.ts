// The company shown on a tab: the folder the connection lies in (the nearest one). Shown always,
// never, or — out of the box — only where it tells tabs apart: another open tab has the same
// title and comes from another folder.

import type { TreeNode } from './model'

export type TabCompanyMode = 'always' | 'same' | 'never'
export type TabCompanyWidth = 'short' | 'medium' | 'long' | 'full'

/** Widest the company may be on a tab, px; full = as wide as the tab allows. */
export const TAB_COMPANY_WIDTH: Record<TabCompanyWidth, number | null> = { short: 60, medium: 90, long: 140, full: null }

/** "Company (admin)" → "Company": a name ending in ")" loses everything from the first "(". */
export function plainName(name: string): string {
  if (!name.trimEnd().endsWith(')')) return name
  const i = name.indexOf('(')
  const head = i < 0 ? '' : name.slice(0, i).trim()
  return head || name
}

interface TabLike {
  id: string
  nodeId?: string
  title: string
}

/** Tab id → the company to show on it. */
export function tabCompanies(
  tabs: readonly TabLike[],
  nodes: readonly TreeNode[],
  mode: TabCompanyMode,
  plain: boolean
): Map<string, string> {
  const out = new Map<string, string>()
  if (mode === 'never') return out
  const byId = new Map(nodes.map((n) => [n.id, n]))
  const folderOf = (t: TabLike): TreeNode | undefined => {
    const node = t.nodeId ? byId.get(t.nodeId) : undefined
    const parent = node?.parentId ? byId.get(node.parentId) : undefined
    return parent?.kind === 'folder' ? parent : undefined
  }
  const key = (t: TabLike) => t.title.trim().toLocaleLowerCase()
  for (const t of tabs) {
    const folder = folderOf(t)
    if (!folder) continue
    const shown =
      mode === 'always' ||
      tabs.some((o) => o.id !== t.id && key(o) === key(t) && folderOf(o)?.id !== folder.id)
    if (shown) out.set(t.id, plain ? plainName(folder.name) : folder.name)
  }
  return out
}
