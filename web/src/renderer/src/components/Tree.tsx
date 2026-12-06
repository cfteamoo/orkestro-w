import { useMemo, useRef, useState, useEffect, useCallback } from 'react'
import type { TreeNode } from '@shared/model'
import { childrenOf, descendantIds } from '@shared/tree'
import { useStore } from '../store'
import { NodeIcon, ChevronIcon } from '../icons'
import { ContextMenu, type MenuEntry } from './ContextMenu'
import { useIconColor } from '../theme'
import { tr, useT } from '../i18n'
import { mod, keyLabel } from '../platform'

interface Row {
  node: TreeNode
  depth: number
}

type DropPos = 'before' | 'into' | 'after'

function flatten(nodes: TreeNode[], sort: 'az' | 'manual'): Row[] {
  const out: Row[] = []
  const walk = (parentId: string | null, depth: number) => {
    for (const n of childrenOf(nodes, parentId, sort)) {
      out.push({ node: n, depth })
      if (n.kind === 'folder' && !n.collapsed) walk(n.id, depth + 1)
    }
  }
  walk(null, 0)
  return out
}

export function confirmDelete(node: TreeNode, nodes: TreeNode[]): boolean {
  const L = tr()
  const inside = node.kind === 'folder' ? descendantIds(nodes, node.id).size : 0
  const question =
    node.kind === 'folder' ? L.tree.confirmDeleteFolder(node.name) : L.tree.confirmDeleteConnection(node.name || L.common.unnamed)
  return window.confirm(question + (inside ? L.tree.deleteInside(inside) : ''))
}

export function Tree() {
  const nodes = useStore((s) => s.nodes)
  const settings = useStore((s) => s.settings)
  const selectedId = useStore((s) => s.selectedId)
  const renamingId = useStore((s) => s.renamingId)
  const { select, setRenaming, rename, toggleFolder, openEditor, move, remove, addFolder, addConnection, openOrFocusSsh, openAnotherSsh } =
    useStore.getState()
  const iconColor = useIconColor()
  const L = useT()
  const tabs = useStore((s) => s.tabs)
  const pendingId = useStore((s) => s.pendingConnect?.nodeId)
  // Open or being opened (from the login prompt and VPN step on): bold name and a green icon.
  const liveIds = useMemo(() => {
    const set = new Set<string>()
    for (const t of tabs) if (t.nodeId && t.status !== 'closed' && t.status !== 'error') set.add(t.nodeId)
    if (pendingId) set.add(pendingId)
    return set
  }, [tabs, pendingId])

  const rows = useMemo(() => flatten(nodes, settings.sort), [nodes, settings.sort])
  const [focused, setFocused] = useState(false)
  const [menu, setMenu] = useState<{ x: number; y: number; node: TreeNode | null } | null>(null)
  const [drop, setDrop] = useState<{ id: string | null; pos: DropPos } | null>(null)
  const dragId = useRef<string | null>(null)
  const listRef = useRef<HTMLDivElement>(null)

  // Keep the selected row visible.
  useEffect(() => {
    if (!selectedId) return
    listRef.current?.querySelector(`[data-id="${selectedId}"]`)?.scrollIntoView({ block: 'nearest' })
  }, [selectedId])

  const onKeyDown = useCallback(
    (e: React.KeyboardEvent) => {
      if (renamingId) return
      const idx = rows.findIndex((r) => r.node.id === selectedId)
      const cur = rows[idx]?.node
      switch (e.key) {
        case 'ArrowDown': {
          e.preventDefault()
          const n = rows[Math.min(rows.length - 1, idx + 1)]
          if (n) select(n.node.id)
          break
        }
        case 'ArrowUp': {
          e.preventDefault()
          const n = rows[Math.max(0, idx - 1)]
          if (n) select(n.node.id)
          break
        }
        case 'ArrowRight':
          e.preventDefault()
          if (cur?.kind === 'folder') {
            if (cur.collapsed) toggleFolder(cur.id, false)
            else if (rows[idx + 1]?.node.parentId === cur.id) select(rows[idx + 1]!.node.id)
          }
          break
        case 'ArrowLeft':
          e.preventDefault()
          if (cur?.kind === 'folder' && !cur.collapsed) toggleFolder(cur.id, true)
          else if (cur?.parentId) select(cur.parentId)
          break
        case 'Enter':
          e.preventDefault()
          if (cur) setRenaming(cur.id)
          break
        case 'Backspace':
        case 'Delete':
          if (cur && (mod(e) || e.key === 'Delete')) {
            e.preventDefault()
            if (confirmDelete(cur, nodes)) remove(cur.id)
          }
          break
        case 'd':
          if (mod(e) && cur && cur.kind !== 'folder') {
            e.preventDefault()
            useStore.getState().duplicate(cur.id)
          }
          break
        case 'o':
          if (mod(e) && cur) {
            e.preventDefault()
            openEditor(cur.id)
          }
          break
      }
    },
    [rows, selectedId, renamingId, nodes, select, toggleFolder, setRenaming, remove, openEditor]
  )

  function dropPosFor(e: React.DragEvent, node: TreeNode): DropPos {
    const r = (e.currentTarget as HTMLElement).getBoundingClientRect()
    const y = (e.clientY - r.top) / r.height
    if (node.kind === 'folder') return y < 0.25 ? 'before' : y > 0.75 ? 'after' : 'into'
    return y < 0.5 ? 'before' : 'after'
  }

  function performDrop(targetId: string | null, pos: DropPos) {
    const id = dragId.current
    dragId.current = null
    setDrop(null)
    if (!id || id === targetId) return
    if (targetId === null) return move(id, null, null)
    const target = nodes.find((n) => n.id === targetId)
    if (!target) return
    if (pos === 'into') return move(id, target.id, null)
    const parentId = target.parentId
    if (settings.sort === 'az') return move(id, parentId, null)
    const siblings = childrenOf(nodes, parentId, 'manual').filter((n) => n.id !== id)
    const i = siblings.findIndex((n) => n.id === target.id)
    const before = pos === 'before' ? target.id : (siblings[i + 1]?.id ?? null)
    move(id, parentId, before)
  }

  function menuItems(node: TreeNode | null): MenuEntry[] {
    const create: MenuEntry[] = [
      { label: L.menu.newFolder, onClick: () => addFolder() },
      { label: L.menu.newRdp, onClick: () => addConnection('rdp') },
      { label: L.menu.newSsh, onClick: () => addConnection('ssh') },
      { label: L.menu.newFtp, onClick: () => addConnection('ftp') }
    ]
    const del: MenuEntry = {
      label: L.tree.delete,
      shortcut: keyLabel('⌘⌫', 'Del'),
      danger: true,
      onClick: () => confirmDelete(node!, nodes) && remove(node!.id)
    }
    // Empty space: create items only.
    if (!node) return create
    // Folder: Edit first, Add ▸ (inside it), rename, import/export of this folder, delete.
    if (node.kind === 'folder') {
      const st = useStore.getState()
      return [
        { label: L.tree.properties, shortcut: keyLabel('⌘O', 'Ctrl+O'), onClick: () => openEditor(node.id) },
        'separator',
        {
          label: L.tree.add,
          submenu: [
            { label: L.tree.addFolder, onClick: () => addFolder() },
            { label: L.tree.addRdp, onClick: () => addConnection('rdp') },
            { label: L.tree.addSsh, onClick: () => addConnection('ssh') },
            { label: L.tree.addFtp, onClick: () => addConnection('ftp') }
          ]
        },
        { label: L.tree.rename, shortcut: '↩', onClick: () => setRenaming(node.id) },
        'separator',
        { label: L.tree.importFolder, onClick: () => void st.importRdm(node.id) },
        {
          label: L.tree.exportMenu,
          submenu: [
            { label: L.tree.exportFolderRdm, onClick: () => st.exportFolder(node.id) },
            { label: L.tree.exportFolderShare, onClick: () => st.exportShare(node.id) }
          ]
        },
        'separator',
        del
      ]
    }
    // Connection: Edit first, then Connect (and for SSH a new session while one is open).
    const st = useStore.getState()
    return [
      { label: L.tree.properties, shortcut: keyLabel('⌘O', 'Ctrl+O'), onClick: () => openEditor(node.id) },
      'separator',
      ...(node.kind === 'ssh'
        ? ([
            { label: L.tree.open, onClick: () => openOrFocusSsh(node.id) },
            {
              label: L.tree.openAnother,
              disabled: !st.tabs.some((t) => t.kind === 'ssh' && t.nodeId === node.id && t.status !== 'closed' && t.status !== 'error'),
              onClick: () => openAnotherSsh(node.id)
            },
            { label: L.tree.openSftp, onClick: () => st.openSftp(node.id) }
          ] as MenuEntry[])
        : ([{ label: L.tree.open, onClick: () => st.connectNode(node.id) }] as MenuEntry[])),
      'separator',
      { label: L.tree.copyUsername, disabled: !node.username, onClick: () => st.copyUsername(node.id) },
      { label: L.tree.copyPassword, disabled: !node.password, onClick: () => void st.copyPassword(node.id) },
      'separator',
      { label: L.tree.rename, shortcut: '↩', onClick: () => setRenaming(node.id) },
      { label: L.tree.duplicate, shortcut: keyLabel('⌘D', 'Ctrl+D'), onClick: () => st.duplicate(node.id) },
      'separator',
      del
    ]
  }


  return (
    <div
      ref={listRef}
      tabIndex={0}
      onFocus={() => setFocused(true)}
      onBlur={() => setFocused(false)}
      onKeyDown={onKeyDown}
      onContextMenu={(e) => {
        e.preventDefault()
        setMenu({ x: e.clientX, y: e.clientY, node: null })
      }}
      onMouseDown={(e) => {
        if (e.target === e.currentTarget) select(null)
      }}
      onDragOver={(e) => {
        if (e.target === e.currentTarget && dragId.current) {
          e.preventDefault()
          setDrop({ id: null, pos: 'into' })
        }
      }}
      onDrop={(e) => {
        if (e.target === e.currentTarget) {
          e.preventDefault()
          performDrop(null, 'into')
        }
      }}
      // 10 px on both sides: 4 px padding + the 6 px scrollbar track on the right (scroll-stable).
      className="conn-list scroll-stable min-h-0 flex-1 overflow-y-auto pb-3 pl-[10px] pr-[4px] outline-none"
    >
      {rows.length === 0 && (
        <div className="px-2 pt-6 text-center" style={{ color: 'var(--text-2)' }}>
          {L.tree.empty.map((line, i) => (
            <div key={i}>{line}</div>
          ))}
        </div>
      )}
      {rows.map(({ node, depth }) => {
        const selected = node.id === selectedId
        const active = selected && focused
        const isDropInto = drop?.id === node.id && drop.pos === 'into'
        return (
          <div
            key={node.id}
            data-id={node.id}
            draggable={renamingId !== node.id}
            onDragStart={(e) => {
              dragId.current = node.id
              e.dataTransfer.effectAllowed = 'move'
              e.dataTransfer.setData('text/plain', node.name)
            }}
            onDragEnd={() => {
              dragId.current = null
              setDrop(null)
            }}
            onDragOver={(e) => {
              if (!dragId.current) return
              e.preventDefault()
              e.stopPropagation()
              setDrop({ id: node.id, pos: dropPosFor(e, node) })
            }}
            onDrop={(e) => {
              e.preventDefault()
              e.stopPropagation()
              performDrop(node.id, dropPosFor(e, node))
            }}
            onMouseDown={() => {
              select(node.id)
              // Clicking a live connection switches to its tab instead of reconnecting.
              if (liveIds.has(node.id)) useStore.getState().focusNode(node.id)
            }}
            // Every second click in a row counts as a double click (2nd, 4th, 6th…): the browser's
            // dblclick fires only on the 2nd, so quick repeated double clicks would be lost.
            onClick={(e) => {
              if (e.detail < 2 || e.detail % 2 !== 0) return
              if ((e.target as HTMLElement).closest('[data-chevron]')) return
              if (node.kind === 'folder') toggleFolder(node.id)
              else useStore.getState().connectNode(node.id)
            }}
            onContextMenu={(e) => {
              e.preventDefault()
              e.stopPropagation()
              select(node.id)
              setMenu({ x: e.clientX, y: e.clientY, node })
            }}
            className="relative flex items-center gap-[5px] rounded-[5px] pr-2"
            style={{
              height: 'var(--row-h)',
              paddingLeft: 4 + depth * 16,
              background: active ? 'var(--accent)' : selected ? 'var(--sel-unfocused)' : undefined,
              color: active ? '#fff' : 'var(--list-text)',
              outline: isDropInto ? '2px solid var(--accent)' : undefined,
              outlineOffset: -2
            }}
          >
            {drop?.id === node.id && drop.pos !== 'into' && (
              <div
                className="pointer-events-none absolute right-1 h-[2px] rounded"
                style={{
                  left: 4 + depth * 16,
                  background: 'var(--accent)',
                  [drop.pos === 'before' ? 'top' : 'bottom']: -1
                }}
              />
            )}
            <span
              data-chevron
              className="flex w-[14px] shrink-0 justify-center"
              style={{ color: active ? '#fff' : 'var(--text-2)' }}
              onMouseDown={(e) => {
                if (node.kind !== 'folder') return
                e.stopPropagation()
                select(node.id)
                toggleFolder(node.id)
              }}
              onClick={(e) => e.stopPropagation()}
            >
              {node.kind === 'folder' && <ChevronIcon open={!node.collapsed} size={12} weight="bold" />}
            </span>
            <NodeIcon
              kind={node.kind}
              size={settings.listIconSize}
              weight={settings.iconWeight}
              live={liveIds.has(node.id)}
              color={active ? '#fff' : iconColor(node.kind)}
            />
            {renamingId === node.id ? (
              <RenameField
                initial={node.name}
                onDone={(v) => (v === null ? setRenaming(null) : rename(node.id, v))}
              />
            ) : (
              <span
                className="min-w-0 flex-1 truncate"
                style={{ fontWeight: liveIds.has(node.id) ? 'max(600, calc(var(--list-weight, 400) + 200))' : undefined }}
              >
                {node.name || L.common.unnamed}
              </span>
            )}
          </div>
        )
      })}
      {menu && (
        <ContextMenu x={menu.x} y={menu.y} items={menuItems(menu.node)} onClose={() => setMenu(null)} />
      )}
    </div>
  )
}

function RenameField({ initial, onDone }: { initial: string; onDone: (v: string | null) => void }) {
  const ref = useRef<HTMLInputElement>(null)
  const done = useRef(false)
  useEffect(() => {
    ref.current?.focus()
    ref.current?.select()
  }, [])
  const finish = (v: string | null) => {
    if (done.current) return
    done.current = true
    onDone(v)
  }
  return (
    <input
      ref={ref}
      defaultValue={initial}
      className="min-w-0 flex-1 rounded-[3px] px-1 outline-none"
      style={{ background: 'var(--field)', color: 'var(--text)', boxShadow: '0 0 0 2px var(--accent)', height: 18 }}
      onMouseDown={(e) => e.stopPropagation()}
      onKeyDown={(e) => {
        e.stopPropagation()
        if (e.key === 'Enter') finish(e.currentTarget.value)
        if (e.key === 'Escape') finish(null)
      }}
      onBlur={(e) => finish(e.currentTarget.value)}
    />
  )
}
