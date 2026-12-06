import { describe, it, expect } from 'vitest'
import type { TreeNode, FolderNode, RdpNode } from './model'
import { mergeVpnList, parseStatus, parseRouteInterface, resolveVpn, companyVpns, isL2tp, fullName } from './vpn'

const NC = `Available network connection services in the current set (*=enabled):
* (Disconnected)   5D0B9A3C-1A2B-4C5D-8E9F-0123456789AB PPP --> L2TP       "Office VPN L2TP very long n" [PPP:L2TP]
* (Connected)      11111111-2222-3333-4444-555555555555 IPSec              "Corp"                      [IPSec]
* (Disconnected)   AAAAAAAA-BBBB-CCCC-DDDD-EEEEEEEEEEEE PPP --> Modem      "USB Modem"                 [PPP:PPPSerial]
* (Disconnected)   99999999-8888-7777-6666-555555555555 VPN (com.wireguard.macos) "Home WG"         [VPN:com.wireguard.macos]`

const SERVICES = `An asterisk (*) denotes that a network service is disabled.
Wi-Fi
Thunderbolt Bridge
Office VPN L2TP very long name for the company
Corp
*Home WG
USB Modem`

describe('VPN list parsing', () => {
  const list = mergeVpnList(NC, SERVICES)
  it('takes full names from networksetup and hides modems', () => {
    expect(list.map((v) => v.name)).toEqual(['Corp', 'Home WG', 'Office VPN L2TP very long name for the company'])
  })
  it('keeps ids, types and states', () => {
    const office = list.find((v) => v.name.startsWith('Office'))!
    const corp = list.find((v) => v.name === 'Corp')!
    expect(office).toMatchObject({ id: '5D0B9A3C-1A2B-4C5D-8E9F-0123456789AB', type: 'PPP:L2TP', state: 'disconnected' })
    expect(corp.state).toBe('connected')
    expect(isL2tp(office.type)).toBe(true)
    expect(isL2tp(corp.type)).toBe(false)
  })
  it('sorts A–Z, ignoring case, numbers as numbers', () => {
    const line = (id: string, name: string) => `* (Disconnected)   ${id} IPSec   "${name}"   [IPSec]`
    const nc = [
      line('00000000-0000-0000-0000-000000000001', 'office 10'),
      line('00000000-0000-0000-0000-000000000003', 'Office 2'),
      line('00000000-0000-0000-0000-000000000004', 'acme')
    ].join('\n')
    expect(mergeVpnList(nc, '').map((v) => v.name)).toEqual(['acme', 'Office 2', 'office 10'])
  })
  it('status first line', () => {
    expect(parseStatus('Connected\nExtended Status <dictionary> {')).toBe('connected')
    expect(parseStatus('Disconnected\n')).toBe('disconnected')
  })
  it('long names cut without the closing quote, and names with spaces around them', () => {
    // Lines shaped as macOS prints them (names made up).
    const nc = [
      '* (Disconnected)   A0000001-0000-4000-8000-000000000001 PPP --> L2TP       "Тест"                           [PPP:L2TP]',
      '* (Disconnected)   A0000002-0000-4000-8000-000000000002 PPP --> L2TP       "Router RX2004-1G-12S+2XS Data Center North (AB-17 [PPP:L2TP]',
      '* (Disconnected)   A0000003-0000-4000-8000-000000000003 PPP --> Phone Modem X1 "Phone Modem X1"                  [PPP:Modem]',
      '* (Disconnected)   A0000004-0000-4000-8000-000000000004 PPP --> L2TP       "РЕЗЕРВ ЦОД Альфа Бета Гамма и Дельта (AB-14 [PPP:L2TP]',
      '* (Disconnected)   A0000005-0000-4000-8000-000000000005 PPP --> L2TP       " Омега  (AB-09)"              [PPP:L2TP]',
      '* (Disconnected)   A0000006-0000-4000-8000-000000000006 PPP --> L2TP       "  Сигма (AB-03) "                 [PPP:L2TP]',
      '* (Disconnected)   A0000007-0000-4000-8000-000000000007 PPP --> L2TP       "Три сезона - Северный сервер (AB-2 [PPP:L2TP]'
    ].join('\n')
    const services = [
      'An asterisk (*) denotes that a network service is disabled.',
      'Тест',
      'Router RX2004-1G-12S+2XS Data Center North (AB-17)',
      'РЕЗЕРВ ЦОД Альфа Бета Гамма и Дельта (AB-14)',
      ' Омега  (AB-09)',
      '  Сигма (AB-03) ',
      'Три сезона - Северный сервер (AB-21)'
    ].join('\n')
    const list = mergeVpnList(nc, services)
    expect(list.map((v) => v.name).sort()).toEqual(
      [
        'Router RX2004-1G-12S+2XS Data Center North (AB-17)',
        'Тест',
        'РЕЗЕРВ ЦОД Альфа Бета Гамма и Дельта (AB-14)',
        ' Омега  (AB-09)',
        '  Сигма (AB-03) ',
        'Три сезона - Северный сервер (AB-21)'
      ].sort()
    )
    expect(list.find((v) => v.name.startsWith('Router'))!.id).toBe('A0000002-0000-4000-8000-000000000002')
  })
  it('a name cut in the middle of a letter still finds its service', () => {
    expect(fullName('Альфа Exchange и Терминал (AB-04\uFFFD', ['Альфа Exchange и Терминал (AB-04)'])).toBe(
      'Альфа Exchange и Терминал (AB-04)'
    )
  })
  it('ambiguous prefix keeps the short name', () => {
    expect(fullName('Office', ['Office A', 'Office B'])).toBe('Office')
  })
})

describe('route to a server', () => {
  it('reads the interface from `route -n get`', () => {
    const out = [
      '   route to: 10.0.0.20',
      'destination: 10.0.0.0',
      '       mask: 255.0.0.0',
      '  interface: ppp0',
      '      flags: <UP,DONE,STATIC,PRCLONING>',
      ' recvpipe  sendpipe  ssthresh  rtt,msec    rttvar  hopcount      mtu     expire',
      '       0         0         0         0         0         0      1280         0'
    ].join('\n')
    expect(parseRouteInterface(out)).toBe('ppp0')
  })

  it('no route: null', () => {
    expect(parseRouteInterface('route: writing to routing socket: not in table')).toBeNull()
    expect(parseRouteInterface('')).toBeNull()
  })
})

describe('which VPN a connection uses', () => {
  const f = (id: string, parentId: string | null, vpn?: string): FolderNode => ({ id, kind: 'folder', name: id, parentId, order: 0, vpn })
  const r = (id: string, parentId: string | null, extra: Partial<RdpNode> = {}): RdpNode => ({
    id, kind: 'rdp', name: id, parentId, order: 0, host: 'h', port: 3389, username: '', domain: '', password: null, ...extra
  })
  const nodes: TreeNode[] = [
    f('acme', null, 'Acme VPN'),
    f('dc', 'acme'),
    r('follow', 'dc'),
    r('none', 'dc', { vpnMode: 'none' }),
    r('own', 'dc', { vpnMode: 'custom', vpn: 'Other VPN' }),
    r('top', null)
  ]
  it('follows the nearest folder by default', () => expect(resolveVpn(nodes, 'follow')).toBe('Acme VPN'))
  it('can go without VPN', () => expect(resolveVpn(nodes, 'none')).toBeNull())
  it('can use its own VPN', () => expect(resolveVpn(nodes, 'own')).toBe('Other VPN'))
  it('no folder VPN — none', () => expect(resolveVpn(nodes, 'top')).toBeNull())

  it("the companies' VPNs: chosen for a folder or a connection", () => {
    const more: TreeNode[] = [...nodes, r('stale', 'dc', { vpnMode: 'folder', vpn: 'Old VPN' })]
    // A connection that follows its folder keeps no VPN of its own, even with an old value saved.
    expect([...companyVpns(more)].sort()).toEqual(['Acme VPN', 'Other VPN'])
  })
})
