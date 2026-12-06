// Import and export: .rdm files (Remote Desktop Manager) and .orkestro-share files (another
// Orkestro). The files are read and parsed here with the same code as in Orkestro Classic;
// everything that needs a key — RDM's password codec, the vault's encryption, the share file's
// password — is done by the app, so no saved password passes through the page.

import type { ExportSummary, ImportSummary, RdmPicked } from '@shared/ipc'
import type { Secret, TreeNode } from '@shared/model'
import { parseRdm } from '@shared/rdm/parse'
import { buildNodes, fileFolders, selectFolders } from '@shared/rdm/build'
import { exportRdm } from '@shared/rdm/export'
import { shareToParsed, type ShareEntry } from '@shared/share'
import type { ParsedRdm } from '@shared/rdm/parse'
import { call, currentStrings, tr } from './host'

const SHARE_EXT = 'orkestro-share'

/** Files picked and not imported yet (only the latest one is kept). */
const picked = new Map<string, { parsed: ParsedRdm; secrets: (Secret | null)[] }>()
const locked = new Map<string, { text: string; fileName: string }>()

/** Marks a password the app has already encrypted: "\u0001" + its number in `secrets`. */
const REF = '\u0001'

function isShareFile(text: string): boolean {
  try {
    const o = JSON.parse(text) as { app?: unknown; kdf?: unknown; data?: unknown }
    return o?.app === 'orkestro-share' && !!o.kdf && !!o.data
  } catch {
    return false
  }
}

/** An .rdm exported WITH a password is encrypted as a whole (Devolutions Crypto). */
function isProtectedRdm(text: string): boolean {
  const t = text.trimStart()
  if (t.startsWith('<')) return false
  try {
    const head = atob(t.slice(0, 16))
    return head.charCodeAt(0) === 0x0d && head.charCodeAt(1) === 0x0c
  } catch {
    return false
  }
}

function describe(token: string, fileName: string, parsed: ParsedRdm): RdmPicked {
  const count = (k: string) => parsed.connections.filter((c) => c.kind === k).length
  return { ok: true, token, fileName, folders: fileFolders(parsed), rdp: count('rdp'), ssh: count('ssh'), ftp: count('ftp') }
}

export async function pick(): Promise<RdmPicked> {
  const L = currentStrings()
  const file = await call<{ canceled?: boolean; name?: string; text?: string; error?: string }>('file.open', {
    title: L.main.importTitle,
    filterName: 'Remote Desktop Manager, Orkestro',
    extensions: ['rdm', 'xml', SHARE_EXT]
  })
  if (file.canceled || file.text === undefined) return file.error ? { ok: false, error: file.error } : { ok: false, canceled: true }
  try {
    const token = crypto.randomUUID()
    picked.clear()
    locked.clear()
    const fileName = file.name ?? ''
    if (isShareFile(file.text)) {
      locked.set(token, { text: file.text, fileName })
      return { ok: true, token, fileName, needPassword: true }
    }
    if (isProtectedRdm(file.text)) return { ok: false, protectedFile: true }
    const parsed = parseRdm(file.text)
    picked.set(token, { parsed, secrets: [] })
    return describe(token, fileName, parsed)
  } catch (e) {
    return { ok: false, error: (e as Error).message }
  }
}

export async function unlockShare(token: string, password: string): Promise<RdmPicked> {
  const file = locked.get(token)
  if (!file) return { ok: false, error: 'file not loaded' }
  const r = await call<{ ok: boolean; wrongPassword?: boolean; error?: string; entries?: ShareEntry[]; secrets?: Secret[] }>(
    'share.decode',
    file.text,
    password
  )
  if (r.wrongPassword) return { ok: false, wrongPassword: true }
  if (!r.ok || !r.entries) return { ok: false, error: r.error }
  locked.delete(token)
  const parsed = shareToParsed(r.entries)
  picked.set(token, { parsed, secrets: r.secrets ?? [] })
  return describe(token, file.fileName, parsed)
}

export async function importPicked(token: string, targetParentId: string | null, checked: string[] | null): Promise<ImportSummary> {
  const file = picked.get(token)
  if (!file) return { ok: false, error: 'file not loaded' }
  try {
    const source = checked ? selectFolders(file.parsed, new Set(checked)) : file.parsed
    // RDM's own passwords: decoded and encrypted for the vault by the app, all at once.
    const safe = source.connections
      .filter((c) => c.plainPassword === undefined && c.safePassword && (c.kind === 'rdp' || c.kind === 'ssh'))
      .map((c) => ({ safePassword: c.safePassword!, kind: c.kind as 'rdp' | 'ssh' }))
    const fromRdm = safe.length ? await call<(Secret | null)[]>('rdm.importPasswords', safe) : []
    const rdmSecret = new Map<string, Secret | null>()
    safe.forEach((s, i) => rdmSecret.set(`${s.kind}\u0000${s.safePassword}`, fromRdm[i] ?? null))
    let viaRdm: Secret | null = null
    const state = await call<{ nodes: TreeNode[] }>('vault.state')
    const built = buildNodes(source, {
      decodeRdm: (sp, kind) => {
        viaRdm = rdmSecret.get(`${kind}\u0000${sp}`) ?? null
        return viaRdm ? `${REF}rdm` : null
      },
      encryptPlain: (p) => {
        if (p === `${REF}rdm` && viaRdm) return viaRdm
        if (p.startsWith(REF)) {
          const s = file.secrets[Number(p.slice(1))]
          if (s) return s
        }
        throw new Error('password not prepared')
      },
      existing: state.nodes,
      targetParentId
    })
    const saved = await call<{ ok: boolean; message?: string }>('vault.saveNodes', built.nodes)
    if (!saved.ok) return { ok: false, error: saved.message }
    picked.delete(token)
    return {
      ok: true,
      folders: built.folders,
      rdp: built.rdp,
      ssh: built.ssh,
      ftp: built.ftp,
      updated: built.updated,
      passwordsImported: built.passwordsImported,
      passwordsFailed: built.passwordsFailed,
      skipped: file.parsed.skipped
    }
  } catch (e) {
    return { ok: false, error: tr((e as Error).message) }
  }
}

export async function exportRdmFile(folderIds: string[] | null, defaultName = 'Orkestro'): Promise<ExportSummary> {
  try {
    const state = await call<{ nodes: TreeNode[] }>('vault.state')
    // Passwords in RDM's own form, made by the app: one per saved password and entry type.
    const withPassword = state.nodes.filter(
      (n): n is Extract<TreeNode, { kind: 'rdp' | 'ssh' }> => (n.kind === 'rdp' || n.kind === 'ssh') && !!n.password
    )
    const safe = withPassword.length
      ? await call<(string | null)[]>(
          'rdm.exportPasswords',
          withPassword.map((n) => ({ secret: n.password, kind: n.kind }))
        )
      : []
    const byCt = new Map<string, string | null>()
    withPassword.forEach((n, i) => byCt.set(`${n.kind}\u0000${n.password!.ct}`, safe[i] ?? null))
    let written = 0
    const xml = exportRdm(state.nodes, {
      decryptVault: (s) => s.ct,
      encodeRdm: (ct, kind) => {
        const v = byCt.get(`${kind}\u0000${ct}`) ?? null
        if (v) written++
        return v
      },
      folders: folderIds ? new Set(folderIds) : undefined
    })
    const L = currentStrings()
    const saved = await call<{ canceled?: boolean; path?: string; error?: string }>('file.save', {
      title: L.main.exportTitle,
      defaultName: `${defaultName.replace(/[/\\:]/g, '_')}.rdm`,
      filterName: 'Remote Desktop Manager',
      extension: 'rdm',
      text: xml
    })
    if (saved.canceled) return { ok: false, canceled: true }
    if (!saved.path) return { ok: false, error: saved.error }
    return { ok: true, path: saved.path, passwordsWritten: written }
  } catch (e) {
    return { ok: false, error: tr((e as Error).message) }
  }
}

export async function exportShareFile(folderIds: string[] | null, password: string, defaultName = 'Orkestro'): Promise<ExportSummary> {
  const L = currentStrings()
  return call<ExportSummary>('share.export', {
    folderIds,
    password,
    title: L.main.exportShareTitle,
    defaultName: `${defaultName.replace(/[/\\:]/g, '_')}.${SHARE_EXT}`
  })
}
