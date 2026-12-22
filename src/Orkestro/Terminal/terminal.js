// The terminal page. Messages with the app (window.chrome.webview):
//   app → page: init {fontSize, scrollback, theme, texts}, data {b: base64, c: connection}, text {s}, paste {text},
//               focus, fontSize {size}, theme {theme}, find
//   page → app: loaded, ready {cols, rows}, input {data}, resize {cols, rows}, copy {text}, paste, link {url},
//               font {step: 1, -1 or 0}, shown {n: bytes taken in, c: connection}, visible {on}
// The app receives no more from the server while too much of what it sent here isn't "shown" yet.
// Copy and paste work like in Windows Terminal: Ctrl+C copies when text is selected (otherwise it
// goes to the server), Ctrl+V pastes, Ctrl+Shift+C / Ctrl+Shift+V too; right click copies the
// selection, or pastes when nothing is selected.
// Text size and search as in Windows Terminal (0.63, as Orkestro X): Ctrl+= / Ctrl+- / Ctrl+0 make the text
// bigger, smaller, as it was (for every terminal: the app keeps the size); Ctrl+Shift+F finds text, Enter
// the next match, Shift+Enter the one before, Esc closes the search.
'use strict'

const host = window.chrome.webview
const post = (m) => host.postMessage(m)
const el = document.getElementById('term')
let term = null
let fit = null
let search = null
let texts = {}
const findBox = document.getElementById('find')
const findInput = document.getElementById('find-text')
const findCount = document.getElementById('find-count')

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

function decorations() {
  const t = term.options.theme || {}
  return {
    matchBackground: t.selectionBackground || '#264f78',
    activeMatchBackground: t.yellow || '#c19c00',
    matchOverviewRuler: t.selectionBackground || '#264f78',
    activeMatchColorOverviewRuler: t.yellow || '#c19c00'
  }
}

function find(back, incremental) {
  const text = findInput.value
  if (!search) return
  if (!text) {
    search.clearDecorations()
    findCount.textContent = ''
    return
  }
  const opts = { decorations: decorations(), incremental: !!incremental }
  if (back) search.findPrevious(text, opts)
  else search.findNext(text, opts)
}

function openFind() {
  if (!term) return
  if (term.hasSelection()) {
    const sel = term.getSelection()
    if (sel && !sel.includes('\n')) findInput.value = sel
  }
  findBox.hidden = false
  findInput.focus()
  findInput.select()
  if (findInput.value) find(false, true)
}

function closeFind() {
  findBox.hidden = true
  if (search) search.clearDecorations()
  findCount.textContent = ''
  if (term) {
    term.clearSelection()
    term.focus()
  }
}

function showTexts() {
  findInput.placeholder = texts.find || ''
  document.getElementById('find-prev').title = texts.previous || ''
  document.getElementById('find-next').title = texts.next || ''
  document.getElementById('find-close').title = texts.close || ''
}

function paint(theme) {
  document.body.style.background = theme.background
  findBox.style.background = theme.background
  findBox.style.color = theme.foreground
  findBox.style.borderColor = 'rgba(128, 128, 128, 0.5)'
  findInput.style.color = theme.foreground
}

function start(opts) {
  texts = opts.texts || {}
  showTexts()
  paint(opts.theme)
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
  search = new SearchAddon.SearchAddon()
  term.loadAddon(search)
  search.onDidChangeResults(({ resultIndex, resultCount }) => {
    if (!findInput.value) findCount.textContent = ''
    else if (resultCount === 0) findCount.textContent = texts.none || '0'
    else findCount.textContent = (texts.count || '{0}/{1}').replace('{0}', resultIndex + 1).replace('{1}', resultCount)
  })
  term.open(el)
  try { fit.fit() } catch { /* not laid out yet */ }

  term.onData((data) => post({ t: 'input', data }))
  term.onResize(({ cols, rows }) => post({ t: 'resize', cols, rows }))

  term.attachCustomKeyEventHandler((e) => {
    if (e.type !== 'keydown' || !e.ctrlKey || e.altKey) return true
    const k = e.key.toLowerCase()
    if (k === 'f' && e.shiftKey) {
      openFind()
      e.preventDefault()
      return false
    }
    const step = k === '=' || k === '+' ? 1 : k === '-' || k === '_' ? -1 : k === '0' || k === ')' ? 0 : null
    if (step !== null && (e.code === 'Equal' || e.code === 'Minus' || e.code === 'Digit0' || e.code.startsWith('Numpad'))) {
      post({ t: 'font', step })
      e.preventDefault()
      return false
    }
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

findInput.addEventListener('input', () => find(false, true))
findInput.addEventListener('keydown', (e) => {
  if (e.key === 'Enter') {
    find(e.shiftKey, false)
    e.preventDefault()
  } else if (e.key === 'Escape') {
    closeFind()
    e.preventDefault()
  } else if (e.ctrlKey && e.shiftKey && e.key.toLowerCase() === 'f') {
    findInput.select()
    e.preventDefault()
  }
})
document.getElementById('find-prev').addEventListener('click', () => { find(true, false); findInput.focus() })
document.getElementById('find-next').addEventListener('click', () => { find(false, false); findInput.focus() })
document.getElementById('find-close').addEventListener('click', closeFind)

host.addEventListener('message', (e) => {
  const m = e.data
  if (!m || typeof m !== 'object') return
  switch (m.t) {
    case 'init':
      if (!term) start(m)
      break
    case 'data':
      if (term) {
        const b = bytes(m.b)
        term.write(b, () => post({ t: 'shown', n: b.length, c: m.c }))
      }
      break
    case 'text':
      if (term) term.write(m.s)
      break
    case 'paste':
      if (term && typeof m.text === 'string') term.paste(m.text)
      break
    case 'focus':
      if (!term) break
      if (findBox.hidden) term.focus()
      else findInput.focus()
      break
    case 'fontSize':
      if (term && typeof m.size === 'number') {
        term.options.fontSize = m.size
        try { fit.fit() } catch { /* hidden */ }
      }
      break
    case 'theme':
      if (term && m.theme) {
        term.options.theme = m.theme
        paint(m.theme)
      }
      break
    case 'find':
      openFind()
      break
  }
})

// Minimized, a page is given little time: the app then lets more output wait here.
const visible = () => post({ t: 'visible', on: document.visibilityState === 'visible' })
document.addEventListener('visibilitychange', visible)
visible()

post({ t: 'loaded' })
