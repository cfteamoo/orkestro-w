import { describe, expect, it } from 'vitest'
import { toolbarRowHeight, trafficLightPosition } from './toolbar'

describe('window buttons and the toolbar', () => {
  it('put the buttons centre on the icons centre line (owner screenshots of 1.24)', () => {
    // 1.24 had y 16 (medium) and 18 (large): the buttons sat 3 pt below the icons.
    expect(trafficLightPosition('medium', false)).toEqual({ x: 14, y: 13 })
    expect(trafficLightPosition('large', false)).toEqual({ x: 14, y: 15 })
  })
  it('follow the icon up when labels are shown', () => {
    expect(toolbarRowHeight('medium', true)).toBe(54)
    expect(trafficLightPosition('medium', true).y).toBe(14)
  })
})
