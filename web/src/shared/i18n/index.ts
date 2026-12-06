// Interface languages. Every UI string lives in en.ts and ru.ts (same shape, checked by TypeScript).

import { en } from './en'
import { ru } from './ru'
import { winEn, winRu, overlay } from './windows'
import { isWindows } from '../platform'

export type Lang = 'en' | 'ru'
export type Strings = typeof en

export const LANGUAGES: { value: Lang; label: string }[] = [
  { value: 'en', label: 'English' },
  { value: 'ru', label: 'Русский' }
]

let windows: { en: Strings; ru: Strings } | null = null

export function strings(lang: Lang | undefined): Strings {
  if (isWindows()) {
    windows ??= { en: overlay(en, winEn), ru: overlay(ru as Strings, winRu) }
    return lang === 'ru' ? windows.ru : windows.en
  }
  return lang === 'ru' ? ru : en
}

/** 1536 → "1.5 KB" / "1,5 КБ". */
export function formatBytes(n: number, L: Strings): string {
  if (n < 1024) return `${n} ${L.bytes.b}`
  let v = n / 1024
  let i = 0
  while (v >= 1024 && i < L.bytes.units.length - 1) {
    v /= 1024
    i++
  }
  const num = v < 10 ? v.toFixed(1).replace('.', L.bytes.decimal) : String(Math.round(v))
  return `${num} ${L.bytes.units[i]}`
}
