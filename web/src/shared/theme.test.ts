import { describe, expect, it } from 'vitest'
import { resolveSidebar, resolveTabBar, strongDivider, wantsLightText, mixBlack, luminance, migrateThemeColors, SIDEBAR_COLORS, TAB_BAR_COLORS, type TabBarColor } from './theme'

describe('theme colours', () => {
  it('sidebar: gray and the dark theme keep the stylesheet colour', () => {
    expect(resolveSidebar('gray', '', false)).toBeNull()
    expect(resolveSidebar('white', '', true)).toBeNull()
    expect(resolveSidebar('white', '', false)).toBe('#ffffff')
    expect(resolveSidebar('custom', '#ABCDEF', false)).toBe('#abcdef')
    expect(resolveSidebar('custom', 'oops', false)).toBeNull()
  })
  it('a light sidebar gets a visible line, gray does not', () => {
    expect(strongDivider(null)).toBe(false)
    expect(strongDivider('#ffffff')).toBe(true)
    expect(strongDivider('#eef2f9')).toBe(true)
    expect(strongDivider('#f6f1e7')).toBe(true)
    expect(strongDivider('#ecedee')).toBe(false)
    expect(strongDivider('#3a3f47')).toBe(false)
  })
  it('tab bar: standard keeps the stylesheet, dark colours get white text', () => {
    expect(resolveTabBar('standard', '', '#007aff', false)).toEqual({ bg: null, lightText: false })
    expect(resolveTabBar('white', '', '#007aff', false)).toEqual({ bg: '#ffffff', lightText: false })
    expect(resolveTabBar('blue', '', '#007aff', false)).toEqual({ bg: '#2f5fb3', lightText: true })
    expect(resolveTabBar('accent' as TabBarColor, '', '#0067C0', false)).toEqual({ bg: '#0067c0', lightText: true })
    expect(resolveTabBar('custom', '#f2c14e', '#007aff', false)).toEqual({ bg: '#f2c14e', lightText: false })
  })
  it('tab bar in the dark theme: dark colours a bit darker, light ones give the dark bar', () => {
    expect(resolveTabBar('blue', '', '#007aff', true)).toEqual({ bg: mixBlack('#2f5fb3', 0.3), lightText: true })
    expect(resolveTabBar('white', '', '#007aff', true)).toEqual({ bg: null, lightText: false })
    expect(resolveTabBar('custom', '#f2c14e', '#007aff', true)).toEqual({ bg: null, lightText: false })
  })
  it('text colour follows brightness', () => {
    expect(wantsLightText('#000000')).toBe(true)
    expect(wantsLightText('#ffffff')).toBe(false)
    expect(wantsLightText('#e1e2e6')).toBe(false)
    expect(luminance('#ffffff')).toBeCloseTo(1)
  })

  it('both rows: two neutrals, the same seven hues in the same order, then your own (with icons: 10)', () => {
    const hues = ['blue', 'purple', 'pink', 'red', 'orange', 'yellow', 'green']
    expect(Object.keys(SIDEBAR_COLORS)).toEqual(['white', 'gray', ...hues])
    expect(['standard', ...Object.keys(TAB_BAR_COLORS)]).toEqual(['standard', 'white', ...hues])
  })
  it('colours that left the rows become your own colour with the same look', () => {
    const base = { sidebarCustomColor: '', tabBarCustomColor: '' }
    expect(migrateThemeColors({ ...base, sidebarColor: 'mint', tabBarColor: 'teal' })).toEqual({
      sidebarColor: 'custom',
      sidebarCustomColor: '#ecf5f5',
      tabBarColor: 'custom',
      tabBarCustomColor: '#0f7b83'
    })
    expect(migrateThemeColors({ ...base, sidebarColor: 'gray', tabBarColor: 'white' })).toEqual({ ...base, sidebarColor: 'gray', tabBarColor: 'white' })
  })
})
