import { describe, it, expect } from 'vitest'
import type { TreeNode, FolderNode, RdpNode, SshNode, FtpNode } from './model'
import {
  childrenOf,
  removeNode,
  moveNode,
  ancestry,
  expandTo,
  resolveInherited,
  searchNodes
} from './tree'

const f = (id: string, parentId: string | null = null, order = 0): FolderNode => ({
  id, kind: 'folder', name: id, parentId, order
})
const r = (id: string, parentId: string | null = null, order = 0): RdpNode => ({
  id, kind: 'rdp', name: id, parentId, order, host: `${id}.local`, port: 3389,
  username: 'admin', domain: '', password: null
})
const s = (id: string, parentId: string | null = null, order = 0): SshNode => ({
  id, kind: 'ssh', name: id, parentId, order, host: `${id}.local`, port: 22,
  username: 'root', password: null
})

describe('sorting', () => {
  const nodes: TreeNode[] = [s('beta'), r('alpha'), f('zeta'), r('Server10'), r('Server9')]

  it('A–Z: FTP comes after SSH', () => {
    const ftp: FtpNode = { id: 'aftp', kind: 'ftp', name: 'aaa', parentId: null, order: 0, host: 'h', port: 21, username: '', password: null, encryption: 'explicit' }
    expect(childrenOf([...nodes, ftp], null, 'az').map((n) => n.id)).toEqual(['zeta', 'alpha', 'Server9', 'Server10', 'beta', 'aftp'])
  })

  it('A–Z: folders, then RDP, then SSH; natural number order', () => {
    expect(childrenOf(nodes, null, 'az').map((n) => n.id)).toEqual([
      'zeta', 'alpha', 'Server9', 'Server10', 'beta'
    ])
  })

  it('manual: by order', () => {
    const manual = [r('a', null, 2), r('b', null, 0), r('c', null, 1)]
    expect(childrenOf(manual, null, 'manual').map((n) => n.id)).toEqual(['b', 'c', 'a'])
  })
})

describe('remove and move', () => {
  const nodes: TreeNode[] = [f('A'), f('B', 'A'), r('x', 'B'), r('y'), r('z')]

  it('removing a folder removes everything inside', () => {
    expect(removeNode(nodes, 'A').map((n) => n.id)).toEqual(['y', 'z'])
  })

  it('a folder cannot go into its own descendant', () => {
    expect(moveNode(nodes, 'A', 'B', null)).toBe(nodes)
  })

  it('move into a folder before a given node', () => {
    const base: TreeNode[] = [f('F'), r('a', 'F', 0), r('b', 'F', 1), r('c')]
    const moved = moveNode(base, 'c', 'F', 'b')
    expect(childrenOf(moved, 'F', 'manual').map((n) => n.id)).toEqual(['a', 'c', 'b'])
  })
})

describe('showing a connection in the tree', () => {
  it('opens every collapsed folder above it, and nothing else', () => {
    const nodes: TreeNode[] = [
      { ...f('A'), collapsed: true },
      { ...f('B', 'A'), collapsed: true },
      r('x', 'B'),
      { ...f('C'), collapsed: true },
      r('y', 'C')
    ]
    const open = expandTo(nodes, 'x')
    const collapsed = (id: string) => (open.find((n) => n.id === id) as FolderNode).collapsed
    expect([collapsed('A'), collapsed('B'), collapsed('C')]).toEqual([false, false, true])
  })

  it('folders already open: the tree stays the same object', () => {
    const nodes: TreeNode[] = [f('A'), r('x', 'A')]
    expect(expandTo(nodes, 'x')).toBe(nodes)
  })
})

describe('inheritance', () => {
  type WithMode = TreeNode & { mode?: string }
  const nodes: WithMode[] = [
    { ...f('Company'), mode: 'nogfx' },
    f('Sub', 'Company'),
    r('srv', 'Sub'),
    { ...r('own', 'Sub'), mode: 'classic' }
  ]
  const get = (n: TreeNode) => (n as WithMode).mode

  it('own value wins over the folder', () => {
    expect(resolveInherited(nodes, 'own', get, 'auto')).toEqual({ value: 'classic', source: 'own' })
  })
  it('without one — taken from the nearest folder', () => {
    expect(resolveInherited(nodes, 'srv', get, 'auto')).toEqual({ value: 'nogfx', source: 'folder' })
  })
  it('none anywhere — global', () => {
    expect(resolveInherited([r('solo')], 'solo', get, 'auto')).toEqual({ value: 'auto', source: 'global' })
  })
  it('path from the root', () => {
    expect(ancestry(nodes, 'srv').map((n) => n.id)).toEqual(['Company', 'Sub', 'srv'])
  })
})

describe('search', () => {
  it('by name, address and username', () => {
    const nodes: TreeNode[] = [r('web'), s('db'), f('Office')]
    expect(searchNodes(nodes, 'db.loc').map((n) => n.id)).toEqual(['db'])
    expect(searchNodes(nodes, 'ROOT').map((n) => n.id)).toEqual(['db'])
    expect(searchNodes(nodes, 'off').map((n) => n.id)).toEqual(['Office'])
    expect(searchNodes(nodes, '  ')).toEqual([])
  })
})
