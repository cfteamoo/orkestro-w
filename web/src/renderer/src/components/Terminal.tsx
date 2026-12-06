import { useEffect, useRef, useState } from 'react'
import { Terminal as Xterm } from '@xterm/xterm'
import { FitAddon } from '@xterm/addon-fit'
import { SearchAddon } from '@xterm/addon-search'
import { WebLinksAddon } from '@xterm/addon-web-links'
import { WebglAddon } from '@xterm/addon-webgl'
import '@xterm/xterm/css/xterm.css'
import type { Tab } from '../store'
import { useStore, takeCreds } from '../store'
import { focusSoon } from '../focus'
import { SessionOverlay } from './SessionOverlay'
import type { TermTheme } from '@shared/model'
import { useT } from '../i18n'
import { mod, IS_WIN } from '../platform'

function b64ToBytes(b64: string): Uint8Array {
  const bin = atob(b64)
  const out = new Uint8Array(bin.length)
  for (let i = 0; i < bin.length; i++) out[i] = bin.charCodeAt(i)
  return out
}

const DARK = {
  background: '#1e1e1e',
  foreground: '#e5e5e5',
  cursor: '#e5e5e5',
  selectionBackground: 'rgba(255,255,255,0.3)'
}
const LIGHT = {
  background: '#ffffff',
  foreground: '#1a1a1a',
  cursor: '#1a1a1a',
  selectionBackground: 'rgba(0,0,0,0.18)'
}

function resolveTheme(nodeTheme: TermTheme | 'default' | undefined, appDefault: TermTheme, appIsDark: boolean) {
  const t = !nodeTheme || nodeTheme === 'default' ? appDefault : nodeTheme
  if (t === 'dark') return DARK
  if (t === 'light') return LIGHT
  return appIsDark ? DARK : LIGHT // 'app' = follow the app theme
}

/** Edit → Find (⌘F) for the active tab: the terminal opens its search bar. */
export const FIND_EVENT = 'orkestro:find'

export function TerminalView({ tab, active }: { tab: Tab; active: boolean }) {
  const L = useT()
  const boxRef = useRef<HTMLDivElement>(null)
  const termRef = useRef<Xterm | null>(null)
  const fitRef = useRef<FitAddon | null>(null)
  const searchRef = useRef<SearchAddon | null>(null)
  const seqRef = useRef<number | undefined>(undefined)
  const separatorPending = useRef(false)
  const fontSize = useStore((s) => s.settings.sshFontSize)
  const scrollback = useStore((s) => s.settings.sshScrollback)
  const optionMeta = useStore((s) => s.settings.sshOptionMeta)
  // The padding around the terminal takes the terminal's own background (no frame in the app color).
  const [bg, setBg] = useState<string | undefined>(undefined)
  const [find, setFind] = useState<string | null>(null)

  const refit = () => {
    const t = termRef.current
    const f = fitRef.current
    if (!t || !f || !boxRef.current || boxRef.current.offsetParent === null) return
    f.fit()
    window.orkestro.ssh.resize(tab.id, t.cols, t.rows)
  }

  // The terminal itself: once per tab. A reconnect keeps it, so the earlier output stays.
  useEffect(() => {
    const node = useStore.getState().nodes.find((n) => n.id === tab.nodeId)
    const s = useStore.getState().settings
    const appIsDark = document.documentElement.classList.contains('dark')
    const theme = resolveTheme(node?.kind === 'ssh' ? node.termTheme : undefined, s.terminalTheme, appIsDark)
    setBg(theme.background)

    const term = new Xterm({
      fontFamily: "ui-monospace, 'SF Mono', Menlo, 'Cascadia Mono', Consolas, monospace",
      fontSize: s.sshFontSize,
      scrollback: s.sshScrollback,
      macOptionIsMeta: s.sshOptionMeta,
      cursorBlink: true,
      theme,
      allowProposedApi: true
    })
    const fit = new FitAddon()
    const search = new SearchAddon()
    term.loadAddon(fit)
    term.loadAddon(search)
    // Links open in the browser with ⌘-click (a plain click selects text, as usual).
    term.loadAddon(
      new WebLinksAddon((e, uri) => {
        if (mod(e)) void window.orkestro.app.openExternal(uri)
      })
    )
    term.open(boxRef.current!)
    // Windows: Ctrl+C / Ctrl+V go to the server (as in any terminal there); copying and pasting
    // is Ctrl+Shift+C / Ctrl+Shift+V, like in Windows Terminal.
    if (IS_WIN) {
      term.attachCustomKeyEventHandler((e) => {
        if (e.type !== 'keydown' || !e.ctrlKey || !e.shiftKey || e.altKey) return true
        if (e.code === 'KeyC') {
          if (term.hasSelection()) void window.orkestro.app.copyText(term.getSelection())
          return false
        }
        if (e.code === 'KeyV') {
          void navigator.clipboard.readText().then((t) => t && term.paste(t))
          return false
        }
        return true
      })
    }
    // GPU drawing: much faster with large outputs. Falls back to the normal renderer.
    try {
      const webgl = new WebglAddon()
      webgl.onContextLoss(() => webgl.dispose())
      term.loadAddon(webgl)
    } catch {
      /* no WebGL: the default renderer stays */
    }
    fit.fit()
    termRef.current = term
    fitRef.current = fit
    searchRef.current = search

    const offData = window.orkestro.ssh.onData((e) => {
      if (e.sessionId === tab.id) term.write(b64ToBytes(e.data))
    })
    const dispInput = term.onData((d) => window.orkestro.ssh.input(tab.id, d))

    const ro = new ResizeObserver(() => refit()) // hidden tab: refit skips it
    ro.observe(boxRef.current!)

    return () => {
      offData()
      dispInput.dispose()
      ro.disconnect()
      term.dispose()
      termRef.current = null
      fitRef.current = null
      searchRef.current = null
    }
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [tab.id])

  // The SSH session: on open and on every reconnect (tab.seq).
  useEffect(() => {
    const term = termRef.current
    if (!term) return
    if (seqRef.current !== undefined && seqRef.current !== tab.seq) separatorPending.current = true
    seqRef.current = tab.seq
    const creds = takeCreds(tab.id)
    void window.orkestro.ssh
      .open({ sessionId: tab.id, nodeId: tab.nodeId!, cols: term.cols, rows: term.rows, ...creds })
      .then((r) => {
        if (!r.ok) useStore.getState().setTabStatus({ sessionId: tab.id, status: 'error', message: r.error })
      })
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [tab.id, tab.seq])

  // Reconnected: a grey line between the old output and the new session.
  useEffect(() => {
    if (tab.status !== 'ready' || !separatorPending.current) return
    separatorPending.current = false
    termRef.current?.write(`\r\n\x1b[90m${L.session.reconnectedLine}\x1b[0m\r\n`)
  }, [tab.status, L])

  // Settings → SSH (and ⌘+ / ⌘−) apply to open terminals right away.
  useEffect(() => {
    const t = termRef.current
    if (!t) return
    t.options.fontSize = fontSize
    t.options.scrollback = scrollback
    t.options.macOptionIsMeta = optionMeta
    refit()
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [fontSize, scrollback, optionMeta])

  // Became active: re-measure and take the keyboard (unless the search bar has it).
  useEffect(() => {
    if (!active) return
    const frame = requestAnimationFrame(() => refit())
    const cancel = focusSoon(() => {
      if (find === null) termRef.current?.focus()
    })
    return () => {
      cancelAnimationFrame(frame)
      cancel()
    }
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [active, tab.id])

  // The tab was chosen again (its tab, the tree): the keyboard comes back here even if it was shown.
  const focusAsk = useStore((s) => (s.sessionFocus?.id === tab.id ? s.sessionFocus.n : 0))
  useEffect(() => {
    if (!focusAsk || !active) return
    return focusSoon(() => {
      if (find === null) termRef.current?.focus()
    })
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [focusAsk])

  // ⌘F in this tab: the search bar.
  useEffect(() => {
    const onFind = (e: Event) => {
      if ((e as CustomEvent<string>).detail === tab.id) setFind((f) => f ?? '')
    }
    window.addEventListener(FIND_EVENT, onFind)
    return () => window.removeEventListener(FIND_EVENT, onFind)
  }, [tab.id])

  const closeFind = () => {
    searchRef.current?.clearDecorations()
    setFind(null)
    termRef.current?.focus()
  }

  return (
    <div className="relative h-full w-full" style={{ background: bg ?? 'var(--content)' }}>
      <SessionOverlay tab={tab} />
      {find !== null && (
        <div
          className="absolute right-3 top-2 z-20 flex items-center gap-1 rounded-[8px] px-2 py-1 shadow-lg"
          style={{ background: 'var(--card)', border: '0.5px solid var(--card-border)' }}
        >
          <input
            autoFocus
            className="mac-field w-[220px]"
            placeholder={L.menu.find.replace('…', '')}
            value={find}
            onChange={(e) => {
              setFind(e.target.value)
              searchRef.current?.findNext(e.target.value, { incremental: true })
            }}
            onKeyDown={(e) => {
              if (e.key === 'Escape') closeFind()
              else if (e.key === 'Enter') {
                if (e.shiftKey) searchRef.current?.findPrevious(find)
                else searchRef.current?.findNext(find)
              }
            }}
          />
          <button className="mac-button" onClick={() => searchRef.current?.findPrevious(find)}>
            ↑
          </button>
          <button className="mac-button" onClick={() => searchRef.current?.findNext(find)}>
            ↓
          </button>
          <button className="mac-button" onClick={closeFind}>
            ✕
          </button>
        </div>
      )}
      <div
        ref={boxRef}
        className="h-full w-full"
        style={{ padding: '6px 10px' }}
      />
    </div>
  )
}
