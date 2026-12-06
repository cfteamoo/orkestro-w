// The window around the page: the tab bar is also the window's title bar (Windows draws its
// minimize / maximize / close over its right end), so the app is told where the bar's empty
// parts are (they move the window) and where floating menus are (they show over a Remote
// Desktop picture, which is a window of its own over the page).

import { call, currentStrings, emit, on, send } from './host'

type Rect = [number, number, number, number]

function rectOf(el: Element, d: number): Rect | null {
  const r = el.getBoundingClientRect()
  if (r.width < 1 || r.height < 1) return null
  return [Math.round(r.left * d), Math.round(r.top * d), Math.round(r.width * d), Math.round(r.height * d)]
}

function rects(selector: string, d: number): Rect[] {
  return [...document.querySelectorAll(selector)].map((el) => rectOf(el, d)).filter((r): r is Rect => r !== null)
}

export function installWindow(): void {
  let last = ''
  let queued = false
  const measure = () => {
    queued = false
    const d = window.devicePixelRatio || 1
    const regions = {
      caption: rects('.drag', d),
      passthrough: rects('.drag .no-drag', d),
      overlays: rects('[data-native-overlay]', d)
    }
    const json = JSON.stringify(regions)
    if (json !== last) {
      last = json
      send('app.regions', regions)
    }
    emit('layout', null)
  }
  const schedule = () => {
    if (queued) return
    queued = true
    requestAnimationFrame(measure)
  }
  // Terminal output changes the page all the time: those changes move nothing.
  new MutationObserver((records) => {
    if (records.every((r) => r.target instanceof Element && r.target.closest('.xterm'))) return
    schedule()
  }).observe(document.documentElement, { subtree: true, childList: true, attributes: true, attributeFilter: ['class', 'style'] })
  window.addEventListener('resize', schedule)
  schedule()

  // If Windows doesn't take the bar's empty parts itself, dragging them still moves the window.
  document.addEventListener('mousedown', (e) => {
    if (e.button !== 0 || !(e.target instanceof Element)) return
    const zone = e.target.closest('.drag, .no-drag, button, input, select, textarea, a')
    if (!zone?.classList.contains('drag')) return
    e.preventDefault()
    send(e.detail === 2 ? 'app.toggleMaximize' : 'app.dragWindow')
  })

  // Room for Windows' own buttons at the right of the tab bar.
  const caption = (width: number) => document.documentElement.style.setProperty('--win-caption-w', `${Math.max(0, width)}px`)
  on<{ width: number }>('app.caption', (e) => caption(e.width))
  void call<{ width: number }>('app.caption')
    .then((e) => caption(e.width))
    .catch(() => undefined)

  // Closing the window with connections open: Windows asks first (texts from the dictionary).
  on<{ count: number }>('app.closeRequest', (e) => {
    const L = currentStrings()
    send('app.confirmClose', {
      message: L.main.quitQuestion(e.count),
      detail: L.main.quitDetail,
      ok: L.main.quitButton,
      cancel: L.common.cancel
    })
  })
}
