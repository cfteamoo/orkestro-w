// Orkestro tree nodes → Remote Desktop Manager file (.rdm).
// Foreign fields kept on import (foreign.rdm) are written back as-is; Orkestro only
// overwrites what it manages (address, username, password, folder path).
// Password: Secret (Orkestro) → decryptVault → plain text → encodeRdm → SafePassword.

import { XMLBuilder } from 'fast-xml-parser'
import type { TreeNode, Secret, FtpNode } from '../model'
import { ancestry, childrenOf } from '../tree'

export interface ExportOptions {
  decryptVault: (secret: Secret) => string
  /** Plain text → RDM SafePassword (the key depends on the entry type). null = don't write it. */
  encodeRdm: (plaintext: string, kind: 'rdp' | 'ssh') => string | null
  /** DatabaseID to write — from the original file when it was imported. */
  databaseId?: string
  /**
   * Only these folders (ids) with the connections directly in them; undefined = the whole tree.
   * A folder whose parent is not exported becomes a top-level folder in the file.
   */
  folders?: Set<string>
}

const builder = new XMLBuilder({
  format: true,
  indentBy: '  ',
  suppressEmptyNode: false,
  processEntities: true
})

function groupPath(nodes: TreeNode[], node: TreeNode, included?: Set<string>): string {
  // For a connection: the parent folders' path; for a folder: including itself.
  const chain = ancestry(nodes, node.id)
  let folders = node.kind === 'folder' ? chain : chain.slice(0, -1)
  // Exporting part of the tree: the path starts at the nearest folder that is not exported.
  if (included) {
    let start = folders.length
    while (start > 0 && included.has(folders[start - 1]!.id)) start--
    folders = folders.slice(start)
  }
  return folders.map((n) => n.name).join('\\')
}

function connectionObject(nodes: TreeNode[], node: Exclude<TreeNode, FtpNode>, opts: ExportOptions): Record<string, unknown> {
  const raw = (node.kind !== 'folder' && node.foreign?.rdm) as Record<string, unknown> | undefined
  const base: Record<string, unknown> = raw ? { ...raw } : {}
  // MetaInformation (with password history) is not written back — just dropped.
  delete base.MetaInformation

  base.Name = node.name
  base.Group = groupPath(nodes, node, opts.folders)

  if (node.kind === 'folder') {
    base.ConnectionType = 'Group'
    delete base.RDP
    delete base.Terminal
    delete base.Url
    return base
  }

  const safe = node.password ? (opts.encodeRdm(opts.decryptVault(node.password), node.kind) ?? undefined) : undefined

  if (node.kind === 'rdp') {
    base.ConnectionType = (raw?.ConnectionType as string) ?? 'RDPConfigured'
    base.Url = node.port && node.port !== 3389 ? `${node.host}:${node.port}` : node.host
    const rdp = { ...((raw?.RDP as Record<string, unknown>) ?? {}) }
    // RDM keeps the domain in its own field.
    rdp.UserName = node.username
    if (node.domain) rdp.Domain = node.domain
    else delete rdp.Domain
    if (safe !== undefined) rdp.SafePassword = safe
    else delete rdp.SafePassword
    base.RDP = rdp
  } else {
    base.ConnectionType = (raw?.ConnectionType as string) ?? 'SSHShell'
    const term = { ...((raw?.Terminal as Record<string, unknown>) ?? {}) }
    term.Host = node.host
    if (node.port && node.port !== 22) term.Port = node.port
    term.Username = node.username
    if (safe !== undefined) term.SafePassword = safe
    else delete term.SafePassword
    base.Terminal = term
  }
  return base
}

/** Nodes in tree order (folders before their contents) so RDM sees folders first. */
function ordered(nodes: TreeNode[]): TreeNode[] {
  const out: TreeNode[] = []
  const walk = (parentId: string | null) => {
    for (const n of childrenOf(nodes, parentId, 'az')) {
      out.push(n)
      if (n.kind === 'folder') walk(n.id)
    }
  }
  walk(null)
  return out
}

export function exportRdm(nodes: TreeNode[], opts: ExportOptions): string {
  const sel = opts.folders
  // RDM's FTP entries use their own format, not known here: FTP connections are not exported to .rdm.
  const picked = ordered(nodes).filter(
    (n): n is Exclude<TreeNode, FtpNode> =>
      n.kind !== 'ftp' && (!sel ? true : n.kind === 'folder' ? sel.has(n.id) : n.parentId !== null && sel.has(n.parentId))
  )
  const list = picked.map((n) => connectionObject(nodes, n, opts))
  const doc = {
    '?xml': { '@_version': '1.0', '@_encoding': 'utf-8' },
    RDMExport: {
      Connections: { Connection: list },
      DatabaseID: opts.databaseId ?? crypto.randomUUID(),
      Version: '2'
    }
  }
  // XMLBuilder doesn't emit the declaration from a '?xml' object here;
  // add it by hand for RDM compatibility.
  const body = builder.build({ RDMExport: doc.RDMExport })
  return `<?xml version="1.0" encoding="utf-8"?>\n${body}`
}
