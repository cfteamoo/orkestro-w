// .rdm import and export dialogs: where to import, and which folders (checkbox tree).

import { useMemo, useState } from 'react'
import type { TreeNode } from '@shared/model'
import { childrenOf } from '@shared/tree'
import { useStore } from '../store'
import { useT } from '../i18n'
import { Modal, Card, Row, Select, SegTabs, RowLayoutProvider } from './ui'
import { FolderIcon } from '../icons'

interface Item {
  id: string
  name: string
  parentId: string | null
}

/** Items in tree order with their depth. */
function flatten(items: Item[]): { item: Item; depth: number }[] {
  const out: { item: Item; depth: number }[] = []
  const walk = (parentId: string | null, depth: number) => {
    const kids = items
      .filter((i) => i.parentId === parentId)
      .sort((a, b) => a.name.localeCompare(b.name, undefined, { numeric: true }))
    for (const k of kids) {
      out.push({ item: k, depth })
      walk(k.id, depth + 1)
    }
  }
  walk(null, 0)
  return out
}

function descendants(items: Item[], id: string): string[] {
  const out: string[] = []
  const walk = (pid: string) => {
    for (const i of items) if (i.parentId === pid) (out.push(i.id), walk(i.id))
  }
  walk(id)
  return out
}

/**
 * Folders with checkboxes. Checking a folder checks everything inside it; any nested folder can
 * then be unchecked on its own.
 */
function FolderChecklist({ items, checked, onChange }: { items: Item[]; checked: Set<string>; onChange: (s: Set<string>) => void }) {
  const L = useT()
  const rows = useMemo(() => flatten(items), [items])
  if (rows.length === 0)
    return (
      <div className="px-3 py-3 text-[12px]" style={{ color: 'var(--text-2)' }}>
        {L.rdm.noFolders}
      </div>
    )
  const toggle = (id: string) => {
    const next = new Set(checked)
    const on = !next.has(id)
    for (const x of [id, ...descendants(items, id)]) on ? next.add(x) : next.delete(x)
    onChange(next)
  }
  return (
    <>
      <div className="flex justify-end gap-2 px-3 pt-2">
        <button className="mac-button" onClick={() => onChange(new Set(items.map((i) => i.id)))}>
          {L.rdm.selectAll}
        </button>
        <button className="mac-button" onClick={() => onChange(new Set())}>
          {L.rdm.clearAll}
        </button>
      </div>
      <div className="max-h-[220px] overflow-y-auto px-2 py-2">
        {rows.map(({ item, depth }) => (
          <label key={item.id} className="flex h-[24px] items-center gap-[6px] rounded-[5px] pr-2 hover:bg-[var(--hover)]" style={{ paddingLeft: 6 + depth * 18 }}>
            <input type="checkbox" checked={checked.has(item.id)} onChange={() => toggle(item.id)} />
            <FolderIcon size={15} color="var(--text-2)" />
            <span className="truncate">{item.name}</span>
          </label>
        ))}
      </div>
    </>
  )
}

/** Destination choices: the root, then every folder of the tree, indented. */
function destinations(nodes: TreeNode[], rootLabel: string): { value: string; label: string }[] {
  const out = [{ value: '', label: rootLabel }]
  const walk = (parentId: string | null, depth: number) => {
    for (const n of childrenOf(nodes, parentId, 'az')) {
      if (n.kind !== 'folder') continue
      out.push({ value: n.id, label: `${'   '.repeat(depth + 1)}${n.name}` })
      walk(n.id, depth + 1)
    }
  }
  walk(null, 0)
  return out
}

export function RdmImportDialog() {
  const L = useT()
  const flow = useStore((s) => s.importFlow)
  const nodes = useStore((s) => s.nodes)
  const [target, setTarget] = useState<string>(flow?.target ?? '')
  const [mode, setMode] = useState<'all' | 'selected'>('all')
  const items = useMemo<Item[]>(
    () =>
      (flow?.picked.folders ?? []).map((p) => ({
        id: p.join('\u0000'),
        name: p[p.length - 1]!,
        parentId: p.length > 1 ? p.slice(0, -1).join('\u0000') : null
      })),
    [flow]
  )
  const [checked, setChecked] = useState<Set<string>>(() => new Set(items.map((i) => i.id)))
  if (!flow) return null
  const close = () => useStore.setState({ importFlow: null })
  const p = flow.picked
  if (p.needPassword) return <UnlockStep fileName={p.fileName ?? ''} onClose={close} />
  return (
    <Modal width={560} onClose={close}>
      <RowLayoutProvider layout={{ control: 310 }}>
        <div className="px-5 pb-1 pt-4">
          <div className="text-[15px] font-semibold">{L.rdm.importTitle}</div>
          <div className="text-[11px]" style={{ color: 'var(--text-2)' }}>
            {L.rdm.fileInfo(p.fileName ?? '', p.rdp ?? 0, p.ssh ?? 0, p.ftp ?? 0)}
          </div>
        </div>
        <div className="min-h-0 flex-1 overflow-y-auto px-5 pt-3">
          <Card>
            <Row label={L.rdm.where}>
              <Select<string> value={target} onChange={setTarget} options={destinations(nodes, L.rdm.root)} />
            </Row>
          </Card>
          <Card title={L.rdm.what}>
            <div className="flex justify-center px-3 py-2">
              <SegTabs<'all' | 'selected'>
                value={mode}
                onChange={setMode}
                tabs={[
                  { value: 'all', label: L.rdm.whatAll },
                  { value: 'selected', label: L.rdm.whatSelected }
                ]}
              />
            </div>
            {mode === 'selected' && <FolderChecklist items={items} checked={checked} onChange={setChecked} />}
          </Card>
        </div>
      </RowLayoutProvider>
      <div className="flex justify-end gap-2 px-5 py-4">
        <button className="mac-button" onClick={close}>
          {L.common.cancel}
        </button>
        <button
          className="mac-button primary"
          disabled={mode === 'selected' && checked.size === 0}
          onClick={() => void useStore.getState().runImport(target || null, mode === 'all' ? null : [...checked])}
        >
          {L.rdm.importButton}
        </button>
      </div>
    </Modal>
  )
}

/** Step 1 for an .orkestro-share file: its password. */
function UnlockStep({ fileName, onClose }: { fileName: string; onClose: () => void }) {
  const L = useT()
  const [pw, setPw] = useState('')
  const [err, setErr] = useState<string | null>(null)
  const [busy, setBusy] = useState(false)
  return (
    <Modal width={420} onClose={onClose}>
      <form
        className="px-6 pb-5 pt-5"
        onSubmit={async (e) => {
          e.preventDefault()
          setBusy(true)
          setErr(await useStore.getState().unlockImport(pw))
          setBusy(false)
        }}
      >
        <div className="text-[15px] font-semibold">{L.rdm.unlockTitle}</div>
        <div className="mb-3 text-[11px]" style={{ color: 'var(--text-2)' }}>
          {fileName}
        </div>
        <p className="mb-3 text-[12px]" style={{ color: 'var(--text-2)' }}>
          {L.rdm.unlockNote}
        </p>
        <input
          autoFocus
          type="password"
          className="mac-field w-full"
          placeholder={L.rdm.sharePassword}
          value={pw}
          onChange={(e) => {
            setPw(e.target.value)
            setErr(null)
          }}
        />
        {err && (
          <div className="mt-2 text-[12px]" style={{ color: '#ff3b30' }}>
            {err}
          </div>
        )}
        <div className="mt-4 flex justify-end gap-2">
          <button type="button" className="mac-button" onClick={onClose}>
            {L.common.cancel}
          </button>
          <button type="submit" className="mac-button primary" disabled={busy || !pw}>
            {L.rdm.unlock}
          </button>
        </div>
      </form>
    </Modal>
  )
}

export function RdmExportDialog() {
  const L = useT()
  const flow = useStore((s) => s.exportFlow)
  const nodes = useStore((s) => s.nodes)
  const share = flow?.format === 'share'
  const [mode, setMode] = useState<'all' | 'selected'>(flow?.folderIds ? 'selected' : 'all')
  const [checked, setChecked] = useState<Set<string>>(new Set(flow?.folderIds ?? []))
  const [pw, setPw] = useState('')
  const [pw2, setPw2] = useState('')
  const items = useMemo<Item[]>(
    () => nodes.filter((n) => n.kind === 'folder').map((n) => ({ id: n.id, name: n.name, parentId: n.parentId })),
    [nodes]
  )
  if (!flow) return null
  const close = () => useStore.setState({ exportFlow: null })
  const pwError = !share ? null : pw.length < 6 ? L.rdm.shareTooShort : pw !== pw2 ? L.rdm.shareMismatch : null
  const folderIds = mode === 'all' ? null : [...checked]
  return (
    <Modal width={560} onClose={close}>
      <div className="px-5 pb-1 pt-4 text-[15px] font-semibold">{share ? L.rdm.exportShareTitle : L.rdm.exportTitle}</div>
      <RowLayoutProvider layout={{ control: 310 }}>
        <div className="min-h-0 flex-1 overflow-y-auto px-5 pt-3">
          <Card title={L.rdm.exportWhat}>
            <div className="flex justify-center px-3 py-2">
              <SegTabs<'all' | 'selected'>
                value={mode}
                onChange={setMode}
                tabs={[
                  { value: 'all', label: L.rdm.exportAll },
                  { value: 'selected', label: L.rdm.exportSelected }
                ]}
              />
            </div>
            {mode === 'selected' && <FolderChecklist items={items} checked={checked} onChange={setChecked} />}
          </Card>
          {share && (
            <Card hint={L.rdm.shareHint}>
              <Row label={L.rdm.sharePassword} hint={pw && pwError ? pwError : undefined}>
                <input type="password" className="mac-field w-full" value={pw} onChange={(e) => setPw(e.target.value)} />
              </Row>
              <Row label={L.rdm.sharePasswordAgain}>
                <input type="password" className="mac-field w-full" value={pw2} onChange={(e) => setPw2(e.target.value)} />
              </Row>
            </Card>
          )}
        </div>
      </RowLayoutProvider>
      <div className="flex justify-end gap-2 px-5 py-4">
        <button className="mac-button" onClick={close}>
          {L.common.cancel}
        </button>
        <button
          className="mac-button primary"
          disabled={(mode === 'selected' && checked.size === 0) || !!pwError}
          onClick={() =>
            void (share
              ? useStore.getState().runExportShare(folderIds, pw, flow.name)
              : useStore.getState().runExport(folderIds, flow.name))
          }
        >
          {L.rdm.exportButton}
        </button>
      </div>
    </Modal>
  )
}
