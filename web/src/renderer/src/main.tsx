// The Windows app's window.orkestro comes first: the interface uses it from the start.
import './native/bridge'
import { StrictMode } from 'react'
import { createRoot } from 'react-dom/client'
import './styles.css'
import { App } from './App'
import { IS_WIN } from './platform'

if (IS_WIN) document.documentElement.classList.add('win')

// Scrollbars appear only while an element is being scrolled, like macOS ("when scrolling"), and
// fade out smoothly after it: --sb-alpha on the scrolled element (the thumb's opacity, see
// styles.css) is 1 while scrolling, then goes down to 0 over FADE_MS once it has been still for
// HOLD_MS. Driven from here because Chromium doesn't animate scrollbar styles itself.
const HOLD_MS = 700
const FADE_MS = 350
const scrollState = new WeakMap<HTMLElement, { hold?: ReturnType<typeof setTimeout>; frame?: number }>()
document.addEventListener(
  'scroll',
  (e) => {
    const el = e.target instanceof HTMLElement ? e.target : document.documentElement
    const st = scrollState.get(el) ?? {}
    scrollState.set(el, st)
    if (st.frame) cancelAnimationFrame(st.frame)
    clearTimeout(st.hold)
    el.style.setProperty('--sb-alpha', '1')
    st.hold = setTimeout(() => {
      const t0 = performance.now()
      const step = (now: number) => {
        const a = Math.max(0, 1 - (now - t0) / FADE_MS)
        el.style.setProperty('--sb-alpha', a.toFixed(3))
        st.frame = a > 0 ? requestAnimationFrame(step) : undefined
      }
      st.frame = requestAnimationFrame(step)
    }, HOLD_MS)
  },
  true
)

createRoot(document.getElementById('root')!).render(
  <StrictMode>
    <App />
  </StrictMode>
)
