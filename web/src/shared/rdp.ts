// RDP option resolution and input helpers shared by main and renderer. Pure functions.

import type {
  TreeNode,
  Settings,
  GfxMode,
  PerfKey,
  ModKey,
  ModTarget,
  RdpNode,
  ScrollSpeed,
  RdpResolution,
  RdpColorDepth,
  RdpSound,
  RdpInputMode
} from './model'
import { PERF_KEYS, MOD_KEYS } from './model'
import { resolveInherited } from './tree'

/** Graphics mode: connection → folders up the tree → global. */
export function resolveGfx(nodes: TreeNode[], nodeId: string, settings: Settings) {
  return resolveInherited<GfxMode>(
    nodes,
    nodeId,
    (n) => (n.kind === 'rdp' || n.kind === 'folder' ? n.gfx : undefined),
    settings.rdpGfx
  )
}

/** Performance flags: per-connection override or global value. */
export function resolvePerf(node: RdpNode, settings: Settings): Record<PerfKey, boolean> {
  const out = {} as Record<PerfKey, boolean>
  for (const k of PERF_KEYS) {
    const o = node.perf?.[k]
    out[k] = o === 'on' ? true : o === 'off' ? false : settings.rdpPerf[k]
  }
  return out
}

export function resolveMods(node: RdpNode | undefined, settings: Settings): Record<ModKey, ModTarget> {
  const out = {} as Record<ModKey, ModTarget>
  for (const k of MOD_KEYS) out[k] = node?.mods?.[k] ?? settings.rdpMods[k]
  return out
}

// ---- display: High DPI, picture scale, resolution and the rest ----

export interface RdpDisplay {
  hidpi: boolean
  /** Picture scale, % (50–200). */
  zoom: number
  resolution: RdpResolution
  colorDepth: RdpColorDepth
  clipboard: boolean
  sound: RdpSound
  nla: boolean
  /** Console (admin) session. */
  console: boolean
  /** Check the server certificate (the app decides; off = accept any). */
  certCheck: boolean
}

const onOff = (v: 'on' | 'off' | undefined, fallback: boolean) => (v === 'on' ? true : v === 'off' ? false : fallback)

/** Connection override, else the global setting. */
export function resolveRdp(node: RdpNode | undefined, settings: Settings): RdpDisplay {
  return {
    hidpi: onOff(node?.highDpi, settings.rdpHighDpi),
    zoom: Math.min(200, Math.max(50, node?.zoom ?? settings.rdpZoom)),
    resolution: node?.resolution ?? settings.rdpResolution,
    colorDepth: node?.colorDepth ?? settings.rdpColorDepth,
    clipboard: onOff(node?.clipboard, settings.rdpClipboard),
    sound: node?.sound ?? settings.rdpSound,
    nla: onOff(node?.nla, settings.rdpNla),
    console: node?.console ?? false,
    certCheck: onOff(node?.certCheck, settings.rdpCertCheck)
  }
}

/** Keyboard input mode: the connection's, else the global one. */
export function resolveInput(node: RdpNode | undefined, settings: Settings): RdpInputMode {
  return node?.input ?? settings.rdpInput ?? 'keys'
}

/** Device scale factor matching a desktop scale (MS-RDPBCGR allows 100, 140, 180). */
export function deviceScaleFor(desktopScale: number): number {
  if (desktopScale >= 180) return 180
  if (desktopScale >= 140) return 140
  return 100
}

export interface RdpGeometry {
  /** Remote desktop size in pixels. */
  w: number
  h: number
  /** Remote pixels per CSS pixel (when the size follows the window). */
  r: number
  /** Windows scale, % (100–500), and the device scale sent with it. */
  desktopScale: number
  deviceScale: number
  /** A fixed resolution, fitted into the window. */
  fixed: boolean
}

/**
 * Remote desktop size and Windows scale for a view of cssW×cssH CSS pixels.
 *
 * One remote pixel per CSS pixel normally, one per device pixel with High DPI. The picture scale
 * then works through Windows scaling (sharp): Windows scale = zoom × pixels per CSS pixel. Below
 * 100 % Windows can't go, so the desktop gets more pixels instead (and is drawn smaller).
 * Windows needs an even width; sizes are rounded up so the picture always covers the view.
 */
export function remoteGeometry(
  cssW: number,
  cssH: number,
  dpr: number,
  d: Pick<RdpDisplay, 'hidpi' | 'zoom' | 'resolution'>
): RdpGeometry {
  if (d.resolution !== 'window') {
    const [w, h] = d.resolution.split('x').map(Number) as [number, number]
    const desktopScale = Math.min(500, Math.max(100, Math.round(d.zoom)))
    return { w, h, r: 1, desktopScale, deviceScale: deviceScaleFor(desktopScale), fixed: true }
  }
  const base = d.hidpi ? dpr : 1
  const scale = Math.min(5, Math.max(1, (d.zoom / 100) * base))
  const r = (scale * 100) / d.zoom
  const w = Math.ceil(cssW * r - 0.001)
  const desktopScale = Math.round(scale * 100)
  return { w: w + (w & 1), h: Math.ceil(cssH * r - 0.001), r, desktopScale, deviceScale: deviceScaleFor(desktopScale), fixed: false }
}

/** Options string for the helper (ORK_RDP_OPTS). */
export function helperOptions(
  gfx: GfxMode,
  perf: Record<PerfKey, boolean>,
  extra?: {
    desktopScale?: number
    deviceScale?: number
    display?: Omit<RdpDisplay, 'hidpi' | 'zoom' | 'resolution'>
    /** The VPN came up just now: connect once more if the server gives no answer. */
    retry?: boolean
  }
): string {
  const parts = [`gfx=${gfx}`, ...PERF_KEYS.map((k) => `${k}=${perf[k] ? 1 : 0}`)]
  if (extra?.desktopScale && extra.desktopScale > 100) parts.push(`dsf=${extra.desktopScale}`, `devsf=${extra.deviceScale ?? 100}`)
  const d = extra?.display
  if (d) parts.push(`bpp=${d.colorDepth}`, `clip=${d.clipboard ? 1 : 0}`, `snd=${d.sound}`, `nla=${d.nla ? 1 : 0}`)
  if (d?.console) parts.push('console=1')
  if (d?.certCheck) parts.push('cert=1')
  if (extra?.retry) parts.push('retry=1')
  return parts.join(';')
}

// ---- modifiers ----

/** Which Mac modifier a KeyboardEvent.code belongs to, and on which side. */
export function macModifier(code: string): { key: ModKey; right: boolean } | null {
  switch (code) {
    case 'ShiftLeft': return { key: 'shift', right: false }
    case 'ShiftRight': return { key: 'shift', right: true }
    case 'ControlLeft': return { key: 'ctrl', right: false }
    case 'ControlRight': return { key: 'ctrl', right: true }
    case 'AltLeft': return { key: 'alt', right: false }
    case 'AltRight': return { key: 'alt', right: true }
    case 'MetaLeft': return { key: 'cmd', right: false }
    case 'MetaRight': return { key: 'cmd', right: true }
    default: return null
  }
}

/** Scancode (set 1) and extended flag for a remote modifier; null = send nothing. */
export function modifierScancode(target: ModTarget, right: boolean): { code: number; ext: boolean } | null {
  switch (target) {
    case 'shift': return { code: right ? 0x36 : 0x2a, ext: false }
    case 'ctrl': return { code: 0x1d, ext: right }
    case 'alt': return { code: 0x38, ext: right }
    case 'win': return { code: right ? 0x5c : 0x5b, ext: true }
    case 'none': return null
  }
}

// ---- wheel / trackpad ----

export const NOTCH = 120

/** Pixels of trackpad movement per wheel notch (linear, no acceleration). */
export const SCROLL_PX: Record<ScrollSpeed, number> = { slow: 60, normal: 30, fast: 15 }

/**
 * Turns browser wheel events into whole RDP wheel notches.
 * A mouse wheel gives exactly one notch per click; a trackpad's small deltas are summed
 * into notches without acceleration, keeping the remainder for the next event.
 */
export class WheelAccumulator {
  private acc = 0
  constructor(private pxPerNotch: number) {}

  setSpeed(px: number): void {
    this.pxPerNotch = px
  }

  /** delta: browser delta (positive = down/right). Returns notches (positive = down/right). */
  feed(delta: number, discreteWheel: boolean): number {
    if (discreteWheel) {
      this.acc = 0
      return delta === 0 ? 0 : Math.sign(delta)
    }
    // Direction change: start over so a reversal reacts immediately.
    if (this.acc !== 0 && Math.sign(delta) !== Math.sign(this.acc)) this.acc = 0
    this.acc += delta
    const notches = Math.trunc(this.acc / this.pxPerNotch)
    this.acc -= notches * this.pxPerNotch
    return notches
  }
}

/** Heuristic: is this wheel event from a notched mouse wheel (not a trackpad)? */
export function isDiscreteWheel(deltaMode: number, wheelDelta: number | undefined, delta: number): boolean {
  if (deltaMode === 1 || deltaMode === 2) return true // lines / pages
  return wheelDelta !== undefined && wheelDelta !== 0 && Math.abs(wheelDelta) % NOTCH === 0 && Math.abs(delta) >= 4
}
