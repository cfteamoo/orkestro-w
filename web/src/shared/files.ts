// Remote file browsing (SFTP and FTP): entry type, paths, sorting and formatting.
// Pure functions shared by main and renderer.

export type FilesProto = 'sftp' | 'ftp'

export interface RemoteEntry {
  name: string
  type: 'dir' | 'file' | 'link'
  /** For links: what the link points at, when known. */
  linkTo?: 'dir' | 'file'
  size: number
  /** Modification time, ms; null when the server does not say. */
  mtime: number | null
  /** "drwxr-xr-x"-style permissions; undefined when unknown (most FTP servers). */
  perms?: string
  owner?: string
}

export type SortKey = 'name' | 'size' | 'mtime' | 'perms'

const collator = new Intl.Collator(undefined, { numeric: true, sensitivity: 'base' })

/** Behaves like a folder: a folder, or a link to one. */
export function isDirLike(e: RemoteEntry): boolean {
  return e.type === 'dir' || (e.type === 'link' && e.linkTo === 'dir')
}

/** Folders first (like Finder), then by the key; names compare naturally ("file2" before "file10"). */
export function sortEntries(list: RemoteEntry[], key: SortKey, desc: boolean): RemoteEntry[] {
  const dir = desc ? -1 : 1
  return [...list].sort((a, b) => {
    const fa = isDirLike(a) ? 0 : 1
    const fb = isDirLike(b) ? 0 : 1
    if (fa !== fb) return fa - fb
    let c = 0
    if (key === 'size') c = a.size - b.size
    else if (key === 'mtime') c = (a.mtime ?? 0) - (b.mtime ?? 0)
    else if (key === 'perms') c = (a.perms ?? '').localeCompare(b.perms ?? '')
    return dir * (c || collator.compare(a.name, b.name))
  })
}

/** Hidden files start with a dot. */
export function visibleEntries(list: RemoteEntry[], showHidden: boolean): RemoteEntry[] {
  return showHidden ? list : list.filter((e) => !e.name.startsWith('.'))
}

/** Remote paths are POSIX: always '/' and absolute. */
export function joinPath(dir: string, name: string): string {
  if (!dir || dir === '/') return `/${name}`
  return `${dir.replace(/\/+$/, '')}/${name}`
}

export function parentPath(p: string): string {
  const t = p.replace(/\/+$/, '')
  const i = t.lastIndexOf('/')
  return i <= 0 ? '/' : t.slice(0, i)
}

export function baseName(p: string): string {
  const t = p.replace(/\/+$/, '')
  return t.slice(t.lastIndexOf('/') + 1) || '/'
}

/** Breadcrumbs: [{name:'/', path:'/'}, {name:'var', path:'/var'}, …]. */
export function crumbs(p: string): { name: string; path: string }[] {
  const out = [{ name: '/', path: '/' }]
  let acc = ''
  for (const part of p.split('/').filter(Boolean)) {
    acc += `/${part}`
    out.push({ name: part, path: acc })
  }
  return out
}

/** A file or folder name the user typed: no slashes, not "." or "..". */
export function validName(name: string): boolean {
  const n = name.trim()
  return n.length > 0 && n !== '.' && n !== '..' && !n.includes('/') && !n.includes('\0')
}

const TYPE_CHAR: Record<number, string> = { 0o040000: 'd', 0o120000: 'l', 0o100000: '-' }

/** POSIX mode → "drwxr-xr-x" (setuid/setgid/sticky shown as s/S, t/T like ls). */
export function modeString(mode: number): string {
  const type = TYPE_CHAR[mode & 0o170000] ?? '-'
  const bits = ['r', 'w', 'x']
  let s = type
  for (let i = 0; i < 9; i++) s += mode & (1 << (8 - i)) ? bits[i % 3] : '-'
  const set = (pos: number, flag: number, ch: string) => {
    const on = mode & flag
    if (!on) return
    const exec = s[pos] === 'x'
    s = s.slice(0, pos) + (exec ? ch : ch.toUpperCase()) + s.slice(pos + 1)
  }
  set(3, 0o4000, 's')
  set(6, 0o2000, 's')
  set(9, 0o1000, 't')
  return s
}

/** "rwxr-xr-x" or "drwxr-xr-x" → "755" (for the permissions dialog). */
export function permsToOctal(perms: string): string {
  const p = perms.length === 10 ? perms.slice(1) : perms
  let out = ''
  for (let g = 0; g < 3; g++) {
    const t = p.slice(g * 3, g * 3 + 3)
    out += String((t[0] === 'r' ? 4 : 0) + (t[1] === 'w' ? 2 : 0) + (/[xst]/.test(t[2] ?? '') ? 1 : 0))
  }
  return out
}

/** "644" / "0755" → mode bits, or null when it is not a valid octal mode. */
export function parseOctal(text: string): number | null {
  const t = text.trim()
  if (!/^[0-7]{3,4}$/.test(t)) return null
  return parseInt(t, 8)
}

/** Owner from an SFTP `ls -l`-style longname: "-rw-r--r--  1 root  wheel  4100 Nov  3 08:55 nginx.conf". */
export function ownerFromLongname(longname: string): string | undefined {
  const parts = longname.trim().split(/\s+/)
  return parts.length >= 4 ? parts[2] : undefined
}

/** A name not taken in the folder: "file.txt" → "file (2).txt". */
export function freeName(name: string, taken: (n: string) => boolean): string {
  if (!taken(name)) return name
  const dot = name.lastIndexOf('.')
  const stem = dot > 0 ? name.slice(0, dot) : name
  const ext = dot > 0 ? name.slice(dot) : ''
  for (let i = 2; ; i++) {
    const n = `${stem} (${i})${ext}`
    if (!taken(n)) return n
  }
}
