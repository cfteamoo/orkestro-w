import { useCallback, useEffect, useMemo, useRef, useState } from 'react'
import type { Tab } from '../store'
import { useStore, takeCreds } from '../store'
import { focusSoon } from '../focus'
import { SessionOverlay } from './SessionOverlay'
import { ContextMenu, type MenuEntry } from './ContextMenu'
import { Modal } from './ui'
import { useT } from '../i18n'
import { formatBytes } from '@shared/i18n'
import { showTransfer } from '@shared/model'
import { formatWhen } from '../format'
import type { RemoteEntry, SortKey } from '@shared/files'
import {
  sortEntries,
  visibleEntries,
  joinPath,
  parentPath,
  crumbs,
  isDirLike,
  validName,
  permsToOctal,
  parseOctal
} from '@shared/files'
import type { FilesTransferEvent } from '@shared/ipc'
import { explainError } from '@shared/errors'
import { FolderIcon, BackIcon, ForwardIcon, UpIcon, RefreshIcon, NewFolderIcon, UploadIcon, CloseIcon } from '../icons'
import { mod, IS_WIN } from '../platform'

/** Double click on these downloads them instead of opening them in the text editor. */
const BINARY_EXT =
  /\.(zip|gz|tgz|tar|bz2|xz|7z|rar|zst|iso|img|dmg|exe|msi|bin|so|dll|jar|war|deb|rpm|apk|png|jpe?g|gif|webp|bmp|ico|pdf|mp[34]|mov|avi|mkv|wav|flac|woff2?|ttf|otf|sqlite|db)$/i

type PromptKind = 'mkdir' | 'rename' | 'chmod'
interface PromptState {
  kind: PromptKind
  entry?: RemoteEntry
  value: string
  error?: string
}

/** File tab: SFTP on an SSH connection, or an FTP/FTPS connection. */
export function FilesView({ tab, active }: { tab: Tab; active: boolean }) {
  const L = useT()
  const T = L.fileTab
  const lang = useStore((s) => s.settings.language)
  const allJobs = useStore((s) => s.fileJobs[tab.id])
  const panelMode = useStore((s) => s.settings.filesTransferPanel)
  // Settings → Notifications: all transfers, those over 1 MB, or none; errors always show.
  const jobs = useMemo(
    () => allJobs?.filter((j) => j.state === 'error' || showTransfer(panelMode, j.total)),
    [allJobs, panelMode]
  )
  const id = tab.id
  const api = window.orkestro.files

  const [path, setPath] = useState<string | null>(null)
  const [back, setBack] = useState<string[]>([])
  const [fwd, setFwd] = useState<string[]>([])
  const [entries, setEntries] = useState<RemoteEntry[]>([])
  const [loading, setLoading] = useState(false)
  const [error, setError] = useState<string | null>(null)
  const [sort, setSort] = useState<{ key: SortKey; desc: boolean }>({ key: 'name', desc: false })
  const [showHidden, setShowHidden] = useState(() => useStore.getState().settings.filesShowHidden)
  const [clash, setClash] = useState<{ paths: string[]; names: string[] } | null>(null)
  // Open in Terminal needs an SSH connection (not an SFTP-only file connection).
  const canTerminal = useStore((s) => s.nodes.find((n) => n.id === tab.nodeId)?.kind === 'ssh')
  const [selected, setSelected] = useState<Set<string>>(new Set())
  const anchor = useRef<string | null>(null)
  const [menu, setMenu] = useState<{ x: number; y: number; entry: RemoteEntry | null } | null>(null)
  const [prompt, setPrompt] = useState<PromptState | null>(null)
  const [dragOver, setDragOver] = useState(false)
  const listRef = useRef<HTMLDivElement>(null)

  const load = useCallback(
    async (p: string, keepSelection = false) => {
      setLoading(true)
      const r = await api.list(id, p)
      setLoading(false)
      if (!r.ok) return setError(r.error)
      setError(null)
      setEntries(r.value)
      setPath(p)
      if (!keepSelection) setSelected(new Set())
    },
    [api, id]
  )

  // Connect once per tab (and again on Reconnect).
  useEffect(() => {
    setPath(null)
    setEntries([])
    setBack([])
    setFwd([])
    const creds = takeCreds(id)
    void api.open({ sessionId: id, nodeId: tab.nodeId!, proto: tab.proto ?? 'sftp', ...creds }).then((r) => {
      if (r.ok) void load(r.value)
    })
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [id, tab.seq])

  const go = (p: string) => {
    if (path && p !== path) {
      setBack((b) => [...b, path])
      setFwd([])
    }
    void load(p)
  }
  const goBack = () => {
    const p = back[back.length - 1]
    if (!p || !path) return
    setBack((b) => b.slice(0, -1))
    setFwd((f) => [path, ...f])
    void load(p)
  }
  const goForward = () => {
    const p = fwd[0]
    if (!p || !path) return
    setFwd((f) => f.slice(1))
    setBack((b) => [...b, path])
    void load(p)
  }
  const refresh = () => path && void load(path, true)

  // An upload into the folder on screen finished: show the new files.
  const seenDone = useRef(new Set<string>())
  useEffect(() => {
    for (const j of allJobs ?? []) {
      if (j.state !== 'done' || seenDone.current.has(j.id)) continue
      seenDone.current.add(j.id)
      if (j.dir === 'up' && !j.purpose && j.target === path) refresh()
    }
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [allJobs])

  const shown = useMemo(() => sortEntries(visibleEntries(entries, showHidden), sort.key, sort.desc), [entries, showHidden, sort])
  const hasPerms = entries.some((e) => e.perms)
  const hasOwner = entries.some((e) => e.owner)
  const cols = `minmax(200px,1fr) 90px 170px${hasPerms ? ' 110px' : ''}${hasOwner ? ' 110px' : ''}`
  const sel = shown.filter((e) => selected.has(e.name))
  const full = (e: RemoteEntry) => joinPath(path ?? '/', e.name)

  /** One plain line when the error is known, else the raw text. */
  const plain = (raw: string) => {
    const k = explainError(raw)
    return k ? L.errors[k] : raw
  }
  const fail = (r: { ok: boolean; error?: string }) => {
    if (!r.ok) useStore.getState().showToast(T.error(plain(r.error ?? '')))
    return r.ok
  }

  // ─── actions ───────────────────────────────────────────────────────────────

  /** Upload; names already in the folder follow the setting, "ask" shows a dialog. */
  const upload = async (paths: string[], decision?: 'replace' | 'skip') => {
    if (!path || !paths.length) return
    const r = await api.upload(id, paths, path, decision)
    if (!fail(r) || !r.ok) return
    if (r.value.conflicts.length) setClash({ paths, names: r.value.conflicts })
  }
  const pickAndUpload = () => void api.pickLocal().then((paths) => upload(paths))

  const download = (list: RemoteEntry[]) => {
    if (!list.length) return
    void api
      .download(
        id,
        list.map((e) => ({ path: full(e), entry: e }))
      )
      .then(fail)
  }
  const openFile = (e: RemoteEntry, edit: boolean) => void api.openFile(id, full(e), e, edit).then(fail)

  const activate = async (e: RemoteEntry) => {
    if (isDirLike(e)) return go(full(e))
    if (e.type === 'link' && !e.linkTo) {
      // Link the server couldn't resolve: try it as a folder first.
      const r = await api.list(id, full(e))
      if (r.ok) return go(full(e))
    }
    const mode = useStore.getState().settings.filesDoubleClick
    if (mode === 'download' || (mode === 'auto' && BINARY_EXT.test(e.name))) download([e])
    else openFile(e, true)
  }

  const remove = (list: RemoteEntry[]) => {
    if (!list.length) return
    const ok = window.confirm(list.length === 1 ? T.confirmDelete(`“${list[0]!.name}”`) : T.confirmDeleteMany(list.length))
    if (!ok) return
    void api
      .remove(
        id,
        list.map((e) => ({ path: full(e), dir: e.type === 'dir' }))
      )
      .then((r) => {
        fail(r)
        refresh()
      })
  }

  const runPrompt = async () => {
    if (!prompt || !path) return
    const v = prompt.value.trim()
    if (prompt.kind === 'chmod') {
      const mode = parseOctal(v)
      if (mode === null) return setPrompt({ ...prompt, error: T.permsInvalid })
      const r = await api.chmod(id, full(prompt.entry!), mode)
      if (!r.ok) return setPrompt({ ...prompt, error: T.error(r.error) })
    } else {
      if (!validName(v)) return setPrompt({ ...prompt, error: T.invalidName })
      const r =
        prompt.kind === 'mkdir'
          ? await api.mkdir(id, joinPath(path, v))
          : await api.rename(id, full(prompt.entry!), joinPath(path, v))
      if (!r.ok) return setPrompt({ ...prompt, error: T.error(r.error) })
      setSelected(new Set([v]))
    }
    setPrompt(null)
    void load(path, true)
  }

  const copyPath = (e: RemoteEntry) =>
    void window.orkestro.app.copyText(full(e)).then(() => useStore.getState().showToast(T.pathCopied))

  const openTerminal = (dir: string) => {
    if (tab.nodeId) useStore.getState().openAnotherSsh(tab.nodeId, dir)
  }

  // ─── selection & keys ──────────────────────────────────────────────────────

  const clickRow = (ev: React.MouseEvent, e: RemoteEntry) => {
    if (mod(ev)) {
      const next = new Set(selected)
      if (next.has(e.name)) next.delete(e.name)
      else next.add(e.name)
      setSelected(next)
      anchor.current = e.name
    } else if (ev.shiftKey && anchor.current) {
      const a = shown.findIndex((x) => x.name === anchor.current)
      const b = shown.findIndex((x) => x.name === e.name)
      const [from, to] = a < b ? [a, b] : [b, a]
      setSelected(new Set(shown.slice(from, to + 1).map((x) => x.name)))
    } else {
      setSelected(new Set([e.name]))
      anchor.current = e.name
    }
    // Every second click in a row opens (quick repeated double clicks are not lost).
    if (ev.detail >= 2 && ev.detail % 2 === 0 && !mod(ev) && !ev.shiftKey) void activate(e)
  }

  const onKey = (ev: React.KeyboardEvent) => {
    if (prompt || menu) return
    const idx = shown.findIndex((x) => x.name === anchor.current)
    if (ev.key === 'ArrowDown' || ev.key === 'ArrowUp') {
      ev.preventDefault()
      // Up a folder: ⌘↑ on macOS, Alt+↑ on Windows (as in Explorer).
      if ((IS_WIN ? ev.altKey : ev.metaKey) && ev.key === 'ArrowUp') return path && path !== '/' && go(parentPath(path))
      const next = shown[Math.max(0, Math.min(shown.length - 1, idx + (ev.key === 'ArrowDown' ? 1 : -1)))]
      if (next) {
        setSelected(new Set([next.name]))
        anchor.current = next.name
      }
    } else if (ev.key === 'Enter' && sel.length === 1) {
      void activate(sel[0]!)
    } else if (IS_WIN ? ev.key === 'Delete' : ev.key === 'Backspace' && ev.metaKey) {
      remove(sel)
    } else if (ev.key === 'a' && mod(ev)) {
      ev.preventDefault()
      setSelected(new Set(shown.map((x) => x.name)))
    }
  }

  // Shown (or another folder opened): the list takes the keyboard once the click is over.
  useEffect(() => {
    if (!active || !path) return
    return focusSoon(() => listRef.current?.focus())
  }, [active, path])

  // The tab was chosen again (its tab, the tree): the keyboard comes back here even if it was shown.
  const focusAsk = useStore((s) => (s.sessionFocus?.id === tab.id ? s.sessionFocus.n : 0))
  useEffect(() => {
    if (!focusAsk || !active) return
    return focusSoon(() => listRef.current?.focus())
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [focusAsk])

  // ─── menus ─────────────────────────────────────────────────────────────────

  const rowMenu = (e: RemoteEntry): MenuEntry[] => {
    const many = sel.length > 1
    const isFile = !isDirLike(e)
    return [
      { label: T.menu.edit, shortcut: T.menu.editHint, disabled: many || !isFile, onClick: () => openFile(e, true) },
      { label: T.menu.open, disabled: many, onClick: () => (isFile ? openFile(e, false) : go(full(e))) },
      { label: T.menu.download, onClick: () => download(many ? sel : [e]) },
      'separator',
      { label: T.menu.rename, disabled: many, onClick: () => setPrompt({ kind: 'rename', entry: e, value: e.name }) },
      ...(e.perms
        ? ([
            {
              label: T.menu.perms,
              disabled: many,
              onClick: () => setPrompt({ kind: 'chmod', entry: e, value: permsToOctal(e.perms!) })
            }
          ] as MenuEntry[])
        : []),
      { label: T.menu.copyPath, disabled: many, onClick: () => copyPath(e) },
      ...(canTerminal
        ? ([
            'separator',
            { label: T.menu.openTerminal, onClick: () => openTerminal(isFile ? (path ?? '/') : full(e)) }
          ] as MenuEntry[])
        : []),
      'separator',
      { label: T.menu.delete, danger: true, onClick: () => remove(many ? sel : [e]) }
    ]
  }
  const emptyMenu = (): MenuEntry[] => [
    { label: T.newFolder, onClick: () => setPrompt({ kind: 'mkdir', value: '' }) },
    { label: T.upload, onClick: pickAndUpload },
    { label: T.refresh, onClick: refresh },
    ...(canTerminal
      ? (['separator', { label: T.menu.openTerminal, onClick: () => openTerminal(path ?? '/') }] as MenuEntry[])
      : [])
  ]

  // ─── drag & drop from Finder ───────────────────────────────────────────────

  const onDrop = (ev: React.DragEvent) => {
    ev.preventDefault()
    setDragOver(false)
    if (!path) return
    const paths = [...ev.dataTransfer.files].map((f) => api.pathForFile(f)).filter(Boolean)
    void upload(paths)
  }

  const header = (key: SortKey, label: string, right = false) => (
    <button
      className={`truncate px-2 text-left hover:text-[var(--text)]${right ? ' text-right' : ''}`}
      onClick={() => setSort((s) => ({ key, desc: s.key === key ? !s.desc : false }))}
    >
      {label}
      {sort.key === key ? (sort.desc ? ' ▼' : ' ▲') : ''}
    </button>
  )

  return (
    <div className="relative flex h-full flex-col" style={{ background: 'var(--content)' }}>
      <SessionOverlay tab={tab} />

      {/* toolbar */}
      <div className="flex shrink-0 items-center gap-1 px-3 py-2" style={{ borderBottom: '1px solid var(--separator)' }}>
        <ToolButton title={T.back} disabled={!back.length} onClick={goBack}>
          <BackIcon size={15} />
        </ToolButton>
        <ToolButton title={T.forward} disabled={!fwd.length} onClick={goForward}>
          <ForwardIcon size={15} />
        </ToolButton>
        <ToolButton title={T.up} disabled={!path || path === '/'} onClick={() => path && go(parentPath(path))}>
          <UpIcon size={15} />
        </ToolButton>
        <div
          className="mx-1 flex h-[26px] min-w-0 flex-1 items-center gap-[2px] overflow-hidden rounded-[6px] px-2 text-[12px]"
          style={{ background: 'var(--group-bg)', border: '1px solid var(--card-border)' }}
        >
          {path &&
            crumbs(path).map((c, i, all) => (
              <span key={c.path} className="flex min-w-0 shrink items-center">
                {i > 1 && <span style={{ color: 'var(--text-3)' }}>›</span>}
                <button
                  className={`truncate rounded px-1 hover:bg-[var(--hover)]${i === all.length - 1 ? ' font-semibold' : ''}`}
                  onClick={() => go(c.path)}
                >
                  {c.name}
                </button>
              </span>
            ))}
        </div>
        <ToolButton title={T.refresh} onClick={refresh}>
          <RefreshIcon size={15} />
        </ToolButton>
        <ToolButton title={T.newFolder} onClick={() => setPrompt({ kind: 'mkdir', value: '' })}>
          <NewFolderIcon size={15} />
        </ToolButton>
        <ToolButton title={T.upload} onClick={pickAndUpload}>
          <UploadIcon size={15} />
        </ToolButton>
        <label className="ml-2 flex items-center gap-[6px] text-[12px]" style={{ color: 'var(--text-2)' }}>
          <input type="checkbox" checked={showHidden} onChange={(e) => setShowHidden(e.target.checked)} />
          {T.hidden}
        </label>
      </div>

      {/* list */}
      <div
        ref={listRef}
        tabIndex={0}
        onKeyDown={onKey}
        // The scrollbar track is always reserved (scroll-stable): the right padding below is 6 px
        // smaller than the left one, so the columns don't move when the list starts to scroll.
        className="scroll-stable relative min-h-0 flex-1 overflow-y-auto outline-none"
        onDragOver={(e) => {
          if (![...e.dataTransfer.types].includes('Files')) return
          e.preventDefault()
          setDragOver(true)
        }}
        onDragLeave={(e) => {
          if (!e.currentTarget.contains(e.relatedTarget as Node)) setDragOver(false)
        }}
        onDrop={onDrop}
        onMouseDown={(e) => {
          if (e.target === e.currentTarget) setSelected(new Set())
        }}
        onContextMenu={(e) => {
          e.preventDefault()
          setMenu({ x: e.clientX, y: e.clientY, entry: null })
        }}
      >
        <div
          className="sticky top-0 z-[1] grid text-[11px]"
          style={{
            gridTemplateColumns: cols,
            color: 'var(--text-2)',
            background: 'var(--content)',
            borderBottom: '1px solid var(--separator)',
            padding: '5px 6px 5px 12px'
          }}
        >
          {header('name', T.cols.name)}
          {header('size', T.cols.size)}
          {header('mtime', T.cols.mtime)}
          {hasPerms && header('perms', T.cols.perms)}
          {hasOwner && <span className="truncate px-2">{T.cols.owner}</span>}
        </div>

        {error && (
          <div className="px-5 py-6 text-[13px]" style={{ color: 'var(--warn)' }}>
            {T.error(plain(error))}
          </div>
        )}
        {!error && path && !loading && shown.length === 0 && (
          <div className="py-10 text-center text-[13px]" style={{ color: 'var(--text-3)' }}>
            {T.empty}
          </div>
        )}
        {!error && !path && tab.status === 'ready' && (
          <div className="py-10 text-center text-[13px]" style={{ color: 'var(--text-3)' }}>
            {T.loading}
          </div>
        )}

        <div className="py-1 pl-2 pr-[2px]" style={{ opacity: loading ? 0.6 : 1 }}>
          {shown.map((e) => {
            const on = selected.has(e.name)
            return (
              <div
                key={e.name}
                onClick={(ev) => clickRow(ev, e)}
                onContextMenu={(ev) => {
                  ev.preventDefault()
                  ev.stopPropagation()
                  if (!selected.has(e.name)) {
                    setSelected(new Set([e.name]))
                    anchor.current = e.name
                  }
                  setMenu({ x: ev.clientX, y: ev.clientY, entry: e })
                }}
                className="grid items-center rounded-[5px] px-[4px] text-[13px]"
                style={{
                  gridTemplateColumns: cols,
                  height: 26,
                  background: on ? 'var(--accent)' : undefined,
                  color: on ? '#fff' : undefined
                }}
              >
                <span className="flex min-w-0 items-center gap-2 px-2">
                  <EntryIcon e={e} selected={on} />
                  <span className="truncate">{e.name}</span>
                </span>
                <span className="truncate px-2 text-[12px]" style={{ color: on ? '#fff' : 'var(--text-2)' }}>
                  {isDirLike(e) ? '—' : formatBytes(e.size, L)}
                </span>
                <span className="truncate px-2 text-[12px]" style={{ color: on ? '#fff' : 'var(--text-2)' }}>
                  {e.mtime ? formatWhen(e.mtime, lang, L) : ''}
                </span>
                {hasPerms && (
                  <span className="truncate px-2 font-mono text-[11.5px]" style={{ color: on ? '#fff' : 'var(--text-2)' }}>
                    {e.perms ?? ''}
                  </span>
                )}
                {hasOwner && (
                  <span className="truncate px-2 text-[12px]" style={{ color: on ? '#fff' : 'var(--text-2)' }}>
                    {e.owner ?? ''}
                  </span>
                )}
              </div>
            )
          })}
        </div>

        {dragOver && path && (
          <div
            className="pointer-events-none absolute top-2 right-[2px] bottom-2 left-2 flex items-center justify-center rounded-[10px] text-[13px]"
            style={{
              border: '2px dashed var(--accent)',
              background: 'color-mix(in srgb, var(--accent) 8%, transparent)',
              color: 'var(--accent)'
            }}
          >
            {T.dropHint(path)}
          </div>
        )}
      </div>

      {jobs && jobs.length > 0 && <Transfers jobs={jobs} sessionId={id} />}

      {menu && (
        <ContextMenu x={menu.x} y={menu.y} items={menu.entry ? rowMenu(menu.entry) : emptyMenu()} onClose={() => setMenu(null)} />
      )}
      {clash && (
        <Modal width={420} onClose={() => setClash(null)}>
          <div className="px-6 pb-5 pt-6">
            <div className="mb-2 text-[14px] font-semibold">{T.clashTitle}</div>
            <div className="text-[13px]" style={{ color: 'var(--text-2)' }}>
              {T.clashText(clash.names.map((n) => `«${n}»`).join(', '))}
            </div>
            <div className="mt-5 flex justify-end gap-2">
              <button className="mac-button" onClick={() => setClash(null)}>
                {L.common.cancel}
              </button>
              <button
                className="mac-button"
                onClick={() => {
                  const c = clash
                  setClash(null)
                  void upload(c.paths, 'skip')
                }}
              >
                {T.skip}
              </button>
              <button
                autoFocus
                className="mac-button primary"
                onClick={() => {
                  const c = clash
                  setClash(null)
                  void upload(c.paths, 'replace')
                }}
              >
                {T.replace}
              </button>
            </div>
          </div>
        </Modal>
      )}
      {prompt && (
        <Modal width={380} onClose={() => setPrompt(null)}>
          <form
            className="px-6 pb-5 pt-6"
            onSubmit={(e) => {
              e.preventDefault()
              void runPrompt()
            }}
          >
            <div className="mb-3 text-[14px] font-semibold">
              {prompt.kind === 'mkdir'
                ? T.newFolder
                : prompt.kind === 'rename'
                  ? T.menu.rename.replace('…', '')
                  : T.permsTitle(prompt.entry!.name)}
            </div>
            <label className="mb-1 block text-[12px]" style={{ color: 'var(--text-2)' }}>
              {prompt.kind === 'mkdir' ? T.folderName : prompt.kind === 'rename' ? T.newName : T.cols.perms}
            </label>
            <input
              autoFocus
              className={`mac-field w-full${prompt.kind === 'chmod' ? ' font-mono' : ''}`}
              value={prompt.value}
              onChange={(e) => setPrompt({ ...prompt, value: e.target.value, error: undefined })}
            />
            {prompt.kind === 'chmod' && !prompt.error && (
              <div className="mt-1 text-[11px]" style={{ color: 'var(--text-2)' }}>
                {T.permsHint}
              </div>
            )}
            {prompt.error && (
              <div className="mt-1 text-[11px]" style={{ color: 'var(--warn)' }}>
                {prompt.error}
              </div>
            )}
            <div className="mt-4 flex justify-end gap-2">
              <button type="button" className="mac-button" onClick={() => setPrompt(null)}>
                {L.common.cancel}
              </button>
              <button type="submit" className="mac-button primary">
                {L.common.ok}
              </button>
            </div>
          </form>
        </Modal>
      )}
    </div>
  )
}

function EntryIcon({ e, selected }: { e: RemoteEntry; selected: boolean }) {
  const color = selected ? '#fff' : isDirLike(e) ? 'var(--accent)' : 'var(--text-2)'
  if (isDirLike(e)) return <FolderIcon size={16} color={color} />
  return (
    <svg
      width="16"
      height="16"
      viewBox="0 0 24 24"
      fill="none"
      stroke={color}
      strokeWidth="1.6"
      strokeLinecap="round"
      strokeLinejoin="round"
      aria-hidden
    >
      <path d="M14 2H6a2 2 0 0 0-2 2v16a2 2 0 0 0 2 2h12a2 2 0 0 0 2-2V8z" />
      <path d="M14 2v6h6" />
      {e.type === 'link' && <path d="M9 15h6m-2-2 2 2-2 2" />}
    </svg>
  )
}

function ToolButton({
  title,
  disabled,
  onClick,
  children
}: {
  title: string
  disabled?: boolean
  onClick: () => void
  children: React.ReactNode
}) {
  return (
    <button
      title={title}
      disabled={disabled}
      onClick={onClick}
      className="flex h-[26px] w-[28px] items-center justify-center rounded-[6px] hover:bg-[var(--hover)] disabled:opacity-35 disabled:hover:bg-transparent"
      style={{ color: 'var(--text-2)' }}
    >
      {children}
    </button>
  )
}

/** Transfers panel under the list: progress, results, cancel, Show in Finder. */
function Transfers({ jobs, sessionId }: { jobs: FilesTransferEvent[]; sessionId: string }) {
  const L = useT()
  const T = L.fileTab
  const finished = jobs.some((j) => j.state !== 'queued' && j.state !== 'running')
  return (
    <div className="max-h-[34%] shrink-0 overflow-y-auto px-4 pb-2 pt-2" style={{ borderTop: '1px solid var(--separator)' }}>
      <div className="mb-1 flex items-center justify-between text-[11px] font-semibold" style={{ color: 'var(--text-2)' }}>
        <span>{T.transfers}</span>
        {finished && (
          <button
            className="font-normal hover:underline"
            style={{ color: 'var(--accent)' }}
            onClick={() => useStore.getState().clearFileJobs(sessionId)}
          >
            {T.clear}
          </button>
        )}
      </div>
      {[...jobs].reverse().map((j) => {
        const pct = j.total ? Math.min(100, Math.floor((j.done / j.total) * 100)) : 0
        const secs = j.startedAt ? Math.max(0.5, (Date.now() - j.startedAt) / 1000) : 0
        const speed = secs ? formatBytes(Math.round(j.done / secs), L) : formatBytes(0, L)
        const status =
          j.state === 'running'
            ? T.progress(pct, formatBytes(j.done, L), formatBytes(j.total, L), speed)
            : j.state === 'queued'
              ? T.queued
              : j.state === 'canceled'
                ? T.canceled
                : j.state === 'error'
                  ? T.failed(j.error ?? '')
                  : j.purpose === 'edit' && j.dir === 'up'
                    ? T.editedBack
                    : j.purpose
                      ? T.opened
                      : j.dir === 'down'
                        ? T.savedTo(j.target.split('/').filter(Boolean).pop() ?? j.target)
                        : T.done
        const color = j.state === 'error' ? 'var(--warn)' : j.state === 'done' ? 'var(--live)' : 'var(--text-2)'
        return (
          <div key={j.id} className="flex h-[24px] items-center gap-3 text-[12px]">
            <span className="w-[14px] text-center" style={{ color: 'var(--text-2)' }}>
              {j.dir === 'up' ? '↑' : '↓'}
            </span>
            <span className="min-w-0 flex-[1.2] truncate" title={j.target}>
              {j.name}
              {j.target && !j.purpose && (
                <span style={{ color: 'var(--text-3)' }}>
                  {'  →  '}
                  {j.target}
                </span>
              )}
            </span>
            {j.state === 'running' && (
              <span className="h-[5px] w-[160px] shrink-0 overflow-hidden rounded-full" style={{ background: 'var(--group-bg)' }}>
                <span className="block h-full rounded-full" style={{ width: `${pct}%`, background: 'var(--accent)' }} />
              </span>
            )}
            <span className="min-w-0 flex-1 truncate" style={{ color }} title={j.error}>
              {status}
            </span>
            {j.state === 'done' && j.dir === 'down' && !j.purpose && j.local && (
              <button
                className="shrink-0 hover:underline"
                style={{ color: 'var(--accent)' }}
                onClick={() => window.orkestro.files.showInFinder(j.local!)}
              >
                {T.show}
              </button>
            )}
            {(j.state === 'running' || j.state === 'queued') && (
              <button
                title={T.cancel}
                className="flex h-[18px] w-[18px] shrink-0 items-center justify-center rounded hover:bg-[var(--hover)]"
                style={{ color: 'var(--text-2)' }}
                onClick={() => window.orkestro.files.cancel(sessionId, j.id)}
              >
                <CloseIcon size={11} weight="bold" />
              </button>
            )}
          </div>
        )
      })}
    </div>
  )
}
