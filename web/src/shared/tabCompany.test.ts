import { describe, expect, it } from 'vitest'
import type { TreeNode } from './model'
import { plainName, tabCompanies } from './tabCompany'

const folder = (id: string, name: string) => ({ id, kind: 'folder', name, parentId: null }) as unknown as TreeNode
const conn = (id: string, name: string, parentId: string | null) => ({ id, kind: 'rdp', name, parentId }) as unknown as TreeNode

const nodes = [
  folder('f1', 'Альфа (AB-04)'),
  folder('f2', 'Бета'),
  conn('a', 'Terminal', 'f1'),
  conn('b', 'terminal', 'f2'),
  conn('c', 'Terminal', 'f1'),
  conn('d', 'Сигма', 'f2'),
  conn('r', 'Terminal', null)
]
const tab = (id: string, nodeId: string, title: string) => ({ id, nodeId, title })

describe('company on a tab', () => {
  it('out of the box shows only where two tabs of the same name come from different folders', () => {
    const tabs = [{ id: 'home', title: 'Home' }, tab('1', 'a', 'Terminal'), tab('2', 'b', 'terminal'), tab('3', 'd', 'Сигма')]
    expect([...tabCompanies(tabs, nodes, 'same', true)]).toEqual([
      ['1', 'Альфа'],
      ['2', 'Бета']
    ])
  })
  it('two tabs of the same name from one folder get none, and one left alone loses it', () => {
    expect(tabCompanies([tab('1', 'a', 'Terminal'), tab('2', 'c', 'Terminal')], nodes, 'same', true).size).toBe(0)
    expect(tabCompanies([tab('1', 'a', 'Terminal')], nodes, 'same', true).size).toBe(0)
  })
  it('always / never, with brackets kept when asked; a connection at the root has none', () => {
    const tabs = [tab('1', 'a', 'Terminal'), tab('3', 'd', 'Сигма'), tab('4', 'r', 'Terminal')]
    expect([...tabCompanies(tabs, nodes, 'always', false)]).toEqual([
      ['1', 'Альфа (AB-04)'],
      ['3', 'Бета']
    ])
    expect(tabCompanies(tabs, nodes, 'never', true).size).toBe(0)
  })
  it('plain names drop the brackets, unless nothing is left', () => {
    expect(plainName('Company (admin)')).toBe('Company')
    expect(plainName('(admin)')).toBe('(admin)')
    expect(plainName('Дельта Тех(AB-12, 14)')).toBe('Дельта Тех')
    expect(plainName('Other')).toBe('Other')
  })
})
