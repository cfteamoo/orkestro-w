import { useEffect, useRef, useState } from 'react'
import { createPortal } from 'react-dom'
import { IS_NATIVE } from '../native/host'
import { showNativeMenu } from '../native/menu'

export interface MenuItem {
  label: string
  shortcut?: string
  onClick?: () => void
  danger?: boolean
  disabled?: boolean
  /** Opens a submenu on hover (▸). */
  submenu?: MenuEntry[]
  /** Up to two lines, cut with "…" after that (else one line). */
  wrap?: boolean
  /** Tooltip, e.g. the full text of a cut label. */
  title?: string
}
export type MenuEntry = MenuItem | 'separator'

interface Props {
  x: number
  y: number
  items: MenuEntry[]
  onClose: () => void
  /** x is the menu's right edge (a menu under a button at the right of the window). */
  alignRight?: boolean
  /** Fixed width in px (for items that wrap). */
  width?: number
}

/** macOS-style context menu: the highlighted item is solid accent with white text. */
export function ContextMenu(props: Props & { nested?: boolean }) {
  // Orkestro for Windows: a real Windows menu, shown by Windows (nothing drawn by the page).
  return IS_NATIVE && !props.nested ? <NativeContextMenu {...props} /> : <PageContextMenu {...props} />
}

function NativeContextMenu({ x, y, items, onClose, alignRight }: Props) {
  useEffect(() => {
    let done = false
    void showNativeMenu(x, y, items, !!alignRight).then((chosen) => {
      if (done) return
      done = true
      onClose()
      chosen?.onClick?.()
    })
    return () => {
      done = true
    }
    // The menu is shown once, where it was asked for.
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [])
  return null
}

function PageContextMenu({ x, y, items, onClose, nested, alignRight, width }: Props & { nested?: boolean }) {
  const ref = useRef<HTMLDivElement>(null)
  const [pos, setPos] = useState({ x, y })
  const [hover, setHover] = useState<number | null>(null)
  const [sub, setSub] = useState<{ index: number; x: number; y: number } | null>(null)

  useEffect(() => {
    const el = ref.current
    if (el) {
      const r = el.getBoundingClientRect()
      setPos({
        x: Math.max(6, Math.min(alignRight ? x - r.width : x, window.innerWidth - r.width - 6)),
        y: Math.min(y, window.innerHeight - r.height - 6)
      })
    }
    const close = (e: Event) => {
      if (e instanceof KeyboardEvent && e.key !== 'Escape') return
      onClose()
    }
    const down = (e: MouseEvent) => {
      // Clicks inside any menu (this one or its submenu) don't close it.
      if (!(e.target as HTMLElement).closest?.('[data-context-menu]')) onClose()
    }
    if (nested) return // the top menu handles closing
    window.addEventListener('mousedown', down)
    window.addEventListener('keydown', close)
    window.addEventListener('blur', onClose)
    return () => {
      window.removeEventListener('mousedown', down)
      window.removeEventListener('keydown', close)
      window.removeEventListener('blur', onClose)
    }
  }, [x, y, onClose, nested, alignRight])

  return (
    <div
      ref={ref}
      data-context-menu
      data-native-overlay=""
      className="no-drag fixed z-50 min-w-[200px] rounded-[7px] p-[5px] shadow-xl"
      style={{
        left: pos.x,
        top: pos.y,
        width,
        background: 'color-mix(in srgb, var(--card) 92%, transparent)',
        backdropFilter: 'blur(20px)',
        border: '0.5px solid var(--card-border)'
      }}
    >
      {items.map((it, i) =>
        it === 'separator' ? (
          <div key={i} className="mx-2 my-[5px] h-px" style={{ background: 'var(--separator)' }} />
        ) : (
          <div
            key={i}
            onMouseEnter={(e) => {
              setHover(i)
              if (it.submenu && !it.disabled) {
                const r = e.currentTarget.getBoundingClientRect()
                setSub({ index: i, x: r.right + 2, y: r.top - 5 })
              } else setSub(null)
            }}
            onMouseLeave={() => !it.submenu && setHover(null)}
            onMouseUp={() => {
              if (it.disabled || it.submenu) return
              onClose()
              it.onClick?.()
            }}
            title={it.title}
            className={`flex items-center justify-between gap-6 rounded-[4px] px-2 ${it.wrap ? 'min-h-[22px] py-[3px] leading-[16px]' : 'h-[22px]'}`}
            style={{
              background: hover === i && !it.disabled ? 'var(--accent)' : undefined,
              color: hover === i && !it.disabled ? '#fff' : it.disabled ? 'var(--text-3)' : it.danger ? '#ff3b30' : 'var(--text)'
            }}
          >
            <span
              style={
                it.wrap
                  ? { display: '-webkit-box', WebkitLineClamp: 2, WebkitBoxOrient: 'vertical', overflow: 'hidden', overflowWrap: 'anywhere' }
                  : undefined
              }
            >
              {it.label}
            </span>
            {it.shortcut && <span style={{ opacity: 0.6 }}>{it.shortcut}</span>}
            {it.submenu && <span style={{ opacity: 0.6 }}>▸</span>}
          </div>
        )
      )}
      {sub && (() => {
        const it = items[sub.index]
        return it && it !== 'separator' && it.submenu ? (
          // Portal: the menu's backdrop-filter would otherwise position the submenu relative to it.
          createPortal(<ContextMenu nested x={sub.x} y={sub.y} items={it.submenu} onClose={onClose} />, document.body)
        ) : null
      })()}
    </div>
  )
}
