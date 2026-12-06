import { useState } from 'react'
import { ShieldQuestion, TriangleAlert } from 'lucide-react'
import type { TrustRequest } from '@shared/ipc'
import { useStore } from '../store'
import { useT } from '../i18n'

const WARN = '#ff9500'

/** Shown in a session's tab when the server's certificate or key is new or changed. */
export function TrustCard({ request: r }: { request: TrustRequest }) {
  const L = useT()
  const T = L.trust
  const [remember, setRemember] = useState(true)
  const changed = r.state === 'changed'
  const ssh = r.service === 'ssh'
  const lang = useStore((s) => s.settings.language)
  const date = (iso?: string) => (iso ? new Date(iso).toLocaleDateString(lang === 'ru' ? 'ru-RU' : 'en-GB') : '')
  const answer = (accept: boolean) => useStore.getState().answerTrust(r.sessionId, accept, changed || remember)

  let text: string[]
  if (ssh) text = [changed ? T.keyChanged : T.firstKey]
  else if (changed) text = [T.certRenewed]
  else {
    const self = !!r.subject && r.subject === r.issuer
    text = [self ? T.selfSigned : T.untrusted]
    if (self && r.service === 'rdp') text[0] += ' ' + T.windowsMakesIt
    if (r.mismatch) text.push(T.mismatch)
  }

  const rows: [string, string, boolean?][] = []
  if (ssh) {
    rows.push([T.address, `${r.host}:${r.port}`])
    if (r.keyType) rows.push([T.keyType, r.keyType])
  } else if (!changed) {
    if (r.mismatch || r.service === 'ftps') rows.push([T.address, r.host])
    if (r.subject) rows.push([T.issuedTo, r.subject])
    if (r.issuer) rows.push([T.issuedBy, r.issuer])
    if (r.validTo) rows.push([T.validUntil, date(r.validTo)])
  }
  if (changed) {
    rows.push([T.was, r.oldFingerprint ?? '', true])
    rows.push([T.now, r.fingerprint, true])
    if (!ssh && r.validTo) rows.push([T.newValidUntil, date(r.validTo)])
  } else rows.push([T.fingerprint, r.fingerprint, true])

  return (
    <div
      className="flex w-[440px] max-w-full flex-col gap-3 rounded-[12px] p-5 text-[13px]"
      style={{
        background: 'var(--card)',
        border: `${changed ? 1 : 0.5}px solid ${changed ? WARN : 'var(--card-border)'}`,
        color: 'var(--text)'
      }}
      onKeyDown={(e) => {
        if (e.key === 'Escape') answer(false)
      }}
    >
      <div className="flex items-center gap-2 text-[15px] font-semibold">
        {changed ? (
          <TriangleAlert size={20} color={WARN} aria-hidden />
        ) : (
          <ShieldQuestion size={20} color="var(--accent)" aria-hidden />
        )}
        {ssh ? (changed ? T.changedKey : T.newKey) : changed ? T.changedCert : T.newCert}
      </div>
      {text.map((t) => (
        <p key={t} className="m-0 leading-[1.45]" style={{ color: 'var(--text-2)' }}>
          {t}
        </p>
      ))}
      <div
        className="grid gap-x-3 gap-y-[5px] rounded-[8px] px-3 py-[10px] text-[12px]"
        style={{ gridTemplateColumns: 'max-content minmax(0, 1fr)', background: 'var(--group-bg)' }}
      >
        {rows.map(([k, v, mono], i) => (
          <div key={k} className="contents">
            <span style={{ color: 'var(--text-2)' }}>{k}</span>
            <span
              className="break-all"
              style={{
                userSelect: 'text',
                fontFamily: mono ? 'ui-monospace, Menlo, monospace' : undefined,
                fontSize: mono ? 11 : undefined,
                color: changed && i === rows.findIndex((x) => x[0] === T.now) ? WARN : undefined
              }}
            >
              {v}
            </span>
          </div>
        ))}
      </div>
      {!changed && (
        <label className="flex items-center gap-2">
          <input type="checkbox" checked={remember} onChange={(e) => setRemember(e.target.checked)} />
          {T.remember}
        </label>
      )}
      <div className="mt-1 flex justify-end gap-2">
        <button className="mac-button" onClick={() => answer(false)}>
          {L.common.cancel}
        </button>
        <button className="mac-button primary" autoFocus onClick={() => answer(true)}>
          {changed ? T.connectRemember : T.connect}
        </button>
      </div>
    </div>
  )
}
