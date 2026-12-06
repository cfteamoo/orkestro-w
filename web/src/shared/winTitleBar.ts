import { wantsLightText, STANDARD_TAB_BAR } from './theme'

// Orkestro for Windows: the tab bar and Windows' own minimize / maximize / close drawn over its
// right end (titleBarOverlay) are one strip of one colour. The tab bar's colour is also in
// styles.css (--win-tabbar); a test keeps the two the same.

export const WIN_TAB_BAR = { light: STANDARD_TAB_BAR, dark: '#1e1e1e' }

/** The tab bar is 38 px with its bottom line inside; the buttons stop 1 px above, so the line runs on. */
export const WIN_BUTTONS_HEIGHT = 37

/** The dialog backdrop (Modal in ui.tsx): black at this opacity over the window. */
export const MODAL_DIM = 0.25

/** A colour under the dialog backdrop: black at `alpha` over `hex` (#rrggbb). */
export function dimmed(hex: string, alpha = MODAL_DIM): string {
  const n = parseInt(hex.slice(1), 16)
  const ch = [(n >> 16) & 255, (n >> 8) & 255, n & 255].map((c) => Math.round(c * (1 - alpha)))
  return '#' + ch.map((c) => c.toString(16).padStart(2, '0')).join('')
}

/**
 * Colours of Windows' buttons: the tab bar's (`bar`, the colour chosen in Settings → Theme; null —
 * the standard one), darkened like the window while a dialog is open.
 */
export function winTitleBarOverlay(
  dark: boolean,
  dialog: boolean,
  bar: string | null = null
): { color: string; symbolColor: string; height: number } {
  const color = bar ?? (dark ? WIN_TAB_BAR.dark : WIN_TAB_BAR.light)
  const symbolColor = wantsLightText(color) ? '#ffffff' : '#000000'
  return {
    color: dialog ? dimmed(color) : color,
    symbolColor: dialog ? dimmed(symbolColor) : symbolColor,
    height: WIN_BUTTONS_HEIGHT
  }
}
