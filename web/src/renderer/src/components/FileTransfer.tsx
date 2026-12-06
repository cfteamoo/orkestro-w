import { useEffect, useRef, useState } from 'react'
import { SpeedMeter } from '@shared/clipfiles'
import { formatBytes } from '@shared/i18n'
import { useStore } from '../store'
import { useT } from '../i18n'
import { CloseIcon } from '../icons'

const DONE_HIDE_MS = 6000
const ERROR_HIDE_MS = 10000

/** Clipboard file transfer card of an RDP session (shown in the notification corner, see App). */
export function FileTransfer({ sessionId }: { sessionId: string }) {
  const t = useStore((s) => s.fileTransfers[sessionId])
  const autoMb = useStore((s) => s.settings.rdpAutoDownloadMb)
  const L = useT()
  const fb = (n: number) => formatBytes(n, L)
  const meter = useRef<{ key: string; m: SpeedMeter } | null>(null)
  const [, tick] = useState(0)

  // A new transfer (direction + label) starts a new speed measurement.
  let speed = 0
  if (t && t.kind === 'progress') {
    const key = `${t.direction}:${t.label}:${t.total}`
    if (meter.current?.key !== key) meter.current = { key, m: new SpeedMeter() }
    meter.current.m.add(Date.now(), t.done)
    speed = meter.current.m.bytesPerSecond
  }

  // Results go away by themselves.
  useEffect(() => {
    if (!t || (t.kind !== 'done' && t.kind !== 'error')) return
    const shown = t
    const timer = setTimeout(
      () => {
        if (useStore.getState().fileTransfers[sessionId] === shown) {
          useStore.getState().setFileTransfer({ sessionId, kind: 'clear' })
        }
      },
      t.kind === 'done' ? DONE_HIDE_MS : ERROR_HIDE_MS
    )
    return () => clearTimeout(timer)
  }, [t, sessionId])

  // Keep the speed readout fresh when progress pauses.
  useEffect(() => {
    if (t?.kind !== 'progress') return
    const i = setInterval(() => tick((n) => n + 1), 1000)
    return () => clearInterval(i)
  }, [t?.kind])

  if (!t) return null
  const close = () => useStore.getState().setFileTransfer({ sessionId, kind: 'clear' })
  const rdp = window.orkestro.rdp

  let title: string
  let detail: React.ReactNode = null
  let bar: number | null = null
  let actions: React.ReactNode = null
  let closable = true

  if (t.kind === 'offer') {
    title = L.files.copiedOnServer(t.label)
    detail = autoMb > 0 ? L.files.bigSet(fb(t.bytes), fb(autoMb * 1024 * 1024)) : L.files.askSet(fb(t.bytes))
    actions = (
      <>
        <Btn onClick={() => rdp.filesDismiss(sessionId)}>{L.files.notNeeded}</Btn>
        <Btn primary onClick={() => rdp.filesDownload(sessionId)}>
          {L.common.download}
        </Btn>
      </>
    )
    closable = false
  } else if (t.kind === 'progress') {
    const down = t.direction === 'download'
    title = down ? L.files.downloading(t.label) : L.files.uploading(t.label)
    bar = t.total > 0 ? Math.min(1, t.done / t.total) : 0
    const rate = speed > 0 ? ` · ${L.files.perSecond(fb(Math.round(speed)))}` : ''
    detail = L.files.progress(fb(t.done), fb(t.total)) + rate
    if (down) actions = <Btn onClick={() => rdp.filesDismiss(sessionId)}>{L.common.cancel}</Btn>
    closable = !down
  } else if (t.kind === 'done') {
    if (t.direction === 'download') {
      title = L.files.downloaded(t.label)
      detail = L.files.pasteInFinder
    } else {
      title = L.files.sent(t.label)
      detail = fb(t.total)
    }
  } else {
    title = t.message.startsWith('image-') ? L.files.imageFailed : L.files.failed
    detail = L.files.errors[t.message] ?? t.message
  }

  return (
    <div
      className="pointer-events-auto rounded-[10px] px-3.5 py-3 text-[12px] shadow-lg"
      style={{
        background: 'color-mix(in srgb, var(--card) 96%, transparent)',
        border: '0.5px solid var(--card-border)',
        color: 'var(--text)',
        backdropFilter: 'blur(12px)'
      }}
      onMouseDown={(e) => e.stopPropagation()}
    >
      <div className="flex items-start gap-2">
        <div className="min-w-0 flex-1">
          <div className="truncate font-medium" title={title}>
            {title}
          </div>
          {detail && (
            <div className="mt-0.5 break-words opacity-60" style={t.kind === 'error' ? { color: '#ff453a', opacity: 1 } : undefined}>
              {detail}
            </div>
          )}
        </div>
        {closable && (
          <button className="shrink-0 rounded p-0.5 opacity-50 hover:opacity-100" onClick={close} title={L.common.close}>
            <CloseIcon size={12} />
          </button>
        )}
      </div>
      {bar !== null && (
        <div className="mt-2 h-[4px] overflow-hidden rounded-full" style={{ background: 'var(--separator)' }}>
          <div
            className="h-full rounded-full transition-[width] duration-150"
            style={{ width: `${Math.round(bar * 100)}%`, background: 'var(--accent)' }}
          />
        </div>
      )}
      {actions && <div className="mt-2.5 flex justify-end gap-2">{actions}</div>}
    </div>
  )
}

function Btn({ primary, onClick, children }: { primary?: boolean; onClick: () => void; children: React.ReactNode }) {
  return (
    <button
      onClick={onClick}
      className="rounded-[6px] px-3 py-1 text-[12px]"
      style={
        primary
          ? { background: 'var(--accent)', color: '#fff' }
          : { background: 'var(--hover)', border: '0.5px solid var(--card-border)', color: 'var(--text)' }
      }
    >
      {children}
    </button>
  )
}
