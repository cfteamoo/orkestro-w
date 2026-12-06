import { describe, it, expect } from 'vitest'
import { dropTarget, dropBefore, type TabBox } from './tabDrop'

// Home at 8–40, then three tabs 100 px wide with 4 px gaps; the free space starts at 356.
const boxes: TabBox[] = [
  { id: 'home', left: 8, right: 40, home: true },
  { id: 'a', left: 44, right: 144, home: false },
  { id: 'b', left: 148, right: 248, home: false },
  { id: 'c', left: 252, right: 352, home: false }
]
const order = boxes.map((b) => b.id)

describe('where a dragged tab lands', () => {
  it('released over the free space after the tabs: at the end', () => {
    expect(dropTarget(boxes, 600, 'a')).toEqual({ id: null, side: 'after' })
    expect(dropTarget(boxes, 352, 'a')).toEqual({ id: null, side: 'after' })
  })

  it('over a tab: its left half before it, its right half after it', () => {
    expect(dropTarget(boxes, 160, 'a')).toEqual({ id: 'b', side: 'before' })
    expect(dropTarget(boxes, 240, 'a')).toEqual({ id: 'b', side: 'after' })
  })

  it('in the gap between two tabs: before the next one', () => {
    expect(dropTarget(boxes, 250, 'a')).toEqual({ id: 'c', side: 'before' })
  })

  it('the dragged tab’s own place: before the next tab (it stays)', () => {
    const at = dropTarget(boxes, 100, 'a')
    expect(at).toEqual({ id: 'b', side: 'before' })
    expect(dropBefore(order, 'a', at)).toBe('b')
  })

  it('over Home: after it, never before', () => {
    expect(dropTarget(boxes, 10, 'c')).toEqual({ id: 'home', side: 'after' })
    expect(dropBefore(order, 'c', { id: 'home', side: 'after' })).toBe('a')
  })

  it('moveTab gets the tab to go before, null for the end, undefined when nothing moves', () => {
    expect(dropBefore(order, 'a', { id: null, side: 'after' })).toBeNull()
    expect(dropBefore(order, 'a', { id: 'c', side: 'after' })).toBeNull()
    expect(dropBefore(order, 'c', { id: 'a', side: 'before' })).toBe('a')
    expect(dropBefore(order, 'b', { id: 'a', side: 'after' })).toBeUndefined() // right after a already
  })
})
