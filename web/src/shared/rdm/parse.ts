// Remote Desktop Manager (.rdm) parsing: XML with an RDMExport root.
// Produces intermediate records. Passwords (SafePassword) are kept as-is, as strings —
// decoding/encoding lives separately (codec.ts) so structure parsing stays independent.
//
// File structure (from a real RDM 2026.x export):
//   RDMExport > Connections > Connection[]
//   Connection.ConnectionType: 'Group' (folder) | 'RDPConfigured' (RDP) | 'SSHShell' (SSH)
//   Connection.Group: folder path with '\' (a folder's own path; for a connection, its parent's)
//   RDP:  Url (address, port after ':'), RDP/UserName, RDP/SafePassword
//   SSH:  Terminal/Host, Terminal/Username, Terminal/SafePassword, Terminal/ProxyType
//   MetaInformation/PasswordHistory — not imported.

import { XMLParser } from 'fast-xml-parser'

/** 'ftp' comes only from .orkestro-share files (RDM's FTP entries are not imported). */
export type ImportedKind = 'folder' | 'rdp' | 'ssh' | 'ftp'

export interface ImportedConnection {
  kind: ImportedKind
  /** Path of the folder containing the node ('\'-separated); for a folder, its parent's path. */
  parentPath: string[]
  name: string
  host?: string
  port?: number
  username?: string
  domain?: string
  /** Encrypted password in RDM format (base64), as in the file. null = no password. */
  safePassword: string | null
  /** The whole original Connection object — for lossless export back. */
  raw: Record<string, unknown>
  /** Files from another Orkestro: the password in plain text (the file itself is encrypted). */
  plainPassword?: string
  /** Files from another Orkestro: other settings of the folder or connection (VPN, display…). */
  extra?: Record<string, unknown>
}

export interface ParsedRdm {
  connections: ImportedConnection[]
  /** Parsed root — useful on export to keep DatabaseID and the like. */
  root: Record<string, unknown>
  /** Entries of types Orkestro does not support yet (shown after the import). */
  skipped: { name: string; type: string }[]
}

const parser = new XMLParser({
  ignoreAttributes: true,
  parseTagValue: false, // values as strings: address and port are parsed here
  trimValues: true,
  isArray: (name) => name === 'Connection'
})

function str(v: unknown): string | undefined {
  if (v === undefined || v === null) return undefined
  const s = String(v).trim()
  return s === '' ? undefined : s
}

/** RDM '\' path → segments. Empty ones are dropped. */
export function splitGroup(group: string | undefined): string[] {
  if (!group) return []
  return group.split('\\').map((s) => s.trim()).filter(Boolean)
}

function splitHostPort(url: string | undefined): { host?: string; port?: number } {
  const s = str(url)
  if (!s) return {}
  // RDM doesn't use bracketed IPv6; split at the last ':' if a number follows.
  const m = s.match(/^(.*):(\d{1,5})$/)
  if (m) return { host: m[1], port: Number.parseInt(m[2]!, 10) }
  return { host: s }
}

function mapKind(type: string | undefined): ImportedKind | null {
  switch (type) {
    case 'Group':
      return 'folder'
    case 'RDPConfigured':
    case 'RDPWindows':
    case 'RDP':
      return 'rdp'
    case 'SSHShell':
    case 'SSH':
      return 'ssh'
    default:
      return null
  }
}

export function parseRdm(xml: string): ParsedRdm {
  const doc = parser.parse(xml) as Record<string, unknown>
  const root = (doc.RDMExport ?? doc.Connections ?? {}) as Record<string, unknown>
  const connectionsNode = (root.Connections ?? root) as Record<string, unknown>
  const rawList = (connectionsNode.Connection ?? []) as Record<string, unknown>[]

  const connections: ImportedConnection[] = []
  const skipped: { name: string; type: string }[] = []

  for (const c of rawList) {
    const type = str(c.ConnectionType)
    const kind = mapKind(type)
    const name = str(c.Name) ?? ''
    if (!kind) {
      skipped.push({ name, type: type ?? '—' })
      continue
    }

    const group = splitGroup(str(c.Group))
    // A folder's Group is its own path (including its name); the parent drops the last segment.
    const parentPath = kind === 'folder' ? group.slice(0, -1) : group

    let host: string | undefined
    let port: number | undefined
    let username: string | undefined
    let domain: string | undefined
    let safePassword: string | null = null

    if (kind === 'rdp') {
      const hp = splitHostPort(str(c.Url))
      host = hp.host
      port = hp.port ?? 3389
      const rdp = (c.RDP ?? {}) as Record<string, unknown>
      username = str(rdp.UserName)
      domain = str(rdp.Domain)
      safePassword = str(rdp.SafePassword) ?? null
    } else if (kind === 'ssh') {
      const term = (c.Terminal ?? {}) as Record<string, unknown>
      host = str(term.Host)
      port = str(term.Port) ? Number.parseInt(str(term.Port)!, 10) : 22
      username = str(term.Username)
      safePassword = str(term.SafePassword) ?? null
    }

    connections.push({
      kind,
      parentPath,
      name: name || host || type!,
      host,
      port,
      username,
      domain,
      safePassword,
      raw: c
    })
  }

  return { connections, root, skipped }
}
