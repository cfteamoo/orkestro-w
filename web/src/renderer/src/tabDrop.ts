// Where a tab dragged along the tab bar lands. Pure, so it is tested without a window.

/** Before or after a tab; id null = at the end, past the last tab. */
export interface DropAt {
  id: string | null
  side: 'before' | 'after'
}

/** A tab's place in the bar, in pixels (from getBoundingClientRect). */
export interface TabBox {
  id: string
  left: number
  right: number
  /** Home stays first: nothing goes before it. */
  home: boolean
}

/**
 * The drop position for the pointer at x, given the tabs in their order. The dragged tab itself
 * is skipped (it follows the pointer), so its old place means "before the next tab".
 */
export function dropTarget(boxes: TabBox[], x: number, dragged: string): DropAt {
  for (const b of boxes) {
    if (b.id === dragged || x >= b.right) continue
    return { id: b.id, side: b.home || x > (b.left + b.right) / 2 ? 'after' : 'before' }
  }
  return { id: null, side: 'after' }
}

/**
 * The tab the dropped tab goes before (null = at the end), for the store's moveTab; undefined =
 * it would land where it is already.
 */
export function dropBefore(order: string[], dragged: string, at: DropAt): string | null | undefined {
  const before = at.id === null ? null : at.side === 'before' ? at.id : (order[order.indexOf(at.id) + 1] ?? null)
  return before === dragged ? undefined : before
}
