import { useStore } from '../store'
import { Modal } from './ui'
import { rdpMetrics } from './RdpView'
import { resolveGfx } from '@shared/rdp'
import { useT } from '../i18n'

function parseInfo(text: string | undefined): Record<string, string> {
  const out: Record<string, string> = {}
  for (const line of (text ?? '').split('\n')) {
    const i = line.indexOf('=')
    if (i > 0) out[line.slice(0, i)] = line.slice(i + 1)
  }
  return out
}

/** What was actually negotiated for an RDP session, with a Copy button (for diagnosing). */
export function ConnectionInfoDialog() {
  const tabId = useStore((s) => s.infoTabId)
  const tab = useStore((s) => s.tabs.find((t) => t.id === s.infoTabId))
  const nodes = useStore((s) => s.nodes)
  const settings = useStore((s) => s.settings)
  const L = useT()
  if (!tabId || !tab) return null
  const onOff = (v: string | undefined) => (v === '1' ? L.info.yes : v === '0' ? L.info.no : '—')
  const I = L.info

  const node = nodes.find((n) => n.id === tab.nodeId)
  const info = parseInfo(tab.info)
  const m = rdpMetrics.get(tab.id)
  const gfx = node ? resolveGfx(nodes, node.id, settings) : null
  const scale = m && m.remoteW ? m.viewW / m.remoteW : 0
  const connType = info.connectionType === '6' ? 'LAN' : info.connectionType === '7' ? 'Auto-detect' : info.connectionType ?? '—'

  const rows: [string, string][] = [
    [I.server, node && node.kind !== 'folder' ? `${node.host}:${node.port}` : '—'],
    [I.serverScreen, info.desktop ?? (m ? `${m.remoteW}×${m.remoteH}` : '—')],
    [I.window, m ? `${m.viewW}×${m.viewH}` : '—'],
    [I.scale, m ? (m.pixelExact ? I.pixelExact : I.fitted(Math.round(scale * 100))) : '—'],
    ['DPI', m ? `${Math.round(m.dpr * 96)} (Retina ×${m.dpr})` : '—'],
    ['High DPI', m ? (m.highDpi ? I.yes : I.no) : '—'],
    [I.sentScale, info.desktopScale ? `${info.desktopScale}% / device ${info.deviceScale}%` : '—'],
    [L.settings.clipboard, onOff(info.clipboard)],
    [L.settings.sound, info.audio ? (L.settings.sounds as Record<string, string>)[info.audio] ?? info.audio : '—'],
    ['NLA', onOff(info.nla)],
    [L.settings.certCheck, onOff(info.certificateCheck)],
    [I.graphicsMode, gfx ? `${L.settings.gfx[gfx.value]}${gfx.source === 'global' ? I.fromDefault : gfx.source === 'folder' ? I.fromFolder : ''}` : '—'],
    [I.pipeline, info.graphicsPipeline ?? '—'],
    [I.h264, onOff(info.h264Offered)],
    ['RemoteFX', onOff(info.remoteFx)],
    [I.connType, `${connType}${info.retriedWithAutodetect === '1' ? I.retried : ''}`],
    ['Bandwidth auto-detect', onOff(info.networkAutoDetect)],
    [I.perfFlags, info.performanceFlags ?? '—'],
    [`  ${L.settings.perf.font}`, onOff(info.fontSmoothing)],
    [`  ${I.composition}`, onOff(info.desktopComposition)],
    [`  ${L.settings.perf.themes}`, onOff(info.visualStyles)],
    [`  ${L.settings.perf.wallpaper}`, onOff(info.wallpaper)],
    [`  ${L.settings.perf.menuanim}`, onOff(info.menuAnimations)],
    [`  ${I.dragContents}`, onOff(info.fullWindowDrag)],
    [I.colorDepth, info.colorDepth ? I.bits(info.colorDepth) : '—']
  ]
  const text = rows.map(([k, v]) => `${k.trim()}: ${v}`).join('\n')

  return (
    <Modal width={520} onClose={() => useStore.getState().setInfoTab(null)}>
      <div className="px-6 pb-4 pt-5">
        <div className="mb-3 text-[15px] font-semibold">{I.title(tab.title)}</div>
        <div
          className="rounded-[9px] px-3 py-2 text-[12px]"
          style={{ background: 'var(--card)', border: '0.5px solid var(--card-border)', userSelect: 'text' }}
        >
          {rows.map(([k, v]) => (
            <div key={k} className="flex justify-between gap-4 py-[3px]">
              <span style={{ color: 'var(--text-2)', whiteSpace: 'pre' }}>{k}</span>
              <span className="text-right">{v}</span>
            </div>
          ))}
        </div>
        <div className="mt-4 flex justify-end gap-2">
          <button className="mac-button" onClick={() => void window.orkestro.app.copyText(text).then(() => useStore.getState().showToast(L.common.copied))}>
            {L.common.copy}
          </button>
          <button className="mac-button primary" onClick={() => useStore.getState().setInfoTab(null)}>
            {L.common.close}
          </button>
        </div>
      </div>
    </Modal>
  )
}
