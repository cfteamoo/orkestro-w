// System Settings-style elements: grouped cards, rows with controls on the right, hints.
//
// Row layout (the same in every dialog): label and hint on the left; on the right a control
// column of one fixed width, flush with the card's right edge, so every field starts and ends on
// the same line. Small icon buttons (copy, show password) sit inside the field at its right end.
import { createContext, useContext, useEffect } from 'react'
import { ResetIcon } from '../icons'
import { useT } from '../i18n'
import { mod, IS_WIN } from '../platform'
import { MODAL_DIM, WIN_BUTTONS_HEIGHT } from '@shared/winTitleBar'
import { IS_NATIVE } from '../native/host'

/** Orkestro for Windows: a card's rows are cards of their own, as in Windows 11's Settings. */
const InCard = createContext(false)

// Windows draws its own minimize / maximize / close over the window, out of reach of the dialog
// backdrop: the main process darkens them while at least one dialog is open.
let openDialogs = 0
function useDarkenWindowButtons(): void {
  useEffect(() => {
    if (!IS_WIN) return
    if (openDialogs++ === 0) window.orkestro.app.dialogShown(true)
    return () => {
      if (--openDialogs === 0) window.orkestro.app.dialogShown(false)
    }
  }, [])
}

export function Modal({
  width,
  height,
  onClose,
  onEnter,
  children
}: {
  width: number
  height?: number
  onClose: () => void
  /** Enter presses the dialog's main button (Save / Done). */
  onEnter?: () => void
  children: React.ReactNode
}) {
  useEffect(() => {
    const onKey = (e: KeyboardEvent) => {
      if (e.key === 'Escape') onClose()
      if (e.key !== 'Enter' || !onEnter || e.isComposing) return
      const t = e.target as HTMLElement | null
      if (t?.tagName === 'TEXTAREA' && !mod(e)) return // a new line; ⌘Enter saves
      if (t?.closest('[data-own-enter]')) return // a field whose Enter does something else
      e.preventDefault()
      e.stopPropagation()
      onEnter()
    }
    // Capture: before a focused button would take Enter as a click.
    window.addEventListener('keydown', onKey, true)
    return () => window.removeEventListener('keydown', onKey, true)
  }, [onClose, onEnter])
  useDarkenWindowButtons()
  return (
    // no-drag: a window-drag area under a dialog would take its clicks (Electron, 1.27).
    // Windows: Windows' own buttons are drawn over the window's top strip, above everything, so a
    // dialog stays below it (WIN_BUTTONS_HEIGHT) and gets shorter when the window is low.
    <div
      data-modal=""
      className="no-drag fixed inset-0 z-40 flex items-center justify-center"
      style={{ background: `rgba(0,0,0,${MODAL_DIM})`, paddingTop: IS_WIN ? WIN_BUTTONS_HEIGHT + 1 : 0 }}
    >
      <div
        className="flex flex-col overflow-hidden rounded-[12px] shadow-2xl"
        style={{
          width,
          height,
          maxHeight: IS_WIN ? `calc(100vh - ${WIN_BUTTONS_HEIGHT + 1 + 20}px)` : 'calc(100vh - 40px)',
          background: 'var(--group-bg)',
          border: '0.5px solid var(--card-border)'
        }}
      >
        {children}
      </div>
    </div>
  )
}

export function Card({ title, hint, children }: { title?: string; hint?: string; children: React.ReactNode }) {
  return (
    <section className="mb-5">
      {title && <h3 className="mb-[2px] px-1 text-[13px] font-semibold">{title}</h3>}
      {hint && (
        <p className="mb-2 px-1 text-[11px]" style={{ color: 'var(--text-2)' }}>
          {hint}
        </p>
      )}
      {IS_NATIVE ? (
        <InCard.Provider value>
          <div className="flex flex-col gap-[3px]">{children}</div>
        </InCard.Provider>
      ) : (
        <div
          className="overflow-hidden rounded-[9px]"
          style={{ background: 'var(--card)', border: '0.5px solid var(--card-border)' }}
        >
          {children}
        </div>
      )}
    </section>
  )
}

export interface RowLayout {
  /** Width of the control column in px. */
  control: number
}

const RowLayoutContext = createContext<RowLayout>({ control: 250 })

/** Sets the row layout for a dialog (control column width, icon slot). */
export function RowLayoutProvider({ layout, children }: { layout: RowLayout; children: React.ReactNode }) {
  return <RowLayoutContext.Provider value={layout}>{children}</RowLayoutContext.Provider>
}

export function Row({
  label,
  hint,
  actions,
  actionsCount = 1,
  end,
  children
}: {
  label: string
  hint?: string
  /** Icon buttons shown inside the field, at its right end. */
  actions?: React.ReactNode
  /** How many icon buttons are in `actions` (room kept for them inside the field). */
  actionsCount?: number
  /** Put the controls at the right end of the column (buttons, toggles). */
  end?: boolean
  children: React.ReactNode
}) {
  const layout = useContext(RowLayoutContext)
  const card = useContext(InCard)
  return (
    // The hint is a line of its own under the label and the control, across the whole card, so
    // it is never cut.
    <div
      className={card ? 'rounded-[4px] px-3 py-[8px]' : 'px-3 py-[6px] [&+&]:border-t'}
      style={card ? { background: 'var(--card)', border: '1px solid var(--card-border)' } : { borderColor: 'var(--separator)' }}
    >
      <div className="flex min-h-[26px] items-center gap-4">
        <div className="min-w-0 flex-1">{label}</div>
        <div
          className={`relative flex shrink-0 items-center gap-2 ${end ? 'justify-end' : 'justify-start'}`}
          style={{ width: layout.control }}
        >
          {actions ? (
            <div className="relative flex w-full items-center">
              {/* The field keeps room on the right for its buttons. */}
              <div className="w-full" style={{ ['--field-actions' as string]: `${actionsCount * 24 + 8}px` }}>
                {children}
              </div>
              <div className="absolute right-[3px] top-1/2 flex -translate-y-1/2 items-center">{actions}</div>
            </div>
          ) : (
            children
          )}
        </div>
      </div>
      {hint && (
        <div className="mt-[3px] mb-[1px] text-[11px] leading-[15px]" style={{ color: 'var(--text-2)' }}>
          {hint}
        </div>
      )}
    </div>
  )
}

/** A full-width row with a slider: label and value on top, the track below, end labels under it. */
export function SliderRow({
  label,
  value,
  min,
  max,
  step,
  marks,
  hint,
  format,
  onChange,
  toTrack,
  fromTrack
}: {
  label: string
  value: number
  min: number
  max: number
  step: number
  /** Labels under the track: left, middle, right. */
  marks?: [string, string, string]
  hint?: string
  format: (v: number) => string
  onChange: (v: number) => void
  /** Non-linear scales: value → track position (min..max of the track) and back. */
  toTrack?: (v: number) => number
  fromTrack?: (p: number) => number
}) {
  const pos = toTrack ? toTrack(value) : value
  return (
    <div className="px-3 py-[10px] [&+&]:border-t" style={{ borderColor: 'var(--separator)' }}>
      <div className="flex items-center justify-between">
        <span>{label}</span>
        <span style={{ color: 'var(--text-2)' }}>{format(value)}</span>
      </div>
      <input
        type="range"
        className="mt-2 w-full"
        style={{ accentColor: 'var(--accent)' }}
        min={min}
        max={max}
        step={step}
        value={pos}
        onChange={(e) => onChange(fromTrack ? fromTrack(Number(e.target.value)) : Number(e.target.value))}
      />
      {marks && (
        <div className="flex justify-between text-[11px]" style={{ color: 'var(--text-2)' }}>
          <span>{marks[0]}</span>
          <span>{marks[1]}</span>
          <span>{marks[2]}</span>
        </div>
      )}
      {hint && (
        <div className="mt-1 text-[11px]" style={{ color: 'var(--text-2)' }}>
          {hint}
        </div>
      )}
    </div>
  )
}

export function Toggle({ value, onChange, disabled }: { value: boolean; onChange: (v: boolean) => void; disabled?: boolean }) {
  if (IS_NATIVE) return <WinToggle value={value} onChange={onChange} disabled={disabled} />
  return (
    <button
      role="switch"
      aria-checked={value}
      disabled={disabled}
      onClick={() => onChange(!value)}
      className="relative h-[22px] w-[38px] shrink-0 rounded-full transition-colors"
      style={{ background: value ? 'var(--accent)' : 'rgba(120,120,128,0.32)', opacity: disabled ? 0.4 : 1 }}
    >
      <span
        className="absolute top-[2px] h-[18px] w-[18px] rounded-full bg-white shadow transition-[left]"
        style={{ left: value ? 18 : 2 }}
      />
    </button>
  )
}

/** Windows 11's toggle switch: On / Off at its left, a small round knob, an outline when off. */
function WinToggle({ value, onChange, disabled }: { value: boolean; onChange: (v: boolean) => void; disabled?: boolean }) {
  const L = useT()
  return (
    <button
      role="switch"
      aria-checked={value}
      disabled={disabled}
      onClick={() => onChange(!value)}
      className="group flex shrink-0 items-center gap-[10px]"
      style={{ opacity: disabled ? 0.4 : 1 }}
    >
      <span className="text-[12px]" style={{ color: 'var(--text-2)' }}>
        {value ? L.native.toggleOn : L.native.toggleOff}
      </span>
      <span
        className="relative h-[20px] w-[40px] rounded-full transition-colors"
        style={{ background: value ? 'var(--accent)' : 'transparent', boxShadow: value ? undefined : 'inset 0 0 0 1px var(--text-2)' }}
      >
        <span
          className="absolute top-1/2 h-[12px] w-[12px] -translate-y-1/2 rounded-full transition-all group-enabled:group-hover:h-[14px] group-enabled:group-hover:w-[14px]"
          style={{ left: value ? 'calc(100% - 16px)' : 4, background: value ? '#ffffff' : 'var(--text-2)' }}
        />
      </span>
    </button>
  )
}

export function Select<T extends string>({
  value,
  options,
  onChange,
  disabled
}: {
  value: T
  options: { value: T; label: string }[]
  onChange: (v: T) => void
  disabled?: boolean
}) {
  return (
    <select
      value={value}
      onChange={(e) => onChange(e.target.value as T)}
      disabled={disabled}
      className="mac-field w-full"
      style={disabled ? { opacity: 0.5 } : undefined}
    >
      {options.map((o) => (
        <option key={o.value} value={o.value}>
          {o.label}
        </option>
      ))}
    </select>
  )
}

/**
 * An inherited value shows as grey "Default (…)"; an own value gets a ↺ reset button.
 * Used in connection and folder settings.
 */
export function InheritedSelect<T extends string>({
  value,
  inheritedLabel,
  options,
  onChange
}: {
  value: T | 'default'
  inheritedLabel: string
  options: { value: T; label: string }[]
  onChange: (v: T | 'default') => void
}) {
  const isDefault = value === 'default'
  const L = useT()
  return (
    <>
      {/* The reset button sits just left of the column, so the field keeps its width. */}
      {!isDefault && (
        <button
          title={L.common.resetToDefault}
          onClick={() => onChange('default')}
          className="absolute -left-[22px] top-1/2 -translate-y-1/2"
          style={{ color: 'var(--text-2)' }}
        >
          <ResetIcon size={14} />
        </button>
      )}
      <select
        value={value}
        onChange={(e) => onChange(e.target.value as T | 'default')}
        className="mac-field w-full"
        style={{ color: isDefault ? 'var(--text-2)' : undefined }}
      >
        <option value="default">{L.common.default(inheritedLabel)}</option>
        {options.map((o) => (
          <option key={o.value} value={o.value}>
            {o.label}
          </option>
        ))}
      </select>
    </>
  )
}

export function SegTabs<T extends string>({
  value,
  tabs,
  onChange
}: {
  value: T
  tabs: { value: T; label: string }[]
  onChange: (v: T) => void
}) {
  return (
    <div className="inline-flex rounded-[7px] p-[2px]" style={{ background: 'rgba(120,120,128,0.14)' }}>
      {tabs.map((t) => (
        <button
          key={t.value}
          onClick={() => onChange(t.value)}
          className="h-[22px] rounded-[5px] px-3"
          style={{
            background: value === t.value ? 'var(--card)' : undefined,
            boxShadow: value === t.value ? '0 1px 2px rgba(0,0,0,0.12)' : undefined
          }}
        >
          {t.label}
        </button>
      ))}
    </div>
  )
}
