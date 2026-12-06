// "Share with another Orkestro": the part of the tree that goes into an .orkestro-share file,
// and back into import records. The file itself is encrypted with the sender's password
// (see src/main/share.ts); inside it, passwords are plain text.

import type { TreeNode, Secret } from './model'
import { ancestry } from './tree'
import type { ParsedRdm, ImportedConnection } from './rdm/parse'

export interface ShareEntry {
  kind: 'folder' | 'rdp' | 'ssh' | 'ftp'
  /** Folder path above the entry, starting at the first exported folder. */
  path: string[]
  name: string
  host?: string
  port?: number
  username?: string
  domain?: string
  password?: string
  /** Every other setting (VPN, graphics, High DPI, keys, terminal theme…). */
  extra: Record<string, unknown>
}

const BASE_KEYS = new Set(['id', 'kind', 'name', 'parentId', 'order', 'host', 'port', 'username', 'domain', 'password', 'collapsed'])

function extraOf(n: TreeNode): Record<string, unknown> {
  const out: Record<string, unknown> = {}
  for (const [k, v] of Object.entries(n)) if (!BASE_KEYS.has(k) && v !== undefined) out[k] = v
  return out
}

/**
 * Entries for the whole tree (folderIds = null) or for these folders and the connections in them.
 * A folder whose parent is not exported starts at the top.
 */
export function toShareEntries(
  nodes: TreeNode[],
  folderIds: string[] | null,
  decrypt: (s: Secret) => string
): ShareEntry[] {
  const sel = folderIds ? new Set(folderIds) : null
  const picked = nodes.filter((n) =>
    !sel ? true : n.kind === 'folder' ? sel.has(n.id) : n.parentId !== null && sel.has(n.parentId)
  )
  const pathOf = (n: TreeNode): string[] => {
    let chain = ancestry(nodes, n.id).slice(0, -1) // folders above
    if (sel) {
      let start = chain.length
      while (start > 0 && sel.has(chain[start - 1]!.id)) start--
      chain = chain.slice(start)
    }
    return chain.map((f) => f.name)
  }
  // Folders before their contents, parents before children.
  const depth = (n: TreeNode) => ancestry(nodes, n.id).length
  return picked
    .sort((a, b) => (a.kind === 'folder' ? 0 : 1) - (b.kind === 'folder' ? 0 : 1) || depth(a) - depth(b))
    .map((n) => {
      const e: ShareEntry = { kind: n.kind, path: pathOf(n), name: n.name, extra: extraOf(n) }
      if (n.kind !== 'folder') {
        e.host = n.host
        e.port = n.port
        e.username = n.username
        if (n.kind === 'rdp') e.domain = n.domain
        if (n.password) e.password = decrypt(n.password)
      }
      return e
    })
}

/** Entries → import records (the same path as .rdm: folders merge, connections update). */
export function shareToParsed(entries: ShareEntry[]): ParsedRdm {
  const connections: ImportedConnection[] = entries.map((e) => ({
    kind: e.kind,
    parentPath: e.path,
    name: e.name,
    host: e.host,
    port: e.port,
    username: e.username,
    domain: e.domain,
    safePassword: null,
    plainPassword: e.password,
    raw: ((e.extra.foreign as { rdm?: Record<string, unknown> } | undefined)?.rdm ?? {}) as Record<string, unknown>,
    extra: e.extra
  }))
  return { connections, root: {}, skipped: [] }
}
