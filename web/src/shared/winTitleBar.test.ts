import { describe, expect, it } from 'vitest'
import { readFileSync } from 'node:fs'
import { join } from 'node:path'
import { dimmed, winTitleBarOverlay, WIN_TAB_BAR, WIN_BUTTONS_HEIGHT } from './winTitleBar'

describe('Windows title bar buttons', () => {
  it('take the tab bar colour and stop 1 px above its bottom line', () => {
    expect(winTitleBarOverlay(false, false)).toEqual({ color: '#e1e2e6', symbolColor: '#000000', height: 37 })
    expect(winTitleBarOverlay(true, false)).toEqual({ color: '#1e1e1e', symbolColor: '#ffffff', height: 37 })
    expect(WIN_BUTTONS_HEIGHT).toBe(38 - 1)
  })
  it('darken with the window while a dialog is open', () => {
    expect(dimmed('#ffffff')).toBe('#bfbfbf')
    expect(dimmed('#000000')).toBe('#000000')
    expect(winTitleBarOverlay(false, true)).toEqual({ color: '#a9aaad', symbolColor: '#000000', height: 37 })
    expect(winTitleBarOverlay(true, true)).toEqual({ color: '#171717', symbolColor: '#bfbfbf', height: 37 })
  })
  it('take the colour chosen for the tab bar, with white symbols on a dark one', () => {
    expect(winTitleBarOverlay(false, false, '#2f5fb3')).toEqual({ color: '#2f5fb3', symbolColor: '#ffffff', height: 37 })
    expect(winTitleBarOverlay(false, false, '#ffffff')).toEqual({ color: '#ffffff', symbolColor: '#000000', height: 37 })
    expect(winTitleBarOverlay(false, true, '#ffffff')).toEqual({ color: '#bfbfbf', symbolColor: '#000000', height: 37 })
  })
  it('the tab bar in styles.css has the same colours', () => {
    const css = readFileSync(join(__dirname, '../renderer/src/styles.css'), 'utf8')
    const vars = [...css.matchAll(/--win-tabbar:\s*(#[0-9a-f]{6})/gi)].map((m) => m[1]!.toLowerCase())
    expect(vars).toEqual([WIN_TAB_BAR.light, WIN_TAB_BAR.dark])
  })
})
