import { describe, it, expect } from 'vitest'
import { paletteColor, CUSTOM_COLOR } from './colors'

describe('icon colors', () => {
  it('the accent, a palette color, or your own color', () => {
    expect(paletteColor(-1, '#123456')).toBe('#123456')
    expect(paletteColor(0, '#123456')).toBe('#007aff')
    expect(paletteColor(CUSTOM_COLOR, '#123456', '#ab12cd')).toBe('#ab12cd')
  })

  it('your own color not picked yet (or broken): the accent', () => {
    expect(paletteColor(CUSTOM_COLOR, '#123456', '')).toBe('#123456')
    expect(paletteColor(CUSTOM_COLOR, '#123456', 'red')).toBe('#123456')
  })
})
