// Sidebar toolbar metrics, shared by the sidebar and the main process (which lines the macOS
// window buttons up with the toolbar row).
import type { ToolbarSize } from './model'

/** Toolbar sizes (Settings → Toolbar): icon, button width/height; labels add room below. */
const TB_SIZE: Record<ToolbarSize, { icon: number; w: number; h: number }> = {
  medium: { icon: 18, w: 32, h: 30 },
  large: { icon: 20, w: 36, h: 34 }
}

export function toolbarMetrics(size: ToolbarSize, labels: boolean): { icon: number; w: number; h: number } {
  const m = TB_SIZE[size]
  return labels ? { ...m, w: m.w + 26, h: m.h + 14 } : m
}

/** Height of the toolbar row at the top of the sidebar (the tab bar is as high). */
export function toolbarRowHeight(size: ToolbarSize, labels: boolean): number {
  return Math.max(38, toolbarMetrics(size, labels).h + 10)
}

/** A label under the icons (10 px text + 2 px gap) moves the icon up by half of that. */
const LABEL_SHIFT = 6
/** The top of the window buttons is this far above their centre (measured on the owner's Mac). */
const LIGHT_HALF = 7

/**
 * Where the red/yellow/green buttons go so their centre is on the same horizontal line as the
 * centre of the toolbar icons. Measured on the owner's screenshots of 1.24 (medium and large):
 * the buttons' centre is 7 pt below the y given here.
 */
export function trafficLightPosition(size: ToolbarSize, labels: boolean): { x: number; y: number } {
  const iconCentre = toolbarRowHeight(size, labels) / 2 - (labels ? LABEL_SHIFT : 0)
  return { x: 14, y: Math.round(iconCentre - LIGHT_HALF) }
}
