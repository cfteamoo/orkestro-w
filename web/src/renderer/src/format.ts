// Small display formatters shared by views.

import type { Strings } from '@shared/i18n'

/** "today, 09:00" / "yesterday, 09:00" / "27 November, 09:00" in the interface language. */
export function formatWhen(time: number, lang: string, L: Strings): string {
  const d = new Date(time)
  const hm = d.toLocaleTimeString(lang, { hour: '2-digit', minute: '2-digit' })
  const day = (x: Date) => new Date(x.getFullYear(), x.getMonth(), x.getDate()).getTime()
  const diff = Math.round((day(new Date()) - day(d)) / 86400000)
  if (diff === 0) return L.home.today(hm)
  if (diff === 1) return L.home.yesterday(hm)
  const year = d.getFullYear() !== new Date().getFullYear() ? 'numeric' : undefined
  return `${d.toLocaleDateString(lang, { day: 'numeric', month: 'long', year })}, ${hm}`
}
