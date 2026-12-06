// The channel to the Windows app around this page (WebView2): calls that answer, one-way
// messages, and events from the app. Messages are plain JSON objects:
//   page → app: { t: 'call', id, ch, args } and { t: 'send', ch, args }
//   app → page: { t: 'reply', id, ok, value | error } and { t: 'event', ev, payload }

import { strings, type Lang } from '@shared/i18n'

interface Webview {
  postMessage(message: unknown): void
  addEventListener(type: 'message', listener: (e: { data: unknown }) => void): void
}

type HostMessage =
  | { t: 'reply'; id: number; ok: boolean; value?: unknown; error?: string }
  | { t: 'event'; ev: string; payload: unknown }

const webview = (window as unknown as { chrome?: { webview?: Webview } }).chrome?.webview

/** Inside the Windows app (not Orkestro Classic's Electron window, not a plain browser). */
export const IS_NATIVE = !!webview

/** This page is the settings window (index.html#settings), not the main window. */
export const IS_SETTINGS_WINDOW = location.hash.startsWith('#settings')

let seq = 0
const pending = new Map<number, { resolve: (v: unknown) => void; reject: (e: Error) => void }>()
const listeners = new Map<string, Set<(payload: unknown) => void>>()

/** Interface language for texts that come from the app ("@section.key"). */
let lang: Lang = 'en'
export function setLang(next: string | undefined): void {
  lang = next === 'ru' ? 'ru' : 'en'
}
export function currentStrings() {
  return strings(lang)
}

/**
 * A text from the app: "@section.key" (or "@section.key|arg|arg" for a text with values) is
 * looked up in the interface's dictionary; anything else (a server's own message) stays as it is.
 */
export function tr(text: string): string
export function tr(text: string | undefined): string | undefined
export function tr(text: string | undefined): string | undefined {
  if (typeof text !== 'string' || !text.startsWith('@')) return text
  const [path, ...args] = text.slice(1).split('|')
  let v: unknown = strings(lang)
  for (const k of path!.split('.')) v = (v as Record<string, unknown> | undefined)?.[k]
  if (typeof v === 'function') return String((v as (...a: unknown[]) => unknown)(...args.map((a) => (/^-?\d+$/.test(a) ? Number(a) : a))))
  return typeof v === 'string' ? v : text
}

/** error / message fields of a result or an event, translated. */
function translate<T>(v: T): T {
  if (!v || typeof v !== 'object' || Array.isArray(v)) return v
  const o = v as Record<string, unknown>
  if (typeof o.error !== 'string' && typeof o.message !== 'string') return v
  return { ...o, error: tr(o.error as string | undefined), message: tr(o.message as string | undefined) } as T
}

webview?.addEventListener('message', (e) => {
  const m = e.data as HostMessage
  if (!m || typeof m !== 'object') return
  if (m.t === 'reply') {
    const p = pending.get(m.id)
    if (!p) return
    pending.delete(m.id)
    if (m.ok) p.resolve(translate(m.value))
    else p.reject(new Error(tr(m.error ?? 'error')))
  } else if (m.t === 'event') {
    emit(m.ev, translate(m.payload))
  }
})

/** Ask the app and wait for its answer. */
export function call<T>(ch: string, ...args: unknown[]): Promise<T> {
  if (!webview) return Promise.reject(new Error('not inside the Orkestro app'))
  const id = ++seq
  return new Promise<T>((resolve, reject) => {
    pending.set(id, { resolve: resolve as (v: unknown) => void, reject })
    webview.postMessage({ t: 'call', id, ch, args })
  })
}

/** Tell the app something; no answer. */
export function send(ch: string, ...args: unknown[]): void {
  webview?.postMessage({ t: 'send', ch, args })
}

/** Listen to an event (from the app or from this page). */
export function on<T>(ev: string, cb: (payload: T) => void): () => void {
  let set = listeners.get(ev)
  if (!set) listeners.set(ev, (set = new Set()))
  const fn = cb as (payload: unknown) => void
  set.add(fn)
  return () => set!.delete(fn)
}

export function emit(ev: string, payload: unknown): void {
  for (const cb of [...(listeners.get(ev) ?? [])]) {
    try {
      cb(payload)
    } catch (err) {
      console.error(err)
    }
  }
}
