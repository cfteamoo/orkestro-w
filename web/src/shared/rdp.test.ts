import { describe, it, expect } from 'vitest'
import type { TreeNode, RdpNode, FolderNode } from './model'
import { DEFAULT_SETTINGS } from './model'
import {
  resolveGfx,
  resolvePerf,
  resolveMods,
  helperOptions,
  modifierScancode,
  macModifier,
  WheelAccumulator,
  isDiscreteWheel,
  resolveRdp,
  resolveInput,
  remoteGeometry,
  deviceScaleFor
} from './rdp'

const folder = (id: string, parentId: string | null, extra: Partial<FolderNode> = {}): FolderNode => ({
  id,
  kind: 'folder',
  name: id,
  parentId,
  order: 0,
  ...extra
})
const rdp = (id: string, parentId: string | null, extra: Partial<RdpNode> = {}): RdpNode => ({
  id,
  kind: 'rdp',
  name: id,
  parentId,
  order: 0,
  host: 'h',
  port: 3389,
  username: '',
  domain: '',
  password: null,
  ...extra
})

describe('graphics mode inheritance', () => {
  const nodes: TreeNode[] = [
    folder('co', null, { gfx: 'classic' }),
    folder('sub', 'co'),
    rdp('a', 'sub'),
    rdp('b', 'sub', { gfx: 'noh264' })
  ]
  it('connection → folder → global', () => {
    expect(resolveGfx(nodes, 'b', DEFAULT_SETTINGS).value).toBe('noh264')
    expect(resolveGfx(nodes, 'a', DEFAULT_SETTINGS)).toEqual({ value: 'classic', source: 'folder' })
    expect(resolveGfx([rdp('x', null)], 'x', DEFAULT_SETTINGS)).toEqual({ value: 'noh264', source: 'global' })
  })
})

describe('performance flags and modifiers', () => {
  it('override or global', () => {
    // Out of the box only font smoothing is on (owner's choice); a connection turns one back on.
    const perf = resolvePerf(rdp('a', null, { perf: { wallpaper: 'on' } }), DEFAULT_SETTINGS)
    expect(perf.wallpaper).toBe(true)
    expect(perf.font).toBe(true)
    expect(helperOptions('auto', perf)).toBe('gfx=auto;font=1;comp=0;themes=0;wallpaper=1;menuanim=0;fulldrag=0')
  })
  it('Cmd sends Ctrl by default, per-connection override wins', () => {
    expect(resolveMods(undefined, DEFAULT_SETTINGS).cmd).toBe('ctrl')
    expect(resolveMods(rdp('a', null, { mods: { cmd: 'win' } }), DEFAULT_SETTINGS).cmd).toBe('win')
  })
  it('scancodes', () => {
    expect(macModifier('MetaRight')).toEqual({ key: 'cmd', right: true })
    expect(modifierScancode('ctrl', true)).toEqual({ code: 0x1d, ext: true })
    expect(modifierScancode('win', false)).toEqual({ code: 0x5b, ext: true })
    expect(modifierScancode('none', false)).toBeNull()
  })
})

describe('wheel accumulation', () => {
  it('mouse wheel: one notch per click regardless of delta size', () => {
    const w = new WheelAccumulator(30)
    expect(w.feed(100, true)).toBe(1)
    expect(w.feed(-300, true)).toBe(-1)
  })
  it('trackpad: sums small deltas into whole notches, linear', () => {
    const w = new WheelAccumulator(30)
    expect(w.feed(10, false)).toBe(0)
    expect(w.feed(10, false)).toBe(0)
    expect(w.feed(15, false)).toBe(1) // 35 → 1 notch, 5 left
    expect(w.feed(85, false)).toBe(3) // 90 → 3 notches
  })
  it('trackpad: direction change resets the remainder', () => {
    const w = new WheelAccumulator(30)
    w.feed(25, false)
    expect(w.feed(-30, false)).toBe(-1)
  })
  it('detects a notched wheel', () => {
    expect(isDiscreteWheel(0, -120, 100)).toBe(true)
    expect(isDiscreteWheel(0, -9, 3)).toBe(false)
    expect(isDiscreteWheel(1, undefined, 3)).toBe(true)
  })
})

describe('display: High DPI and picture scale', () => {
  const geo = (cssW: number, cssH: number, hidpi: boolean, zoom = 100) =>
    remoteGeometry(cssW, cssH, 2, { hidpi, zoom, resolution: 'window' })

  it('defaults: High DPI, scale 100, no sound (owner choice); 1:1 CSS pixels without High DPI', () => {
    const d = resolveRdp(undefined, DEFAULT_SETTINGS)
    expect(d).toEqual({
      hidpi: true,
      zoom: 100,
      resolution: 'window',
      colorDepth: 32,
      clipboard: true,
      sound: 'off',
      nla: true,
      console: false,
      certCheck: false
    })
    expect(geo(1200, 800, false)).toMatchObject({ w: 1200, h: 800, desktopScale: 100 })
    // Rounded up to an even width: the picture covers the view, no empty strip.
    expect(geo(1201, 800, false)).toMatchObject({ w: 1202, h: 800 })
    expect(geo(1200.5, 799.5, false)).toMatchObject({ w: 1202, h: 800 })
  })

  it('High DPI: device pixels; 100 % looks like before (Windows 200 %)', () => {
    expect(geo(1200, 800, true)).toMatchObject({ w: 2400, h: 1600, desktopScale: 200, deviceScale: 180 })
    expect(geo(1200, 800, true, 75)).toMatchObject({ w: 2400, desktopScale: 150, deviceScale: 140 })
    expect(geo(1200, 800, true, 50)).toMatchObject({ w: 2400, desktopScale: 100 })
  })

  it('picture scale without High DPI: Windows scaling above 100 %, more pixels below', () => {
    expect(geo(1200, 800, false, 150)).toMatchObject({ w: 1200, desktopScale: 150 })
    expect(geo(1200, 800, false, 50)).toMatchObject({ w: 2400, h: 1600, desktopScale: 100 })
  })

  it('fixed resolution ignores the window', () => {
    expect(remoteGeometry(900, 600, 2, { hidpi: true, zoom: 100, resolution: '1920x1080' })).toMatchObject({
      w: 1920,
      h: 1080,
      fixed: true,
      desktopScale: 100
    })
  })

  it('connection overrides and helper options', () => {
    const d = resolveRdp(
      rdp('a', null, { zoom: 150, colorDepth: 16, clipboard: 'off', sound: 'off', nla: 'off' }),
      DEFAULT_SETTINGS
    )
    expect(d).toMatchObject({ zoom: 150, colorDepth: 16, clipboard: false, sound: 'off', nla: false })
    const g = geo(1200, 800, false, d.zoom)
    const opts = helperOptions('auto', resolvePerf(rdp('a', null), DEFAULT_SETTINGS), { ...g, display: d })
    expect(opts).toContain('dsf=150;devsf=140')
    expect(opts).toContain('bpp=16;clip=0;snd=off;nla=0')
    expect(opts).not.toContain('console')
    const admin = resolveRdp(rdp('b', null, { console: true }), DEFAULT_SETTINGS)
    expect(helperOptions('auto', resolvePerf(rdp('b', null), DEFAULT_SETTINGS), { display: admin })).toContain('console=1')
    expect(opts).not.toContain('cert=')
    expect(opts).not.toContain('retry=')
    // Right after Orkestro brought the VPN up: the helper may try once more.
    expect(helperOptions('auto', resolvePerf(rdp('a', null), DEFAULT_SETTINGS), { display: d, retry: true })).toMatch(/;retry=1$/)
  })
  it('certificate check: connection override, else global', () => {
    const on = { ...DEFAULT_SETTINGS, rdpCertCheck: true }
    expect(resolveRdp(undefined, DEFAULT_SETTINGS).certCheck).toBe(false)
    expect(resolveRdp(rdp('a', null), on).certCheck).toBe(true)
    expect(resolveRdp(rdp('a', null, { certCheck: 'off' }), on).certCheck).toBe(false)
    const d = resolveRdp(rdp('a', null, { certCheck: 'on' }), DEFAULT_SETTINGS)
    expect(helperOptions('auto', resolvePerf(rdp('a', null), DEFAULT_SETTINGS), { display: d })).toContain('cert=1')
  })
  it('keyboard input mode: connection, else global', () => {
    expect(resolveInput(undefined, DEFAULT_SETTINGS)).toBe('keys')
    expect(resolveInput(rdp('a', null, { input: 'chars' }), DEFAULT_SETTINGS)).toBe('chars')
    expect(resolveInput(rdp('a', null), { ...DEFAULT_SETTINGS, rdpInput: 'chars' })).toBe('chars')
  })
  it('device scale steps', () => {
    expect([100, 150, 200].map(deviceScaleFor)).toEqual([100, 140, 180])
  })
})
