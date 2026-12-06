// RDM intermediate records → Orkestro tree nodes, merged into the existing tree.
// Folders are created from paths (Group). A password goes:
//   SafePassword (RDM) → decodeRdm → plain text → encryptPlain → Secret (Orkestro).
// Both functions are passed in, so building the structure is testable without encryption.
//
// Importing the same file again does not duplicate anything:
//   - a folder with the same name (case-insensitive) in the same place is reused;
//   - a connection of the same kind with the same name and address in the same folder is updated
//     (username, domain, password, port), everything else of it is kept.

import type { TreeNode, FolderNode, RdpNode, SshNode, FtpNode, Secret, ConnectionNode } from '../model'
import { FTP_PORT } from '../model'
import { newId } from '../tree'
import type { ImportedConnection, ParsedRdm } from './parse'

export interface BuildOptions {
  /** Decode an RDM password to plain text (the key depends on the entry type). null if not possible. */
  decodeRdm: (safePassword: string, kind: 'rdp' | 'ssh') => string | null
  /** Encrypt plain text into the Orkestro vault format. */
  encryptPlain: (plaintext: string) => Secret
  /** The current tree to merge into (default: empty). */
  existing?: TreeNode[]
  /** Put imported nodes into this folder (id) or at the root (null). */
  targetParentId?: string | null
}

export interface BuildResult {
  /** The whole tree after the import (existing nodes, updated ones and new ones). */
  nodes: TreeNode[]
  /** Folders created. */
  folders: number
  /** Connections added. */
  rdp: number
  ssh: number
  ftp: number
  /** Existing connections updated. */
  updated: number
  /** Passwords that could not be decoded. */
  passwordsFailed: number
  passwordsImported: number
}

const same = (a: string, b: string) => a.trim().toLowerCase() === b.trim().toLowerCase()

export function buildNodes(parsed: ParsedRdm, opts: BuildOptions): BuildResult {
  const { decodeRdm, encryptPlain, targetParentId = null } = opts
  const nodes: TreeNode[] = [...(opts.existing ?? [])]
  const res: BuildResult = { nodes, folders: 0, rdp: 0, ssh: 0, ftp: 0, updated: 0, passwordsFailed: 0, passwordsImported: 0 }

  const nextOrder = (parentId: string | null): number => {
    let max = -1
    for (const n of nodes) if (n.parentId === parentId && n.order > max) max = n.order
    return max + 1
  }

  /** Folder id for a path under the target, reusing folders with the same name, creating the rest. */
  const ensureFolder = (segments: string[]): string | null => {
    let parentId: string | null = targetParentId
    for (const name of segments) {
      const found = nodes.find((n) => n.kind === 'folder' && n.parentId === parentId && same(n.name, name))
      if (found) {
        parentId = found.id
        continue
      }
      const folder: FolderNode = { id: newId(), kind: 'folder', name, parentId, order: nextOrder(parentId) }
      nodes.push(folder)
      res.folders++
      parentId = folder.id
    }
    return parentId
  }

  const makePassword = (c: ImportedConnection): Secret | null => {
    if (c.kind === 'folder') return null
    if (c.plainPassword !== undefined) {
      res.passwordsImported++
      return encryptPlain(c.plainPassword)
    }
    if (!c.safePassword) return null
    if (c.kind === 'ftp') return null
    const plain = decodeRdm(c.safePassword, c.kind)
    if (plain === null) {
      res.passwordsFailed++
      return null
    }
    res.passwordsImported++
    return encryptPlain(plain)
  }

  for (const c of parsed.connections) {
    if (c.kind === 'folder') {
      const id = ensureFolder([...c.parentPath, c.name])
      // Settings of the folder (VPN, graphics) from another Orkestro.
      if (c.extra && id) {
        const i = nodes.findIndex((n) => n.id === id)
        nodes[i] = { ...nodes[i]!, ...c.extra } as FolderNode
      }
      continue
    }
    const parentId = ensureFolder(c.parentPath)
    const password = makePassword(c)
    const host = c.host ?? ''

    const idx = nodes.findIndex(
      (n) => n.kind === c.kind && n.parentId === parentId && same(n.name, c.name) && same((n as ConnectionNode).host, host)
    )
    if (idx >= 0) {
      const old = nodes[idx] as ConnectionNode
      const upd = {
        ...old,
        ...(c.extra ?? {}),
        username: c.username ?? '',
        port: c.port ?? old.port,
        password: password ?? old.password,
        foreign: { ...(old.foreign ?? {}), rdm: c.raw }
      } as ConnectionNode
      if (upd.kind === 'rdp') upd.domain = c.domain ?? ''
      nodes[idx] = upd
      res.updated++
      continue
    }

    const base = {
      ...(c.extra ?? {}),
      id: newId(),
      name: c.name,
      parentId,
      order: nextOrder(parentId),
      host,
      username: c.username ?? '',
      password,
      foreign: { rdm: c.raw }
    }
    if (c.kind === 'rdp') {
      nodes.push({ ...base, kind: 'rdp', port: c.port ?? 3389, domain: c.domain ?? '' } as RdpNode)
      res.rdp++
    } else if (c.kind === 'ftp') {
      nodes.push({ encryption: 'explicit', ...base, kind: 'ftp', port: c.port ?? FTP_PORT } as FtpNode)
      res.ftp++
    } else {
      nodes.push({ ...base, kind: 'ssh', port: c.port ?? 22 } as SshNode)
      res.ssh++
    }
  }

  return res
}

// ---- choosing folders of a file ----

/** Folder paths in a parsed file (including folders only implied by connection paths). */
export function fileFolders(parsed: ParsedRdm): string[][] {
  const keys = new Set<string>()
  const out: string[][] = []
  const add = (path: string[]) => {
    for (let i = 1; i <= path.length; i++) {
      const p = path.slice(0, i)
      const k = p.join('\u0000')
      if (!keys.has(k)) {
        keys.add(k)
        out.push(p)
      }
    }
  }
  for (const c of parsed.connections) add(c.kind === 'folder' ? [...c.parentPath, c.name] : c.parentPath)
  return out
}

/**
 * Keep only the checked folders of a file (paths joined with '\u0000'). A connection is kept when
 * its folder is checked. Paths are cut at the nearest unchecked folder, so a checked folder whose
 * parent is not checked becomes a top-level folder of the import.
 */
export function selectFolders(parsed: ParsedRdm, checked: Set<string>): ParsedRdm {
  const key = (p: string[]) => p.join('\u0000')
  const cut = (path: string[]): string[] => {
    let start = path.length
    while (start > 0 && checked.has(key(path.slice(0, start)))) start--
    return path.slice(start)
  }
  const connections = parsed.connections.flatMap((c) => {
    const own = c.kind === 'folder' ? [...c.parentPath, c.name] : c.parentPath
    if (own.length === 0 || !checked.has(key(own))) return []
    const kept = cut(own)
    return [{ ...c, parentPath: c.kind === 'folder' ? kept.slice(0, -1) : kept }]
  })
  return { ...parsed, connections }
}
