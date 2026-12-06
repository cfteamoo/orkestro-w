// macOS or Windows (Orkestro for Windows), for the few places where the renderer differs.

import { isWindows } from '@shared/platform'

export const IS_WIN = isWindows()

/** The command key of the system: ⌘ on macOS, Ctrl on Windows. */
export function mod(e: { metaKey: boolean; ctrlKey: boolean }): boolean {
  return IS_WIN ? e.ctrlKey : e.metaKey
}

/** A shortcut as the system writes it in menus. */
export function keyLabel(mac: string, win: string): string {
  return IS_WIN ? win : mac
}
