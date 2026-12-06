// Giving a session view the keyboard after a tab was chosen.

/**
 * Run `focus` once the current click is over. A view that focused itself inside the mousedown
 * that switched the tab would lose the keyboard again right away: the browser then focuses what
 * was clicked (the tab bar, the tree). An open dialog keeps the keyboard. Returns a cancel.
 */
export function focusSoon(focus: () => void): () => void {
  const frame = requestAnimationFrame(() => {
    if (document.querySelector('[data-modal]')) return
    focus()
  })
  return () => cancelAnimationFrame(frame)
}
