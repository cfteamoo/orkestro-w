// Orkestro for Windows: a Remote Desktop tab. The picture is Windows' own Remote Desktop client (a
// window of its own, made by the app); this view keeps its place on the page and tells the app
// where that place is, so the client's window sits exactly over it. Connecting, errors and
// "session ended" are shown here, under the hidden client window.

import { useEffect, useRef, useState } from 'react'
import { SessionOverlay } from './SessionOverlay'
import type { Tab } from '../store'
import { takeCreds, useStore } from '../store'
import { focusSoon } from '../focus'
import { on } from '../native/host'

/** Live view metrics, read by the Connection info dialog. */
export interface RdpMetrics {
  remoteW: number
  remoteH: number
  viewW: number
  viewH: number
  dpr: number
  pixelExact: boolean
  highDpi: boolean
  desktopScale: number
}
export const rdpMetrics = new Map<string, RdpMetrics>()

/** Tools → Send Ctrl+Alt+Del. */
export function sendCtrlAltDel(sessionId: string): void {
  window.orkestro.rdp.sendCad(sessionId)
}

export function RdpView({ tab, active }: { tab: Tab; active: boolean }) {
  const wrapRef = useRef<HTMLDivElement>(null)
  const shown = active && tab.status === 'ready'
  // The last picture of the session (taken by the app when its window hides for a dialog or another
  // tab): shown in its place, so there is never an empty area while the window comes and goes.
  const [snapshot, setSnapshot] = useState<string | null>(null)
  useEffect(
    () =>
      on<{ sessionId: string; url: string }>('rdp.snapshot', (e) => {
        if (e.sessionId === tab.id) setSnapshot(e.url)
      }),
    [tab.id]
  )
  useEffect(() => {
    if (tab.status !== 'ready') setSnapshot(null)
  }, [tab.status])

  // Open the session (again after Reconnect: tab.seq changes).
  useEffect(() => {
    const box = wrapRef.current!.getBoundingClientRect()
    const d = window.devicePixelRatio || 1
    const creds = takeCreds(tab.id)
    void window.orkestro.rdp
      .open({
        sessionId: tab.id,
        nodeId: tab.nodeId!,
        width: Math.round(Math.max(640, box.width) * d),
        height: Math.round(Math.max(480, box.height) * d),
        ...creds
      })
      .then((r) => {
        if (!r.ok) useStore.getState().setTabStatus({ sessionId: tab.id, status: 'error', message: r.error })
      })
    return () => {
      rdpMetrics.delete(tab.id)
    }
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [tab.id, tab.seq])

  // Where the picture goes: whenever this place moves or changes size, or the tab is shown or hidden.
  useEffect(() => {
    const el = wrapRef.current!
    let last = ''
    const place = () => {
      const d = window.devicePixelRatio || 1
      const r = el.getBoundingClientRect()
      const rect =
        shown && el.offsetParent !== null && r.width > 0 && r.height > 0
          ? { x: Math.round(r.left * d), y: Math.round(r.top * d), w: Math.round(r.width * d), h: Math.round(r.height * d), dpr: d }
          : null
      const key = JSON.stringify(rect)
      if (key === last) return
      last = key
      window.orkestro.rdp.place(tab.id, rect)
      if (rect)
        rdpMetrics.set(tab.id, {
          remoteW: rect.w,
          remoteH: rect.h,
          viewW: Math.round(r.width),
          viewH: Math.round(r.height),
          dpr: d,
          pixelExact: true,
          highDpi: d > 1,
          desktopScale: Math.round(d * 100)
        })
    }
    place()
    const ro = new ResizeObserver(place)
    ro.observe(el)
    const offLayout = on('layout', place)
    window.addEventListener('resize', place)
    return () => {
      ro.disconnect()
      offLayout()
      window.removeEventListener('resize', place)
      window.orkestro.rdp.place(tab.id, null)
    }
  }, [shown, tab.id, tab.seq])

  // The shown session takes the keyboard (also when its tab is chosen again).
  const focusAsk = useStore((s) => (s.sessionFocus?.id === tab.id ? s.sessionFocus.n : 0))
  useEffect(() => {
    if (!shown) return
    return focusSoon(() => window.orkestro.rdp.focus(tab.id, true))
  }, [shown, focusAsk, tab.id])

  return (
    <div ref={wrapRef} className="relative h-full w-full overflow-hidden" style={{ background: 'var(--content)' }}>
      {snapshot && tab.status === 'ready' && (
        <img src={snapshot} alt="" draggable={false} className="pointer-events-none absolute inset-0 h-full w-full" />
      )}
      <SessionOverlay tab={tab} />
    </div>
  )
}
