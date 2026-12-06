// Tooltips as in Windows 11 programs (a small card under the pointer after a short pause), in
// place of the browser's own. Every title="…" of the page keeps working: it is read on hover.

const DELAY = 600

export function installTooltips(): void {
  const tip = document.createElement('div')
  tip.setAttribute('data-native-overlay', '')
  tip.setAttribute('role', 'tooltip')
  tip.className = 'native-tooltip'
  let timer = 0
  let owner: Element | null = null

  const hide = () => {
    window.clearTimeout(timer)
    timer = 0
    owner = null
    tip.remove()
  }

  document.addEventListener(
    'mouseover',
    (e) => {
      const el = e.target instanceof Element ? e.target.closest('[title], [data-native-title]') : null
      if (el === owner) return
      hide()
      if (!el) return
      // The browser shows title itself: keep the text aside while the pointer is here.
      const text = el.getAttribute('title') ?? el.getAttribute('data-native-title') ?? ''
      if (el.hasAttribute('title')) {
        el.setAttribute('data-native-title', text)
        el.removeAttribute('title')
      }
      if (!text.trim()) return
      owner = el
      const x = (e as MouseEvent).clientX
      const y = (e as MouseEvent).clientY
      timer = window.setTimeout(() => {
        if (owner !== el || !el.isConnected) return
        tip.textContent = text
        document.body.appendChild(tip)
        const r = tip.getBoundingClientRect()
        const left = Math.max(4, Math.min(x - 6, window.innerWidth - r.width - 4))
        const top = y + 22 + r.height > window.innerHeight - 4 ? Math.max(4, y - r.height - 8) : y + 22
        tip.style.left = `${left}px`
        tip.style.top = `${top}px`
      }, DELAY)
    },
    true
  )
  document.addEventListener(
    'mouseout',
    (e) => {
      if (owner && !(e.relatedTarget instanceof Node && owner.contains(e.relatedTarget))) hide()
    },
    true
  )
  for (const type of ['mousedown', 'keydown', 'wheel', 'blur']) window.addEventListener(type, hide, true)
}
