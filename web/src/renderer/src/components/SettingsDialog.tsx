import { useEffect, useRef, useState } from 'react'
import type {
  ToolbarButton,
  Theme,
  IconWeight,
  Contrast,
  SortMode,
  TermTheme,
  GfxMode,
  ModTarget,
  ScrollSpeed,
  PerfKey,
  ModKey,
  RdpResolution,
  RdpColorDepth,
  RdpSound,
  ListFontWeight,
  ListLetterSpacing,
  ListRowHeight,
  ListTextRendering,
  ListIconSize,
  IconColorMode,
  ToolbarSize,
  BackupFrequency,
  FilesDownloadMode,
  FilesConflict,
  FilesDoubleClick,
  FtpEncryption,
  RdpInputMode,
  TransferNotice
} from '@shared/model'
import { PERF_KEYS, MOD_KEYS, RDP_RESOLUTIONS, FTP_ENCRYPTIONS, AUTO_DOWNLOAD_CHOICES } from '@shared/model'
import { ALL_TOOLBAR_BUTTONS } from '@shared/model'
import type { UpdateInfo, BackupInfo } from '@shared/ipc'
import { LANGUAGES, formatBytes, type Lang, type Strings } from '@shared/i18n'
import { useStore } from '../store'
import { useT } from '../i18n'
import type { TabCompanyMode, TabCompanyWidth } from '@shared/tabCompany'
import { Modal, Card, Row, Toggle, Select, SliderRow } from './ui'
import { ICON_PALETTE, PlusIcon, ChevronUpIcon, ChevronDownIcon, GearIcon, PaletteIcon, RdpIcon, SshIcon, FtpIcon, GlobeIcon, BellIcon, LockIcon } from '../icons'
import { CUSTOM_COLOR } from '../colors'
import { IS_WIN } from '../platform'
import { IS_NATIVE, send } from '../native/host'
import { TOOLBAR_ICON } from './Sidebar'
import { ContextMenu } from './ContextMenu'
import { SIDEBAR_COLORS, TAB_BAR_COLORS, STANDARD_TAB_BAR } from '@shared/theme'

type Section = 'general' | 'appearance' | 'rdp' | 'terminal' | 'files' | 'vpn' | 'notifications' | 'security'

/** Sections in the row at the top, like macOS app settings. */
const SECTIONS: Section[] = ['general', 'appearance', 'rdp', 'terminal', 'files', 'vpn', 'notifications', 'security']
/** Sections that were separate before 1.24, still asked for by name. */
const MOVED: Record<string, Section> = { toolbar: 'appearance', updates: 'general' }

const SECTION_ICON: Record<Section, (p: { size?: number; color?: string }) => React.ReactNode> = {
  general: GearIcon,
  appearance: PaletteIcon,
  rdp: RdpIcon,
  terminal: SshIcon,
  files: FtpIcon,
  vpn: GlobeIcon,
  notifications: BellIcon,
  security: LockIcon
}

export function SettingsDialog({ windowed }: { windowed?: boolean } = {}) {
  const L = useT()
  const [section, setSection] = useState<Section>(() => {
    const want = useStore.getState().settingsSection
    const id = want ? (MOVED[want] ?? want) : null
    return id && SECTIONS.includes(id as Section) ? (id as Section) : 'general'
  })
  const close = () => (windowed ? send('app.closeWindow') : useStore.getState().setSettingsOpen(false))
  // Orkestro for Windows: no Notifications section (they were about Classic's own RDP file copying).
  const sections = IS_NATIVE ? SECTIONS.filter((id) => id !== 'notifications') : SECTIONS
  useEffect(() => {
    if (!windowed) return
    const onKey = (e: KeyboardEvent) => e.key === 'Escape' && !document.querySelector('[data-modal]') && close()
    window.addEventListener('keydown', onKey)
    return () => window.removeEventListener('keydown', onKey)
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [windowed])

  // The size of Orkestro X's settings window, which the owner finds easier to read.
  const Frame = windowed ? WindowFrame : Modal
  return (
    <Frame width={620} height={650} onClose={close} onEnter={close}>
      <nav
        className="flex shrink-0 justify-center gap-[1px] px-2 pb-[7px] pt-[9px]"
        style={{ background: 'var(--sidebar)', borderBottom: '1px solid var(--separator)' }}
      >
        {sections.map((id) => {
          const on = section === id
          const Icon = SECTION_ICON[id]
          return (
            <button
              key={id}
              onClick={() => setSection(id)}
              className="flex min-w-[54px] flex-col items-center gap-[3px] rounded-[7px] px-[6px] pb-[4px] pt-[6px] outline-none"
              style={{
                background: on ? 'color-mix(in srgb, var(--accent) 14%, transparent)' : undefined,
                color: on ? 'var(--accent)' : 'var(--text)'
              }}
            >
              <Icon size={22} color={on ? 'var(--accent)' : 'var(--text-2)'} />
              <span className="whitespace-nowrap text-[11px]">{L.settings.sections[id]}</span>
            </button>
          )
        })}
      </nav>
      <div className="min-h-0 flex-1 overflow-y-auto px-6 pt-4">
        <h2 className="mb-4 text-[17px] font-semibold">{L.settings.sections[section]}</h2>
        {section === 'general' && (
          <>
            <General />
            <Updates />
          </>
        )}
        {section === 'appearance' && (
          <>
            <ThemeSettings />
            <ListSettings />
            <TabSettings />
            <ToolbarSettings />
          </>
        )}
        {section === 'rdp' && <RdpSettings />}
        {section === 'terminal' && <TerminalSettings />}
        {section === 'files' && <FilesSettings />}
        {section === 'vpn' && <VpnSettings />}
        {section === 'notifications' && <NotificationSettings />}
        {section === 'security' && <Security />}
      </div>
      {!windowed && (
        <div className="flex justify-end px-5 py-3" style={{ borderTop: '1px solid var(--separator)' }}>
          <button className="mac-button primary" onClick={close}>
            {L.common.done}
          </button>
        </div>
      )}
    </Frame>
  )
}

/** The settings window of Orkestro for Windows: the whole page, no dialog around it. */
function WindowFrame({ children }: { width: number; height?: number; onClose: () => void; onEnter?: () => void; children: React.ReactNode }) {
  return (
    <div className="flex h-full flex-col" style={{ background: 'var(--content)' }}>
      {children}
    </div>
  )
}

/** Settings → Notifications: transfer cards and panels, macOS notifications, the Dock. */
function NotificationSettings() {
  const L = useT()
  const N = L.settings.notify
  const s = useStore((st) => st.settings)
  const update = useStore.getState().updateSettings
  const notice = [
    { value: 'all' as const, label: N.any },
    { value: 'large' as const, label: N.large },
    { value: 'never' as const, label: N.never }
  ]
  return (
    <>
      <Card title={L.settings.sections.rdp}>
        <Row label={N.rdpCard} hint={N.rdpCardHint}>
          <Select<TransferNotice> value={s.rdpTransferCard} onChange={(rdpTransferCard) => update({ rdpTransferCard })} options={notice} />
        </Row>
        <Row label={N.autoDownload} hint={N.autoDownloadHint}>
          <Select<string>
            value={String(s.rdpAutoDownloadMb)}
            onChange={(v) => update({ rdpAutoDownloadMb: Number(v) })}
            options={AUTO_DOWNLOAD_CHOICES.map((mb) => ({ value: String(mb), label: mb ? N.mb(mb) : N.alwaysAsk }))}
          />
        </Row>
      </Card>
      <Card title={L.settings.sections.files}>
        <Row label={N.filesPanel} hint={N.filesPanelHint}>
          <Select<TransferNotice>
            value={s.filesTransferPanel}
            onChange={(filesTransferPanel) => update({ filesTransferPanel })}
            options={notice}
          />
        </Row>
      </Card>
      <Card title={IS_WIN ? 'Windows' : 'macOS'}>
        <Row label={N.downloadDone} hint={N.downloadDoneHint} end>
          <Toggle value={s.notifyDownloads} onChange={(notifyDownloads) => update({ notifyDownloads })} />
        </Row>
        <Row label={N.dock} hint={N.dockHint} end>
          <Toggle value={s.dockProgress} onChange={(dockProgress) => update({ dockProgress })} />
        </Row>
      </Card>
    </>
  )
}

function General() {
  const L = useT()
  const s = useStore((st) => st.settings)
  const update = useStore.getState().updateSettings
  return (
    <Card>
      <Row label={L.settings.language} hint={L.settings.languageHint}>
        <Select<Lang> value={s.language} onChange={(language) => update({ language })} options={LANGUAGES} />
      </Row>
      <Row label={L.settings.theme}>
        <Select<Theme>
          value={s.theme}
          onChange={(theme) => update({ theme })}
          options={[
            { value: 'system', label: L.settings.themes.system },
            { value: 'light', label: L.settings.themes.light },
            { value: 'dark', label: L.settings.themes.dark }
          ]}
        />
      </Row>
    </Card>
  )
}

/**
 * Color dots like macOS Accent color: the system accent, the palette, then your own color — a click
 * on it opens the macOS Colors window (the color input of Chromium).
 */
function Swatches({
  value,
  accent,
  custom,
  onChange,
  onCustom
}: {
  value: number
  accent: string
  custom: string
  onChange: (idx: number) => void
  onCustom: (hex: string) => void
}) {
  const L = useT()
  const ring = '0 0 0 2px var(--card), 0 0 0 4px rgba(128,128,128,0.6)'
  // The Colors window sends every change while you drag in it: the vault is written once it settles.
  const timer = useRef<ReturnType<typeof setTimeout>>(undefined)
  useEffect(() => () => clearTimeout(timer.current), [])
  return (
    <div className="flex items-center gap-[7px]">
      {[{ name: L.settings.systemColor, color: accent }, ...ICON_PALETTE].map((c, i) => {
        const idx = i - 1
        return (
          <button
            key={c.name}
            title={c.name}
            onClick={() => onChange(idx)}
            className="h-[18px] w-[18px] shrink-0 rounded-full"
            style={{
              background: idx === -1 ? 'conic-gradient(#ff5257,#f7821b,#ffc600,#62ba46,#007aff,#a550a7,#ff5257)' : c.color,
              boxShadow: value === idx ? ring : undefined
            }}
          />
        )
      })}
      <label
        title={L.settings.customColor}
        className="relative flex h-[18px] w-[18px] shrink-0 items-center justify-center rounded-full"
        style={{
          background: custom || undefined,
          border: custom ? undefined : '1.5px dashed var(--text-3)',
          boxShadow: value === CUSTOM_COLOR ? ring : undefined,
          color: 'var(--text-3)'
        }}
      >
        {!custom && <span className="text-[12px] leading-none">+</span>}
        <input
          type="color"
          value={custom || '#007aff'}
          onClick={() => custom && onChange(CUSTOM_COLOR)}
          onChange={(e) => {
            const hex = e.target.value
            clearTimeout(timer.current)
            timer.current = setTimeout(() => onCustom(hex), 250)
          }}
          className="absolute inset-0 h-full w-full cursor-default opacity-0"
          aria-label={L.settings.customColor}
        />
      </label>
    </div>
  )
}

/**
 * A row of named colours and "your own colour" at the end (as the icon colours have it): the own
 * colour is kept and picked again with one click. White swatches get a thin ring to be seen.
 */
function NamedSwatches<K extends string>({
  options,
  value,
  custom,
  onChange,
  onCustom
}: {
  options: { key: K; name: string; color: string }[]
  value: K | 'custom'
  custom: string
  onChange: (key: K | 'custom') => void
  onCustom: (hex: string) => void
}) {
  const L = useT()
  const ring = '0 0 0 2px var(--card), 0 0 0 4px rgba(128,128,128,0.6)'
  const edge = 'inset 0 0 0 1px rgba(0,0,0,0.15)'
  const timer = useRef<ReturnType<typeof setTimeout>>(undefined)
  useEffect(() => () => clearTimeout(timer.current), [])
  return (
    <div className="flex flex-wrap items-center gap-[7px]">
      {options.map((o) => (
        <button
          key={o.key}
          title={o.name}
          aria-label={o.name}
          onClick={() => onChange(o.key)}
          className="h-[18px] w-[18px] shrink-0 rounded-full"
          style={{ background: o.color, boxShadow: value === o.key ? `${edge}, ${ring}` : edge }}
        />
      ))}
      <label
        title={L.settings.customColor}
        className="relative flex h-[18px] w-[18px] shrink-0 items-center justify-center rounded-full"
        style={{
          background: custom || undefined,
          border: custom ? undefined : '1.5px dashed var(--text-3)',
          boxShadow: value === 'custom' ? `${edge}, ${ring}` : custom ? edge : undefined,
          color: 'var(--text-3)'
        }}
      >
        {!custom && <span className="text-[12px] leading-none">+</span>}
        <input
          type="color"
          value={custom || '#ffffff'}
          onClick={() => custom && onChange('custom')}
          onChange={(e) => {
            const hex = e.target.value
            clearTimeout(timer.current)
            timer.current = setTimeout(() => onCustom(hex), 250)
          }}
          className="absolute inset-0 h-full w-full cursor-default opacity-0"
          aria-label={L.settings.customColor}
        />
      </label>
    </div>
  )
}

/** Appearance → Theme: the sidebar's and the tab bar's colours (first in the section, owner's choice). */
function ThemeSettings() {
  const L = useT()
  const T = L.settings.themeColors
  const s = useStore((st) => st.settings)
  const accent = useStore((st) => st.accent)
  const update = useStore.getState().updateSettings
  const sidebarKeys = Object.keys(SIDEBAR_COLORS) as (keyof typeof SIDEBAR_COLORS)[]
  const barKeys = Object.keys(TAB_BAR_COLORS) as (keyof typeof TAB_BAR_COLORS)[]
  return (
    <Card title={T.title} hint={T.hint}>
      {/* Both rows as the icon colours: 10 circles, the same hues in the same columns. */}
      <Row label={T.sidebar} end>
        <NamedSwatches<keyof typeof SIDEBAR_COLORS>
          options={sidebarKeys.map((k) => ({ key: k, name: T.sidebarColors[k], color: SIDEBAR_COLORS[k] }))}
          value={s.sidebarColor}
          custom={s.sidebarCustomColor}
          onChange={(sidebarColor) => update({ sidebarColor })}
          onCustom={(sidebarCustomColor) => update({ sidebarCustomColor, sidebarColor: 'custom' })}
        />
      </Row>
      <Row label={T.tabBar} end>
        <NamedSwatches<'standard' | keyof typeof TAB_BAR_COLORS>
          options={[
            { key: 'standard' as const, name: T.tabBarColors.standard, color: STANDARD_TAB_BAR },
            ...barKeys.map((k) => ({ key: k, name: T.tabBarColors[k], color: TAB_BAR_COLORS[k] }))
          ]}
          value={s.tabBarColor}
          custom={s.tabBarCustomColor}
          onChange={(tabBarColor) => update({ tabBarColor })}
          onCustom={(tabBarCustomColor) => update({ tabBarCustomColor, tabBarColor: 'custom' })}
        />
      </Row>
      {/* Orkestro for Windows only: the Mac's top row holds the window's own buttons. */}
      {IS_WIN && (
        <Row label={T.fullWidth} hint={T.fullWidthHint} end>
          <Toggle value={s.tabBarFullWidth} onChange={(tabBarFullWidth) => update({ tabBarFullWidth })} />
        </Row>
      )}
    </Card>
  )
}

/** Everything about how the connection list looks. Defaults = the original look. */
function ListSettings() {
  const L = useT()
  const s = useStore((st) => st.settings)
  const accent = useStore((st) => st.accent)
  const update = useStore.getState().updateSettings
  const num = <T extends number>(v: T[]) => v.map((n) => ({ value: String(n), label: `${n} px` }))
  return (
    <>
      {/* Not first in the section any more (Theme is, since 1.31): it needs its title. */}
      <Card title={L.settings.connectionList}>
        <Row label={L.settings.order} hint={L.settings.orderHint}>
          <Select<SortMode>
            value={s.sort}
            onChange={(sort) => update({ sort })}
            options={[
              { value: 'az', label: L.settings.sortAz },
              { value: 'manual', label: L.settings.sortManual }
            ]}
          />
        </Row>
      </Card>
      <Card title={L.settings.text}>
        <Row label={L.settings.textSize}>
          <Select<string>
            value={String(s.listFontSize)}
            onChange={(v) => update({ listFontSize: Number(v) })}
            options={num([11, 12, 13, 14, 15])}
          />
        </Row>
        <Row label={L.settings.fontWeight}>
          <Select<ListFontWeight>
            value={s.listFontWeight}
            onChange={(listFontWeight) => update({ listFontWeight })}
            options={(['regular', 'medium', 'semibold'] as const).map((value) => ({ value, label: L.settings.weights[value] }))}
          />
        </Row>
        <Row label={L.settings.letterSpacing}>
          <Select<ListLetterSpacing>
            value={s.listLetterSpacing}
            onChange={(listLetterSpacing) => update({ listLetterSpacing })}
            options={(['normal', 'tight', 'tighter'] as const).map((value) => ({ value, label: L.settings.spacings[value] }))}
          />
        </Row>
        <Row label={L.settings.contrast}>
          <Select<Contrast>
            value={s.contrast}
            onChange={(contrast) => update({ contrast })}
            options={[
              { value: 'high', label: L.settings.high },
              { value: 'normal', label: L.settings.normal }
            ]}
          />
        </Row>
        {/* macOS font smoothing: it changes nothing on Windows. */}
        {!IS_WIN && (
          <Row label={L.settings.textRendering}>
            <Select<ListTextRendering>
              value={s.listTextRendering}
              onChange={(listTextRendering) => update({ listTextRendering })}
              options={(['macos', 'thin'] as const).map((value) => ({ value, label: L.settings.renderings[value] }))}
            />
          </Row>
        )}
        <Row label={L.settings.rowHeight}>
          <Select<string>
            value={String(s.listRowHeight)}
            onChange={(v) => update({ listRowHeight: Number(v) as ListRowHeight })}
            options={num([22, 24, 28])}
          />
        </Row>
      </Card>
      <Card title={L.settings.icons} hint={L.settings.iconsHint}>
        <Row label={L.settings.iconSize}>
          <Select<string>
            value={String(s.listIconSize)}
            onChange={(v) => update({ listIconSize: Number(v) as ListIconSize })}
            options={num([16, 18, 20])}
          />
        </Row>
        <Row label={L.settings.weight}>
          <Select<IconWeight>
            value={s.iconWeight}
            onChange={(iconWeight) => update({ iconWeight })}
            options={[
              { value: 'regular', label: 'Regular' },
              { value: 'bold', label: 'Bold' },
              { value: 'heavy', label: 'Heavy' }
            ]}
          />
        </Row>
        <Row label={L.settings.iconColorMode}>
          <Select<IconColorMode>
            value={s.iconColorMode}
            onChange={(iconColorMode) => update({ iconColorMode })}
            options={(['single', 'type'] as const).map((value) => ({ value, label: L.settings.iconModes[value] }))}
          />
        </Row>
        {s.iconColorMode === 'single' ? (
          <Row label={L.settings.color}>
            <Swatches
              value={s.iconColor}
              accent={accent}
              custom={s.iconCustomColor}
              onChange={(iconColor) => update({ iconColor })}
              onCustom={(iconCustomColor) => update({ iconCustomColor, iconColor: CUSTOM_COLOR })}
            />
          </Row>
        ) : (
          (['folder', 'rdp', 'ssh', 'ftp'] as const).map((k) => (
            <Row key={k} label={L.settings.typeNames[k]}>
              <Swatches
                value={s.typeColors[k]}
                accent={accent}
                custom={s.typeCustomColors?.[k] ?? ''}
                onChange={(v) => update({ typeColors: { ...s.typeColors, [k]: v } })}
                onCustom={(hex) => {
                  // The latest settings: several kinds may be changed one after another.
                  const cur = useStore.getState().settings
                  update({
                    typeCustomColors: { ...cur.typeCustomColors, [k]: hex },
                    typeColors: { ...cur.typeColors, [k]: CUSTOM_COLOR }
                  })
                }}
              />
            </Row>
          ))
        )}
      </Card>
    </>
  )
}

export const gfxOptions = (L: Strings): { value: GfxMode; label: string }[] =>
  (['auto', 'noh264', 'classic'] as const).map((value) => ({ value, label: L.settings.gfx[value] }))

export const resolutionOptions = (L: Strings): { value: RdpResolution; label: string }[] =>
  RDP_RESOLUTIONS.map((value) => ({ value, label: value === 'window' ? L.settings.matchWindow : value.replace('x', ' × ') }))

export const depthOptions = (L: Strings): { value: string; label: string }[] =>
  ([32, 24, 16, 15] as const).map((v) => ({ value: String(v), label: L.settings.depth(v) }))

export const soundOptions = (L: Strings): { value: RdpSound; label: string }[] =>
  (['local', 'remote', 'off'] as const).map((value) => ({ value, label: L.settings.sounds[value] }))

export const perfLabel = (L: Strings, k: PerfKey): string => L.settings.perf[k]

export const MOD_LABEL: Record<ModKey, string> = { shift: '⇧ Shift', ctrl: '⌃ Control', alt: '⌥ Option', cmd: '⌘ Command' }

export const inputOptions = (L: Strings): { value: RdpInputMode; label: string }[] => [
  { value: 'keys', label: L.settings.rdpInputs.keys },
  { value: 'chars', label: L.settings.rdpInputs.chars }
]

export const modOptions = (L: Strings): { value: ModTarget; label: string }[] => [
  { value: 'shift', label: 'Shift' },
  { value: 'ctrl', label: 'Ctrl' },
  { value: 'alt', label: 'Alt' },
  { value: 'win', label: 'Win' },
  { value: 'none', label: L.settings.modNone }
]

function RdpSettings() {
  const L = useT()
  const s = useStore((st) => st.settings)
  const update = useStore.getState().updateSettings
  return (
    <>
      <Card title={L.settings.graphics} hint={L.settings.graphicsHint}>
        <Row label={L.settings.graphicsMode}>
          <Select<GfxMode> value={s.rdpGfx} onChange={(rdpGfx) => update({ rdpGfx })} options={gfxOptions(L)} />
        </Row>
      </Card>
      <Card title={L.settings.display}>
        <Row label={L.settings.resolution}>
          <Select<RdpResolution>
            value={s.rdpResolution}
            onChange={(rdpResolution) => update({ rdpResolution })}
            options={resolutionOptions(L)}
          />
        </Row>
        {/* Symmetric scale: 50 % at the left, 100 % in the middle, 200 % at the right. */}
        <SliderRow
          label={L.settings.zoom}
          value={s.rdpZoom}
          min={0}
          max={100}
          step={1}
          toTrack={(z) => (Math.log2(z / 50) / 2) * 100}
          fromTrack={(p) => Math.min(200, Math.max(50, Math.round((50 * 2 ** (p / 50)) / 5) * 5))}
          marks={[L.settings.zoomSmaller, '100%', L.settings.zoomLarger]}
          hint={L.settings.zoomHint}
          format={(v) => `${v}%`}
          onChange={(rdpZoom) => update({ rdpZoom })}
        />
        <Row label={L.settings.colorDepth}>
          <Select<string>
            value={String(s.rdpColorDepth)}
            onChange={(v) => update({ rdpColorDepth: Number(v) as RdpColorDepth })}
            options={depthOptions(L)}
          />
        </Row>
      </Card>
      <Card title={IS_WIN ? 'High DPI' : 'Retina'} hint={L.settings.retinaHint}>
        <Row label={IS_WIN ? 'High DPI' : 'High DPI (Retina)'} end>
          <Toggle value={s.rdpHighDpi} onChange={(rdpHighDpi) => update({ rdpHighDpi })} />
        </Row>
      </Card>
      <Card title={L.settings.performance} hint={L.settings.performanceHint}>
        {PERF_KEYS.map((k) => (
          <Row key={k} label={perfLabel(L, k)} end>
            <Toggle value={s.rdpPerf[k]} onChange={(v) => update({ rdpPerf: { ...s.rdpPerf, [k]: v } })} />
          </Row>
        ))}
      </Card>
      <Card title={L.settings.rdpInput} hint={L.settings.rdpInputHint}>
        <Row label={L.settings.rdpInput}>
          <Select<RdpInputMode> value={s.rdpInput} onChange={(rdpInput) => update({ rdpInput })} options={inputOptions(L)} />
        </Row>
      </Card>
      {/* Mac modifier keys (⌘ ⌥ ⌃): on Windows the keys go to the server as they are. */}
      {!IS_WIN && (
        <Card title={L.settings.modifiers} hint={L.settings.modifiersHint}>
          {MOD_KEYS.map((k) => (
            <Row key={k} label={MOD_LABEL[k]}>
              <Select<ModTarget>
                value={s.rdpMods[k]}
                onChange={(v) => update({ rdpMods: { ...s.rdpMods, [k]: v } })}
                options={modOptions(L)}
              />
            </Row>
          ))}
        </Card>
      )}
      <Card title={L.settings.scrolling} hint={L.settings.scrollingHint}>
        <Row label={L.settings.speed}>
          <Select<ScrollSpeed>
            value={s.scrollSpeed}
            onChange={(scrollSpeed) => update({ scrollSpeed })}
            options={[
              { value: 'slow', label: L.settings.speeds.slow },
              { value: 'normal', label: L.settings.speeds.normal },
              { value: 'fast', label: L.settings.speeds.fast }
            ]}
          />
        </Row>
      </Card>
      <Card title={L.settings.clipSound}>
        <Row label={L.settings.clipboard} end>
          <Toggle value={s.rdpClipboard} onChange={(rdpClipboard) => update({ rdpClipboard })} />
        </Row>
        <Row label={L.settings.sound}>
          <Select<RdpSound> value={s.rdpSound} onChange={(rdpSound) => update({ rdpSound })} options={soundOptions(L)} />
        </Row>
      </Card>
      <Card title={L.settings.sections.security}>
        <Row label={L.settings.certCheck} hint={L.settings.certCheckHint} end>
          <Toggle value={s.rdpCertCheck} onChange={(rdpCertCheck) => update({ rdpCertCheck })} />
        </Row>
        <Row label={L.settings.nla} hint={L.settings.nlaHint} end>
          <Toggle value={s.rdpNla} onChange={(rdpNla) => update({ rdpNla })} />
        </Row>
      </Card>
    </>
  )
}

function VpnSettings() {
  const L = useT()
  const s = useStore((st) => st.settings)
  const update = useStore.getState().updateSettings
  return (
    <Card hint={L.settings.vpnHint}>
      <Row label={L.settings.vpnAfterLast} end>
        <Toggle value={s.vpnDisconnectAfterLast} onChange={(vpnDisconnectAfterLast) => update({ vpnDisconnectAfterLast })} />
      </Row>
      <Row label={L.settings.vpnOnQuit} end>
        <Toggle value={s.vpnDisconnectOnQuit} onChange={(vpnDisconnectOnQuit) => update({ vpnDisconnectOnQuit })} />
      </Row>
      <Row label={L.settings.vpnShowInTabBar} end>
        <Toggle value={s.vpnShowInTabBar} onChange={(vpnShowInTabBar) => update({ vpnShowInTabBar })} />
      </Row>
      <Row label={L.settings.vpnSwitchOthers} hint={L.settings.vpnSwitchOthersHint} end>
        <Toggle value={s.vpnSwitchOthers} onChange={(vpnSwitchOthers) => update({ vpnSwitchOthers })} />
      </Row>
      {/* Only matters while another company's VPN is taken down. */}
      <Row label={L.settings.vpnAskSwitch} end>
        <Toggle value={s.vpnAskSwitch} disabled={!s.vpnSwitchOthers} onChange={(vpnAskSwitch) => update({ vpnAskSwitch })} />
      </Row>
    </Card>
  )
}

function TerminalSettings() {
  const L = useT()
  const s = useStore((st) => st.settings)
  const update = useStore.getState().updateSettings
  return (
    <>
      <Card hint={L.settings.terminalHint}>
        <Row label={L.settings.theme}>
          <Select<TermTheme>
            value={s.terminalTheme}
            onChange={(terminalTheme) => update({ terminalTheme })}
            options={[
              { value: 'app', label: L.settings.termThemes.app },
              { value: 'dark', label: L.settings.termThemes.dark },
              { value: 'light', label: L.settings.termThemes.light }
            ]}
          />
        </Row>
      </Card>
      <Card title={L.settings.terminal}>
        <Row label={L.settings.fontSize} hint={L.settings.fontSizeHint}>
          <Select<string>
            value={String(s.sshFontSize)}
            onChange={(v) => update({ sshFontSize: Number(v) })}
            options={[...new Set([9, 10, 11, 12, 13, 14, 15, 16, 18, 20, 22, 24, 28, 32, s.sshFontSize])]
              .sort((a, b) => a - b)
              .map((n) => ({ value: String(n), label: `${n} px` }))}
          />
        </Row>
        <Row label={L.settings.scrollback}>
          <Select<string>
            value={String(s.sshScrollback)}
            onChange={(v) => update({ sshScrollback: Number(v) })}
            options={[1000, 5000, 10000, 50000, 100000].map((n) => ({ value: String(n), label: L.settings.scrollbackLines(n) }))}
          />
        </Row>
        {/* The Mac Option key; on Windows Alt is Meta in the terminal anyway. */}
        {!IS_WIN && (
          <Row label={L.settings.optionMeta} hint={L.settings.optionMetaHint} end>
            <Toggle value={s.sshOptionMeta} onChange={(sshOptionMeta) => update({ sshOptionMeta })} />
          </Row>
        )}
      </Card>
      <Card title={L.settings.sections.security}>
        <Row label={L.settings.hostKeyCheck} hint={L.settings.hostKeyCheckHint} end>
          <Toggle value={s.sshHostKeyCheck} onChange={(sshHostKeyCheck) => update({ sshHostKeyCheck })} />
        </Row>
      </Card>
    </>
  )
}

function FilesSettings() {
  const L = useT()
  const F = L.settings.files
  const s = useStore((st) => st.settings)
  const update = useStore.getState().updateSettings
  const appName = (p: string) =>
    p
      .split('/')
      .pop()!
      .replace(/\.app$/i, '')
  const EDITOR_SYSTEM = ''
  const EDITOR_PICK = '\u0000pick'
  return (
    <>
      <div className="mb-3 px-1 text-[12px] leading-[1.45]" style={{ color: 'var(--text-2)' }}>
        {F.hint}
      </div>
      <Card title={F.downloads}>
        <Row label={F.downloadTo} hint={s.filesDownloadMode === 'custom' && s.filesDownloadDir ? s.filesDownloadDir : undefined}>
          <div className="flex w-full items-center gap-2">
            <Select<FilesDownloadMode>
              value={s.filesDownloadMode}
              onChange={async (mode) => {
                if (mode === 'custom' && !s.filesDownloadDir) {
                  const dir = await window.orkestro.app.pickFolder()
                  if (!dir) return
                  return update({ filesDownloadMode: mode, filesDownloadDir: dir })
                }
                update({ filesDownloadMode: mode })
              }}
              options={(['downloads', 'ask', 'custom'] as const).map((v) => ({ value: v, label: F.downloadModes[v] }))}
            />
            {s.filesDownloadMode === 'custom' && (
              <button
                className="mac-button shrink-0"
                onClick={async () => {
                  const dir = await window.orkestro.app.pickFolder()
                  if (dir) update({ filesDownloadDir: dir })
                }}
              >
                {F.choose}
              </button>
            )}
          </div>
        </Row>
      </Card>
      <Card title={F.uploads}>
        <Row label={F.conflict} hint={F.conflictHint}>
          <Select<FilesConflict>
            value={s.filesConflict}
            onChange={(filesConflict) => update({ filesConflict })}
            options={(['replace', 'ask', 'skip'] as const).map((v) => ({ value: v, label: F.conflicts[v] }))}
          />
        </Row>
      </Card>
      <Card title={F.opening}>
        <Row label={F.doubleClick}>
          <Select<FilesDoubleClick>
            value={s.filesDoubleClick}
            onChange={(filesDoubleClick) => update({ filesDoubleClick })}
            options={(['auto', 'edit', 'download'] as const).map((v) => ({ value: v, label: F.doubleClicks[v] }))}
          />
        </Row>
        <Row label={F.editor}>
          <Select<string>
            value={s.filesEditor}
            onChange={async (v) => {
              if (v !== EDITOR_PICK) return update({ filesEditor: v })
              const app = await window.orkestro.app.pickApp()
              if (app) update({ filesEditor: app })
            }}
            options={[
              { value: EDITOR_SYSTEM, label: F.editorSystem },
              ...(s.filesEditor ? [{ value: s.filesEditor, label: appName(s.filesEditor) }] : []),
              { value: EDITOR_PICK, label: F.editorPick }
            ]}
          />
        </Row>
      </Card>
      <Card title={F.list}>
        <Row label={F.showHidden}>
          <Toggle value={s.filesShowHidden} onChange={(filesShowHidden) => update({ filesShowHidden })} />
        </Row>
        <Row label={F.parallel}>
          <Select<string>
            value={String(s.filesParallel)}
            onChange={(v) => update({ filesParallel: Number(v) })}
            options={['1', '2', '3', '4'].map((v) => ({ value: v, label: v }))}
          />
        </Row>
      </Card>
      <Card title={F.newConnections}>
        <Row label={F.protocol}>
          <Select<FtpEncryption>
            value={s.ftpDefaultProtocol}
            onChange={(ftpDefaultProtocol) => update({ ftpDefaultProtocol })}
            options={FTP_ENCRYPTIONS.map((v) => ({ value: v, label: L.conn.encryptions[v] }))}
          />
        </Row>
      </Card>
      <Card title={L.settings.sections.security}>
        <Row label={L.settings.certCheck} hint={L.settings.ftpsCertCheckHint} end>
          <Toggle value={s.ftpsCertCheck} onChange={(ftpsCertCheck) => update({ ftpsCertCheck })} />
        </Row>
      </Card>
    </>
  )
}

/** Appearance → Tabs: the company (the connection's folder) on tabs. */
function TabSettings() {
  const L = useT()
  const T = L.settings.tabs
  const s = useStore((st) => st.settings)
  const update = useStore.getState().updateSettings
  const off = s.tabCompanyMode === 'never'
  return (
    <Card title={T.title} hint={T.hint}>
      {/* Orkestro for Windows only, and first (owner's choice): on the Mac tabs follow their titles
          and the × is on the left. */}
      {IS_WIN && (
        <>
          <Row label={T.widthMode}>
            <Select<'dynamic' | 'fixed'>
              value={s.tabWidthMode}
              onChange={(tabWidthMode) => update({ tabWidthMode })}
              options={(['dynamic', 'fixed'] as const).map((v) => ({ value: v, label: T.widthModes[v] }))}
            />
          </Row>
          <Row label={T.closeSide}>
            <Select<'right' | 'left'>
              value={s.tabCloseSide}
              onChange={(tabCloseSide) => update({ tabCloseSide })}
              options={(['right', 'left'] as const).map((v) => ({ value: v, label: T.closeSides[v] }))}
            />
          </Row>
        </>
      )}
      <Row label={T.company}>
        <Select<TabCompanyMode>
          value={s.tabCompanyMode}
          onChange={(tabCompanyMode) => update({ tabCompanyMode })}
          options={(['always', 'same', 'never'] as const).map((v) => ({ value: v, label: T.modes[v] }))}
        />
      </Row>
      <Row label={T.width}>
        <Select<TabCompanyWidth>
          value={s.tabCompanyWidth}
          onChange={(tabCompanyWidth) => update({ tabCompanyWidth })}
          disabled={off}
          options={(['short', 'medium', 'long', 'full'] as const).map((v) => ({ value: v, label: T.widths[v] }))}
        />
      </Row>
      <Row label={T.plain} end>
        <Toggle value={s.tabCompanyPlain} onChange={(tabCompanyPlain) => update({ tabCompanyPlain })} disabled={off} />
      </Row>
    </Card>
  )
}

/**
 * Toolbar → Buttons, as in Orkestro X: only the buttons that are on, each with its icon, order
 * arrows and a switch; a button switched off goes to the Add button menu in the last row.
 */
function ToolbarEditor() {
  const L = useT()
  const toolbar = useStore((st) => st.settings.toolbar)
  const update = useStore.getState().updateSettings
  const hidden = ALL_TOOLBAR_BUTTONS.filter((b) => !toolbar.includes(b))
  const [menu, setMenu] = useState<{ x: number; y: number } | null>(null)
  const move = (i: number, dir: -1 | 1) => {
    const j = i + dir
    if (j < 0 || j >= toolbar.length) return
    const next = [...toolbar]
    ;[next[i], next[j]] = [next[j]!, next[i]!]
    update({ toolbar: next })
  }
  const arrow = 'flex h-6 w-6 items-center justify-center rounded-[5px] hover:bg-[var(--hover)] disabled:opacity-30 disabled:hover:bg-transparent'
  return (
    <>
      {toolbar.map((b, i) => (
        <div key={b} className="flex min-h-[38px] items-center gap-3 px-3 [&+&]:border-t" style={{ borderColor: 'var(--separator)' }}>
          <span className="flex w-[22px] justify-center">{TOOLBAR_ICON[b]({ size: 16 })}</span>
          <span className="min-w-0 flex-1">{L.toolbar[b]}</span>
          <button className={arrow} style={{ color: 'var(--text-2)' }} disabled={i === 0} title={L.settings.moveUp} onClick={() => move(i, -1)}>
            <ChevronUpIcon size={15} />
          </button>
          <button
            className={arrow}
            style={{ color: 'var(--text-2)' }}
            disabled={i === toolbar.length - 1}
            title={L.settings.moveDown}
            onClick={() => move(i, 1)}
          >
            <ChevronDownIcon size={15} />
          </button>
          <Toggle value onChange={() => update({ toolbar: toolbar.filter((x) => x !== b) })} />
        </div>
      ))}
      {hidden.length > 0 && (
        <div className="border-t px-3 py-[6px]" style={{ borderColor: toolbar.length ? 'var(--separator)' : 'transparent' }}>
          <button
            className="flex items-center gap-[6px] rounded-[5px] px-1 py-[3px] hover:bg-[var(--hover)]"
            onClick={(e) => {
              const r = e.currentTarget.getBoundingClientRect()
              setMenu((m) => (m ? null : { x: r.left, y: r.bottom + 4 }))
            }}
          >
            <PlusIcon size={15} />
            {L.settings.addButton}
            <ChevronDownIcon size={13} />
          </button>
        </div>
      )}
      {menu && (
        <ContextMenu
          x={menu.x}
          y={menu.y}
          onClose={() => setMenu(null)}
          items={hidden.map((b) => ({ label: L.toolbar[b], onClick: () => update({ toolbar: [...toolbar, b] }) }))}
        />
      )}
    </>
  )
}

function ToolbarSettings() {
  const L = useT()
  const update = useStore.getState().updateSettings
  const size = useStore((st) => st.settings.toolbarSize)
  const labels = useStore((st) => st.settings.toolbarLabels)
  return (
    <>
      <Card title={L.settings.sections.toolbar}>
        <Row label={L.settings.toolbarSize}>
          <Select<ToolbarSize>
            value={size}
            onChange={(toolbarSize) => update({ toolbarSize })}
            options={(['medium', 'large'] as const).map((value) => ({ value, label: L.settings.toolbarSizes[value] }))}
          />
        </Row>
        <Row label={L.settings.toolbarLabels} end>
          <Toggle value={labels} onChange={(toolbarLabels) => update({ toolbarLabels })} />
        </Row>
      </Card>
      <Card title={L.settings.toolbarButtons} hint={L.settings.toolbarHint}>
        <ToolbarEditor />
      </Card>
    </>
  )
}

function Security() {
  const L = useT()
  const enabled = useStore((st) => st.settings.masterPassword)
  const vaultPath = useStore((st) => st.vault?.path ?? '')
  const [pw, setPw] = useState('')
  const [pw2, setPw2] = useState('')
  const [busy, setBusy] = useState(false)
  const [msg, setMsg] = useState<string | null>(null)

  const [cur, setCur] = useState('')
  const [changing, setChanging] = useState(false)
  // Errors from the main process arrive as "Error invoking remote method …: Error: <text>".
  const errorText = (e: unknown) => String((e as Error)?.message ?? e).replace(/^.*Error: /, '')

  async function run(work: () => Promise<void>, done: string) {
    setBusy(true)
    try {
      await work()
      setPw('')
      setPw2('')
      setCur('')
      setChanging(false)
      setMsg(done)
    } catch (e) {
      setMsg(errorText(e))
    } finally {
      setBusy(false)
    }
  }

  async function enable() {
    if (pw.length < 4) return setMsg(L.settings.tooShort)
    if (pw !== pw2) return setMsg(L.settings.mismatch)
    await run(async () => {
      await window.orkestro.vault.enableMasterPassword(pw)
      useStore.setState((s) => ({ settings: { ...s.settings, masterPassword: true } }))
    }, L.settings.masterOn)
  }

  async function disable() {
    if (!window.confirm(L.settings.masterOffConfirm)) return
    await run(async () => {
      await window.orkestro.vault.disableMasterPassword()
      useStore.setState((s) => ({ settings: { ...s.settings, masterPassword: false } }))
    }, L.settings.masterOff)
  }

  async function change() {
    if (pw.length < 4) return setMsg(L.settings.tooShort)
    if (pw !== pw2) return setMsg(L.settings.mismatch)
    await run(() => window.orkestro.vault.changeMasterPassword(cur, pw), L.settings.masterChanged)
  }

  const field = (value: string, set: (v: string) => void, submit: () => void) => (
    <input
      type="password"
      data-own-enter
      className="mac-field w-full"
      value={value}
      onChange={(e) => set(e.target.value)}
      onKeyDown={(e) => e.key === 'Enter' && !busy && pw && void submit()}
    />
  )

  return (
    <>
      <Card title={L.app.masterPassword} hint={L.settings.masterHint}>
        {enabled ? (
          <>
            <Row label={L.settings.enabled} end>
              <span className="flex gap-2">
                <button className="mac-button" disabled={busy} onClick={() => setChanging((c) => !c)}>
                  {L.settings.changePassword}
                </button>
                <button className="mac-button" disabled={busy} onClick={disable}>
                  {L.settings.turnOff}
                </button>
              </span>
            </Row>
            {changing && (
              <>
                <Row label={L.settings.currentPassword}>{field(cur, setCur, change)}</Row>
                <Row label={L.settings.newPassword}>{field(pw, setPw, change)}</Row>
                <Row label={L.settings.again}>{field(pw2, setPw2, change)}</Row>
                <Row label="" end>
                  <button className="mac-button primary" disabled={busy || !cur || !pw} onClick={change}>
                    {L.settings.changePassword}
                  </button>
                </Row>
              </>
            )}
          </>
        ) : (
          <>
            <Row label={L.settings.password}>{field(pw, setPw, enable)}</Row>
            <Row label={L.settings.again}>{field(pw2, setPw2, enable)}</Row>
            <Row label="" end>
              <button className="mac-button primary" disabled={busy || !pw} onClick={enable}>
                {L.settings.turnOn}
              </button>
            </Row>
          </>
        )}
      </Card>
      {msg && (
        <p className="-mt-3 mb-4 px-1 text-[12px]" style={{ color: 'var(--text-2)' }}>
          {msg}
        </p>
      )}
      <Card title={L.settings.vaultFile}>
        <Row label={L.settings.location} hint={vaultPath} end>
          <button className="mac-button" onClick={() => window.orkestro.app.showVaultInFinder()}>
            {L.settings.showInFinder}
          </button>
        </Row>
      </Card>
      <Backups />
    </>
  )
}

/** Settings → Security → Backup: automatic copies of the connections file, restore. */
function Backups() {
  const L = useT()
  const B = L.backup
  const s = useStore((st) => st.settings)
  const lang = s.language
  const update = useStore.getState().updateSettings
  const [data, setData] = useState<{ dir: string; items: BackupInfo[] } | null>(null)
  const [busy, setBusy] = useState(false)
  const reload = () => void window.orkestro.backups.list().then(setData)
  useEffect(reload, [])

  const fmtDate = (t: number) =>
    new Date(t).toLocaleString(lang === 'ru' ? 'ru-RU' : 'en-US', { dateStyle: 'medium', timeStyle: 'short' })
  const kindLabel = (b: BackupInfo) => (b.kind === 'update' ? B.beforeVersion(b.version ?? '') : B.kinds[b.kind])

  const restore = async (b: BackupInfo) => {
    if (!window.confirm(B.restoreConfirm(fmtDate(b.time)))) return
    setBusy(true)
    const r = await window.orkestro.backups.restore(b.name)
    setBusy(false)
    if (!r.ok) return window.alert(`${B.restoreFailed}: ${r.error ?? ''}`)
    useStore.getState().setSettingsOpen(false)
    await useStore.getState().init()
    useStore.getState().showToast(B.restored)
  }

  return (
    <>
      <Card title={B.title} hint={B.hint}>
        <Row label={B.enabled} end>
          <Toggle value={s.backupEnabled} onChange={(backupEnabled) => update({ backupEnabled })} />
        </Row>
        <Row label={B.frequency}>
          <Select<BackupFrequency>
            value={s.backupFrequency}
            onChange={(backupFrequency) => update({ backupFrequency })}
            options={(['daily', 'weekly', 'launch'] as const).map((value) => ({ value, label: B.frequencies[value] }))}
          />
        </Row>
        <Row label={B.keep}>
          <Select<string>
            value={String(s.backupKeep)}
            onChange={(v) => update({ backupKeep: Number(v) })}
            options={[7, 14, 30].map((n) => ({ value: String(n), label: B.keepN(n) }))}
          />
        </Row>
        <Row label={B.folder} hint={data?.dir} end>
          <button className="mac-button" onClick={() => void window.orkestro.backups.showInFinder()}>
            {L.settings.showInFinder}
          </button>
        </Row>
        <Row label="" end>
          <button
            className="mac-button"
            disabled={busy}
            onClick={async () => {
              setBusy(true)
              await window.orkestro.backups.now()
              setBusy(false)
              reload()
              useStore.getState().showToast(B.made)
            }}
          >
            {B.now}
          </button>
        </Row>
      </Card>
      <Card title={B.list}>
        {data && data.items.length === 0 && (
          <div className="px-3 py-3 text-[12px]" style={{ color: 'var(--text-2)' }}>
            {B.empty}
          </div>
        )}
        {data?.items.map((b) => {
          // A backup that cannot be opened here says why, and its Restore button is off.
          const blocked = b.access === 'otherKey' || b.access === 'damaged'
          const note = b.access === 'master' ? B.withMaster : b.access === 'otherKey' ? B.otherKey : b.access === 'damaged' ? B.damaged : ''
          const hint = [kindLabel(b), formatBytes(b.size, L), note].filter(Boolean).join(' · ')
          return (
            <Row key={b.name} label={fmtDate(b.time)} hint={hint} end>
              <button className="mac-button" disabled={busy || blocked} onClick={() => void restore(b)}>
                {B.restore}
              </button>
            </Row>
          )
        })}
      </Card>
    </>
  )
}

function Updates() {
  const L = useT()
  const s = useStore((st) => st.settings)
  const update = useStore.getState().updateSettings
  const [info, setInfo] = useState<UpdateInfo | null>(null)
  const [busy, setBusy] = useState(false)
  return (
    <Card title={L.settings.sections.updates} hint={L.settings.updatesHint}>
      <Row label={L.settings.checkOnLaunch} end>
        <Toggle value={s.checkUpdates} onChange={(checkUpdates) => update({ checkUpdates })} />
      </Row>
      <Row label={L.settings.checkNow} hint={info ? describeUpdate(info, L) : undefined} end>
        {info?.newer && info.url && (
          <button className="mac-button primary" onClick={() => window.orkestro.app.openExternal(info.download ?? info.url!)}>
            {L.common.download}
          </button>
        )}
        <button
          className="mac-button"
          disabled={busy}
          onClick={async () => {
            setBusy(true)
            setInfo(await window.orkestro.updates.check())
            setBusy(false)
          }}
        >
          {L.settings.check}
        </button>
      </Row>
    </Card>
  )
}

export function describeUpdate(info: UpdateInfo, L: Strings): string {
  if (!info.ok) return info.error ?? L.settings.checkFailed
  if (info.newer) return L.app.updateAvailable(info.latest ?? '')
  return L.settings.upToDate
}
