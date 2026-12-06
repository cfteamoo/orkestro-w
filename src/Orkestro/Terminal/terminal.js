// The terminal page. Messages with the app (window.chrome.webview):
//   app → page: init {fontSize, scrollback, theme}, data {b: base64}, text {s}, paste {text}, focus
//   page → app: loaded, ready {cols, rows}, input {data}, resize {cols, rows}, copy {text}, paste, link {url}
// Copy and paste work like in Windows Terminal: Ctrl+C copies when text is selected (otherwise it
// goes to the server), Ctrl+V pastes, Ctrl+Shift+C / Ctrl+Shift+V too; right click copies the
// selection, or pastes when nothing is selected.
'use strict'

const host = window.chrome.webview
const post = (m) => host.postMessage(m)
const el = document.getElementById('term')
let term = null
let fit = null

function bytes(b64) {
  const s = atob(b64)
  const out = new Uint8Array(s.length)
  for (let i = 0; i < s.length; i++) out[i] = s.charCodeAt(i)
  return out
}

function copySelection() {
  if (!term || !term.hasSelection()) return false
  post({ t: 'copy', text: term.getSelection() })
  term.clearSelection()
  return true
}

function start(opts) {
  document.body.style.background = opts.theme.background
  term = new Terminal({
    fontFamily: "'Cascadia Mono', 'Cascadia Code', Consolas, 'Courier New', monospace",
    fontSize: opts.fontSize || 13,
    scrollback: opts.scrollback || 10000,
    cursorBlink: true,
    cursorStyle: 'bar',
    theme: opts.theme,
    allowProposedApi: true
  })
  fit = new FitAddon.FitAddon()
  term.loadAddon(fit)
  term.loadAddon(new WebLinksAddon.WebLinksAddon((_e, url) => post({ t: 'link', url })))
  term.open(el)
  try { fit.fit() } catch { /* not laid out yet */ }

  term.onData((data) => post({ t: 'input', data }))
  term.onResize(({ cols, rows }) => post({ t: 'resize', cols, rows }))

  term.attachCustomKeyEventHandler((e) => {
    if (e.type !== 'keydown' || !e.ctrlKey || e.altKey) return true
    const k = e.key.toLowerCase()
    if (k === 'c' && (e.shiftKey || term.hasSelection())) {
      copySelection()
      e.preventDefault()
      return false
    }
    if (k === 'v') {
      post({ t: 'paste' })
      e.preventDefault()
      return false
    }
    return true
  })

  el.addEventListener('contextmenu', (e) => {
    e.preventDefault()
    if (!copySelection()) post({ t: 'paste' })
  })

  new ResizeObserver(() => {
    try { fit.fit() } catch { /* hidden */ }
  }).observe(el)

  term.focus()
  post({ t: 'ready', cols: term.cols, rows: term.rows })
}

host.addEventListener('message', (e) => {
  const m = e.data
  if (!m || typeof m !== 'object') return
  switch (m.t) {
    case 'init':
      if (!term) start(m)
      break
    case 'data':
      if (term) term.write(bytes(m.b))
      break
    case 'text':
      if (term) term.write(m.s)
      break
    case 'paste':
      if (term && typeof m.text === 'string') term.paste(m.text)
      break
    case 'focus':
      if (term) term.focus()
      break
  }
})

post({ t: 'loaded' })
