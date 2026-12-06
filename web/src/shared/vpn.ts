// VPN helpers shared by main and renderer: parsing macOS tool output and picking the VPN
// a connection needs. Pure functions (the commands themselves run in src/main/vpn.ts).

import type { TreeNode } from './model'
import { ancestry } from './tree'

export type VpnState = 'connected' | 'connecting' | 'disconnected' | 'disconnecting' | 'invalid' | 'unknown'

export interface VpnService {
  /** Service ID (UUID) — what scutil commands use. */
  id: string
  /** Full name as shown in System Settings (from networksetup; scutil truncates long names). */
  name: string
  /** scutil type, e.g. "PPP:L2TP", "IPSec", "VPN:com.wireguard.macos". */
  type: string
  state: VpnState
}

function toState(s: string): VpnState {
  const v = s.trim().toLowerCase()
  if (v === 'connected') return 'connected'
  if (v === 'connecting') return 'connecting'
  if (v === 'disconnected') return 'disconnected'
  if (v === 'disconnecting') return 'disconnecting'
  if (v === 'invalid') return 'invalid'
  return 'unknown'
}

/**
 * `scutil --nc list` lines look like:
 *   * (Disconnected)   5D0B9A3C-1A2B-4C5D-8E9F-0123456789AB PPP --> L2TP   "Office VPN"   [PPP:L2TP]
 * A long name is cut, closing quote and all:
 *   * (Disconnected)   728C10F6-… PPP --> L2TP   "Router RX2004-1G-12S+2XS Data Center North (AB-17 [PPP:L2TP]
 * Names may start or end with spaces ("  Сигма (AB-03) "): kept as they are, they are the real names.
 * Modems (PPP over serial) are hidden.
 */
export type NcEntry = Omit<VpnService, 'name'> & { shortName: string }

export function parseNcList(out: string): NcEntry[] {
  const res: NcEntry[] = []
  for (const line of out.split('\n')) {
    const m = line.match(/\(([^)]+)\)\s+([0-9A-F-]{36})\s+.*?\s"(.*?)"?\s*\[([^\]]+)\]\s*$/i)
    if (!m) continue
    const [, state, id, shortName, type] = m
    if (/modem|serial/i.test(type!)) continue
    res.push({ id: id!, shortName: shortName!, type: type!, state: toState(state!) })
  }
  return res
}

/**
 * `networksetup -listallnetworkservices`: first line is a legend; '*' marks disabled services.
 * Spaces around a name are part of it (only the line break is dropped).
 */
export function parseServices(out: string): string[] {
  return out
    .split('\n')
    .slice(1)
    .map((l) => l.replace(/\r$/, '').replace(/^\*/, ''))
    .filter((l) => l.trim().length > 0)
}

/** Full service name for a (possibly truncated) scutil name. */
export function fullName(shortName: string, services: string[]): string {
  if (services.includes(shortName)) return shortName
  // Cut names may end with "…" or with half a letter (scutil cuts bytes, not letters).
  const base = shortName.replace(/(\.\.\.|…)$/, '').replace(/\uFFFD+$/, '')
  let matches = services.filter((s) => s.startsWith(base))
  if (matches.length === 0) matches = services.filter((s) => s.trim() === shortName.trim())
  return matches.length === 1 ? matches[0]! : shortName
}

// Same rules as the tree's A–Z order.
const byName = new Intl.Collator(undefined, { numeric: true, sensitivity: 'base' })

/** VPN services sorted A–Z (case-insensitive, numbers as numbers: "Office 2" before "Office 10"). */
export function mergeVpnList(ncOut: string, servicesOut: string): VpnService[] {
  const services = parseServices(servicesOut)
  return parseNcList(ncOut)
    .map((e) => ({ id: e.id, type: e.type, state: e.state, name: fullName(e.shortName, services) }))
    .sort((a, b) => byName.compare(a.name, b.name))
}

export function isL2tp(type: string): boolean {
  return /l2tp/i.test(type)
}

/** First line of `scutil --nc status <id>`. */
export function parseStatus(out: string): VpnState {
  return toState(out.split('\n')[0] ?? '')
}

/** The network interface in `route -n get <host>` output ("interface: ppp0"); null if none. */
export function parseRouteInterface(out: string): string | null {
  return out.match(/^\s*interface:\s*(\S+)\s*$/m)?.[1] ?? null
}

/** Progress shown in a connecting tab: the VPN, then the server (retry = its second try). */
export interface VpnStep {
  name: string
  done: boolean
  /** The server did not answer right after the VPN came up: trying once more. */
  retry?: boolean
}

/**
 * The VPN a connection needs: its own service, none, or (default) the nearest folder above
 * it that has one.
 */
export function resolveVpn(nodes: TreeNode[], nodeId: string): string | null {
  const chain = ancestry(nodes, nodeId)
  const node = chain[chain.length - 1]
  if (!node || node.kind === 'folder') return null
  if (node.vpnMode === 'none') return null
  if (node.vpnMode === 'custom') return node.vpn || null
  for (let i = chain.length - 2; i >= 0; i--) {
    const f = chain[i]!
    if (f.kind === 'folder' && f.vpn) return f.vpn
  }
  return null
}

/**
 * The companies' VPNs: every VPN chosen for a folder or a connection. Opening a server of one
 * company takes another company's VPN down; a VPN chosen nowhere (a personal one) stays.
 */
export function companyVpns(nodes: TreeNode[]): Set<string> {
  const names = new Set<string>()
  for (const n of nodes) {
    const vpn = n.kind === 'folder' ? n.vpn : n.vpnMode === 'custom' ? n.vpn : undefined
    if (vpn) names.add(vpn)
  }
  return names
}
