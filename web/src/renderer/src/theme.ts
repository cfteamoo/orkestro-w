import { DEFAULT_SETTINGS } from '@shared/model'
import { useEffect, useState } from 'react'
import { useStore } from './store'
import { paletteColor } from './colors'
import type { NodeKind } from '@shared/model'
import { resolveSidebar, resolveTabBar, strongDivider, type TabBarLook } from '@shared/theme'
import { IS_WIN } from './platform'

const WEIGHT = { regular: 400, medium: 500, semibold: 600 } as const
const SPACING = { normal: '0', tight: '-0.01em', tighter: '-0.02em' } as const

/** Applies theme, connection list look (text, rows, icons), contrast and accent to <html>. */
export function useThemeEffect(): void {
  const settings = useStore((s) => s.settings)
  const accent = useStore((s) => s.accent)

  useEffect(() => {
    const root = document.documentElement
    root.style.setProperty('--accent', accent)
    root.style.setProperty('--row-h', `${settings.listRowHeight}px`)
    root.style.setProperty('--icon', `${settings.listIconSize}px`)
    root.style.setProperty('--list-font-size', `${settings.listFontSize}px`)
    root.style.setProperty('--list-weight', String(WEIGHT[settings.listFontWeight]))
    root.style.setProperty('--list-spacing', SPACING[settings.listLetterSpacing])
    root.classList.toggle('list-thin', settings.listTextRendering === 'thin')
    root.classList.toggle('contrast-normal', settings.contrast === 'normal')

    const media = window.matchMedia('(prefers-color-scheme: dark)')
    const apply = () => {
      const dark = settings.theme === 'dark' || (settings.theme === 'system' && media.matches)
      root.classList.toggle('dark', dark)
    }
    apply()
    media.addEventListener('change', apply)
    return () => media.removeEventListener('change', apply)
  }, [settings, accent])
}

/** Icon color for a node kind: one chosen color, or one per kind (Settings → Appearance). */
export function useIconColor(): (kind: NodeKind) => string {
  const idx = useStore((s) => s.settings.iconColor)
  const mode = useStore((s) => s.settings.iconColorMode)
  const types = useStore((s) => s.settings.typeColors)
  const custom = useStore((s) => s.settings.iconCustomColor)
  const typeCustom = useStore((s) => s.settings.typeCustomColors)
  const accent = useStore((s) => s.accent)
  return (kind) =>
    mode === 'type'
      ? paletteColor(types?.[kind] ?? -1, accent, typeCustom?.[kind])
      : paletteColor(idx, accent, custom)
}

/** The window is in the dark theme (Settings → General → Theme, or the system's). */
export function useIsDark(): boolean {
  const theme = useStore((s) => s.settings.theme)
  const [system, setSystem] = useState(() => window.matchMedia('(prefers-color-scheme: dark)').matches)
  useEffect(() => {
    const media = window.matchMedia('(prefers-color-scheme: dark)')
    const on = () => setSystem(media.matches)
    media.addEventListener('change', on)
    return () => media.removeEventListener('change', on)
  }, [])
  return theme === 'dark' || (theme === 'system' && system)
}

export interface ChromeColors {
  /** The sidebar's colour, or null for the stylesheet's (--sidebar). */
  sidebar: string | null
  /** Draw a visible line between a light sidebar and the content. */
  divider: boolean
  tabBar: TabBarLook
  /** Windows: the tab bar's colour continues over the sidebar's top row. */
  fullWidth: boolean
}

/** Settings → Appearance → Theme, worked out for the current theme. */
export function useChromeColors(): ChromeColors {
  const st = useStore((s) => s.settings)
  const accent = useStore((s) => s.accent)
  const dark = useIsDark()
  const sidebar = resolveSidebar(st.sidebarColor, st.sidebarCustomColor, dark)
  return {
    sidebar,
    divider: strongDivider(sidebar),
    tabBar: resolveTabBar(st.tabBarColor, st.tabBarCustomColor, accent, dark),
    fullWidth: IS_WIN && st.tabBarFullWidth
  }
}

/**
 * Colours for things on a dark tab bar: white text, icons, lines and hovers (the tabs, the ☰ and
 * toolbar buttons, the VPNs). Spread into the bar's style.
 */
export function tabBarVars(look: TabBarLook): React.CSSProperties {
  if (!look.lightText) return {}
  return {
    ['--text' as string]: '#ffffff',
    ['--text-2' as string]: 'rgba(255,255,255,0.82)',
    ['--text-3' as string]: 'rgba(255,255,255,0.6)',
    ['--separator' as string]: 'rgba(255,255,255,0.22)',
    ['--hover' as string]: 'rgba(255,255,255,0.14)',
    ['--accent' as string]: '#ffffff'
  }
}

/** Puts the sidebar's colour on <html> and tells Windows the tab bar's, for its own buttons. */
export function useChromeEffect(): void {
  const c = useChromeColors()
  const sidebarDefault = useStore((s) => s.settings.sidebarColor === DEFAULT_SETTINGS.sidebarColor)
  useEffect(() => {
    const root = document.documentElement
    if (c.sidebar) root.style.setProperty('--sidebar', c.sidebar)
    else root.style.removeProperty('--sidebar')
    // Orkestro for Windows with Mica: the standard sidebar shows the window's background.
    root.classList.toggle('sidebar-default', sidebarDefault)
  }, [c.sidebar, sidebarDefault])
  useEffect(() => {
    if (IS_WIN) window.orkestro.app.tabBarColor(c.tabBar.bg)
  }, [c.tabBar.bg])
}
