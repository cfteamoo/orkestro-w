// Folder/connection tree operations. Pure functions: take a node array, return a new one.

import type { TreeNode, NodeKind, SortMode } from './model'

const KIND_RANK: Record<NodeKind, number> = { folder: 0, rdp: 1, ssh: 2, ftp: 3 }

const collator = new Intl.Collator(undefined, { numeric: true, sensitivity: 'base' })

export function childrenOf(nodes: TreeNode[], parentId: string | null, sort: SortMode): TreeNode[] {
  const list = nodes.filter((n) => n.parentId === parentId)
  if (sort === 'az') {
    return list.sort(
      (a, b) => KIND_RANK[a.kind] - KIND_RANK[b.kind] || collator.compare(a.name, b.name)
    )
  }
  return list.sort((a, b) => a.order - b.order || collator.compare(a.name, b.name))
}

/** All descendants of a node (not the node itself). */
export function descendantIds(nodes: TreeNode[], id: string): Set<string> {
  const out = new Set<string>()
  const stack = [id]
  while (stack.length) {
    const cur = stack.pop()!
    for (const n of nodes) {
      if (n.parentId === cur && !out.has(n.id)) {
        out.add(n.id)
        stack.push(n.id)
      }
    }
  }
  return out
}

export function removeNode(nodes: TreeNode[], id: string): TreeNode[] {
  const gone = descendantIds(nodes, id)
  gone.add(id)
  return nodes.filter((n) => !gone.has(n.id))
}

export function nextOrder(nodes: TreeNode[], parentId: string | null): number {
  let max = -1
  for (const n of nodes) if (n.parentId === parentId && n.order > max) max = n.order
  return max + 1
}

/**
 * Move a node into folder newParentId before node beforeId (or to the end if null).
 * A folder can't be moved into itself or its descendants — then the input array is returned.
 */
export function moveNode(
  nodes: TreeNode[],
  id: string,
  newParentId: string | null,
  beforeId: string | null
): TreeNode[] {
  const node = nodes.find((n) => n.id === id)
  if (!node) return nodes
  if (newParentId === id || (newParentId && descendantIds(nodes, id).has(newParentId))) {
    return nodes
  }
  if (newParentId) {
    const target = nodes.find((n) => n.id === newParentId)
    if (!target || target.kind !== 'folder') return nodes
  }
  const siblings = nodes
    .filter((n) => n.parentId === newParentId && n.id !== id)
    .sort((a, b) => a.order - b.order)
  const idx = beforeId ? siblings.findIndex((n) => n.id === beforeId) : -1
  const ordered = [...siblings]
  ordered.splice(idx < 0 ? ordered.length : idx, 0, { ...node, parentId: newParentId })
  const orderById = new Map(ordered.map((n, i) => [n.id, i]))
  return nodes.map((n) => {
    if (n.id === id) return { ...n, parentId: newParentId, order: orderById.get(id)! }
    const o = orderById.get(n.id)
    return o === undefined ? n : { ...n, order: o }
  })
}

/** Path from the root to the node (inclusive), for breadcrumbs and inheritance. */
export function ancestry(nodes: TreeNode[], id: string): TreeNode[] {
  const byId = new Map(nodes.map((n) => [n.id, n]))
  const out: TreeNode[] = []
  let cur = byId.get(id)
  const seen = new Set<string>()
  while (cur && !seen.has(cur.id)) {
    seen.add(cur.id)
    out.unshift(cur)
    cur = cur.parentId ? byId.get(cur.parentId) : undefined
  }
  return out
}

/**
 * The tree with every collapsed folder above the node opened, so the node can be seen; the same
 * array when nothing had to open.
 */
export function expandTo(nodes: TreeNode[], id: string): TreeNode[] {
  const closed = new Set(
    ancestry(nodes, id)
      .filter((n) => n.id !== id && n.kind === 'folder' && n.collapsed)
      .map((n) => n.id)
  )
  if (closed.size === 0) return nodes
  return nodes.map((n) => (closed.has(n.id) && n.kind === 'folder' ? { ...n, collapsed: false } : n))
}

/**
 * Setting inheritance: connection → folders up the tree → global value.
 * getter returns the node's value, or 'default'/undefined when not set.
 */
export function resolveInherited<T>(
  nodes: TreeNode[],
  id: string,
  getter: (n: TreeNode) => T | 'default' | undefined,
  globalValue: T
): { value: T; source: 'own' | 'folder' | 'global' } {
  const chain = ancestry(nodes, id).reverse()
  for (let i = 0; i < chain.length; i++) {
    const v = getter(chain[i]!)
    if (v !== undefined && v !== 'default') return { value: v, source: i === 0 ? 'own' : 'folder' }
  }
  return { value: globalValue, source: 'global' }
}

export function searchNodes(nodes: TreeNode[], query: string): TreeNode[] {
  const q = query.trim().toLowerCase()
  if (!q) return []
  return nodes.filter((n) => {
    if (n.kind === 'folder') return n.name.toLowerCase().includes(q)
    return (
      n.name.toLowerCase().includes(q) ||
      n.host.toLowerCase().includes(q) ||
      n.username.toLowerCase().includes(q)
    )
  })
}

export function newId(): string {
  return globalThis.crypto.randomUUID()
}
