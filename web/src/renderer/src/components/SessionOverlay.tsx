import { useEffect, useState } from 'react'
import type { Tab } from '../store'
import { useStore } from '../store'
import { useT } from '../i18n'
import { explainError } from '@shared/errors'
import { TrustCard } from './TrustCard'

/**
 * Connection state over a session view (RDP and SSH alike): connecting with VPN → server steps
 * and elapsed seconds, error with the log, or closed. Colors follow the app theme; the background
 * is opaque so nothing of the session view underneath shows through.
 */
export function SessionOverlay({ tab }: { tab: Tab }) {
  const L = useT()
  const [elapsed, setElapsed] = useState(0)
  const host = useStore((s) => {
    const n = s.nodes.find((x) => x.id === tab.nodeId)
    return n && n.kind !== 'folder' ? n.host : ''
  })
  const vpnStep = useStore((s) => s.vpnSteps[tab.id])
  const trustAsk = useStore((s) => s.trustAsks[tab.id])
  const [details, setDetails] = useState(false)
  const friendly = explainError(tab.statusMessage)
  // Ended because its VPN went down: said in plain words, no details to show.
  const vpnOff = tab.status === 'closed' && tab.statusVpn ? L.session.vpnDropped(tab.statusVpn) : null

  useEffect(() => {
    if (tab.status !== 'connecting') return
    const start = Date.now()
    setElapsed(0)
    const t = setInterval(() => setElapsed(Math.floor((Date.now() - start) / 1000)), 500)
    return () => clearInterval(t)
  }, [tab.status, tab.seq])

  // The server's certificate or key needs a decision (also while an SSH tab reconnects).
  if (trustAsk) {
    return (
      <div className="absolute inset-0 z-10 flex items-center justify-center p-8" style={{ background: 'var(--pane)' }}>
        <TrustCard request={trustAsk} />
      </div>
    )
  }

  if (tab.status === 'ready' || !tab.status) return null

  // An SSH session that has worked: the terminal text stays visible under a slim bar.
  if (tab.kind === 'ssh' && tab.everReady) {
    const ended = tab.status === 'closed' || tab.status === 'error'
    return (
      <div
        className="absolute inset-x-0 top-0 z-10 flex items-center gap-3 px-4 py-[7px] text-[12px]"
        style={{ background: 'var(--card)', borderBottom: '0.5px solid var(--card-border)', color: 'var(--text)' }}
      >
        <span className="min-w-0 flex-1 truncate" title={tab.statusMessage}>
          {!ended
            ? L.session.reconnecting
            : `${tab.status === 'error' ? L.session.failed : L.session.ended}${
                vpnOff ? ` · ${vpnOff}` : tab.statusMessage ? ` · ${friendly ? L.errors[friendly] : tab.statusMessage}` : ''
              }`}
        </span>
        {ended && (
          <>
            <button className="mac-button primary" onClick={() => useStore.getState().reconnectTab(tab.id)}>
              {L.session.reconnect}
            </button>
            <button className="mac-button" onClick={() => useStore.getState().closeTab(tab.id)}>
              {L.session.close}
            </button>
          </>
        )}
      </div>
    )
  }

  return (
    <div className="absolute inset-0 z-10 flex items-center justify-center p-8" style={{ background: 'var(--pane)' }}>
      {tab.status === 'connecting' && (
        <div className="flex flex-col items-center gap-3 text-[13px]" style={{ color: 'var(--text)' }}>
          <svg
            className="spinner"
            width="28"
            height="28"
            viewBox="0 0 24 24"
            fill="none"
            stroke="currentColor"
            strokeWidth="2.4"
            strokeLinecap="round"
            style={{ color: 'var(--text-2)' }}
          >
            <path d="M12 3a9 9 0 1 0 9 9" />
          </svg>
          {vpnStep ? (
            <>
              <div style={{ color: vpnStep.done ? 'var(--text-2)' : 'var(--text)' }}>
                {vpnStep.done ? '✓' : '1.'} {L.session.vpnStep(vpnStep.name)}
                {vpnStep.done ? '' : '…'}
              </div>
              <div style={{ color: vpnStep.done ? 'var(--text)' : 'var(--text-2)' }}>
                2. {vpnStep.retry ? L.session.serverRetry(host) : L.session.serverStep(host)}
                {vpnStep.done ? '…' : ''}
              </div>
            </>
          ) : (
            <div>{L.session.connectingTo(host || L.session.theServer)}</div>
          )}
          <div style={{ color: 'var(--text-2)' }}>{L.session.seconds(elapsed)}</div>
        </div>
      )}
      {(tab.status === 'error' || tab.status === 'closed') && (
        <div className="flex max-w-[640px] flex-col gap-3" style={{ color: 'var(--text)' }}>
          <div className="text-[15px] font-semibold" style={{ color: tab.status === 'error' ? '#ff3b30' : 'var(--text)' }}>
            {tab.status === 'error' ? L.session.failed : L.session.ended}
          </div>
          {vpnOff && <div className="text-[14px]">{vpnOff}</div>}
          {friendly && <div className="text-[14px]">{L.errors[friendly]}</div>}
          {friendly && tab.statusMessage && (
            <button
              className="self-start text-[12px] hover:underline"
              style={{ color: 'var(--accent)' }}
              onClick={() => setDetails((d) => !d)}
            >
              {details ? L.session.hideDetails : L.session.details}
            </button>
          )}
          {tab.statusMessage && (!friendly || details) && (
            <pre
              className="max-h-[50vh] overflow-auto whitespace-pre-wrap rounded-[8px] p-3 text-[11px]"
              style={{
                background: 'var(--group-bg)',
                border: '0.5px solid var(--card-border)',
                userSelect: 'text',
                fontFamily: 'ui-monospace, Menlo, monospace'
              }}
            >
              {tab.statusMessage}
            </pre>
          )}
          <div className="flex gap-2">
            <button className="mac-button primary" onClick={() => useStore.getState().reconnectTab(tab.id)}>
              {L.session.reconnect}
            </button>
            <button className="mac-button" onClick={() => useStore.getState().closeTab(tab.id)}>
              {L.session.close}
            </button>
            {tab.statusMessage && (
              <button className="mac-button" onClick={() => void window.orkestro.app.copyText(tab.statusMessage ?? '')}>
                {L.session.copyText}
              </button>
            )}
          </div>
        </div>
      )}
    </div>
  )
}
