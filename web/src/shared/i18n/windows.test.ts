import { describe, expect, it } from 'vitest'
import { en } from './en'
import { ru } from './ru'
import { overlay, winEn, winRu } from './windows'

describe('Orkestro for Windows strings', () => {
  it('replace only the Mac wording and keep the rest', () => {
    const w = overlay(en, winEn)
    expect(w.settings.showInFinder).toBe('Show in Explorer')
    expect(w.settings.notify.rdpCard).toBe(en.settings.notify.rdpCard)
    expect(w.tree.empty).toEqual(winEn.tree!.empty)
    expect(w.fileTab.title('x')).toBe(en.fileTab.title('x'))
  })
  it('say nothing of ⌘, Finder or .dmg in the replaced strings', () => {
    const values = (o: unknown): string[] =>
      typeof o === 'string' ? [o] : o && typeof o === 'object' ? Object.values(o).flatMap(values) : []
    expect(values([winEn, winRu]).join('\n')).not.toMatch(/⌘|Finder|\.dmg|this Mac|этом Mac/)
    expect(overlay(ru as typeof en, winRu).settings.showInFinder).toBe('Показать в Проводнике')
  })
})
