// Orkestro for Windows: the ☰ button that opens the app menu (the window has no menu row, like
// Chrome). Alt pressed and released alone opens it too, as Alt opens a menu row in Windows apps.

import { useEffect } from 'react'
import { MenuIcon } from '../icons'
import { useT } from '../i18n'

/** Open the menu under the visible ☰ button. */
function openMenu(button: HTMLElement): void {
  const r = button.getBoundingClientRect()
  window.orkestro.app.popupMenu(r.left, r.bottom + 2)
}

export function WinMenuButton({ size, width, height }: { size: number; width: number; height: number }) {
  const L = useT()
  return (
    <button
      data-win-menu=""
      title={L.menu.title}
      onClick={(e) => openMenu(e.currentTarget)}
      className="no-drag mr-auto flex shrink-0 items-center justify-center rounded-[6px] hover:bg-[var(--hover)]"
      style={{ width, height, color: 'var(--text)' }}
    >
      <MenuIcon size={size} />
    </button>
  )
}

/**
 * Alt alone (pressed and released with nothing else) opens the menu — except in an RDP desktop or a
 * terminal, where the key belongs to the server.
 */
export function useAltOpensMenu(enabled: boolean): void {
  useEffect(() => {
    if (!enabled) return
    let alone = false
    const down = (e: KeyboardEvent) => {
      alone = e.key === 'Alt' && !e.repeat ? true : false
    }
    const up = (e: KeyboardEvent) => {
      if (e.key !== 'Alt' || !alone) return
      alone = false
      const active = document.activeElement
      if (active?.closest('canvas, .xterm')) return
      const button = [...document.querySelectorAll<HTMLElement>('[data-win-menu]')].find((b) => b.offsetParent !== null)
      if (button) {
        e.preventDefault()
        openMenu(button)
      }
    }
    window.addEventListener('keydown', down, true)
    window.addEventListener('keyup', up, true)
    return () => {
      window.removeEventListener('keydown', down, true)
      window.removeEventListener('keyup', up, true)
    }
  }, [enabled])
}
