// Icon colors in the connection list: the macOS accent, a palette color or one of your own.
import { ICON_PALETTE } from './icons'

/** Palette index of "your own color" (−1 is the macOS accent, 0… the palette). */
export const CUSTOM_COLOR = -2

const HEX = /^#[0-9a-f]{6}$/i

/** Palette index → color. Your own color not picked yet (or not a #rrggbb): the accent. */
export function paletteColor(idx: number, accent: string, custom = ''): string {
  if (idx === CUSTOM_COLOR) return HEX.test(custom) ? custom : accent
  return idx >= 0 ? (ICON_PALETTE[idx]?.color ?? accent) : accent
}
