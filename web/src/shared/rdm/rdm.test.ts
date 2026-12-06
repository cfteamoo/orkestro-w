import { describe, it, expect } from 'vitest'
import type { Secret, RdpNode, SshNode, FolderNode } from '../model'
import { parseRdm } from './parse'
import { buildNodes, fileFolders, selectFolders } from './build'
import { exportRdm } from './export'
import { childrenOf } from '../tree'

// Synthetic file without real data: made-up addresses and "passwords".
const SAMPLE = `<?xml version="1.0" encoding="utf-8"?>
<RDMExport>
  <Connections>
    <Connection>
      <ConnectionType>Group</ConnectionType>
      <Group>Office\\Servers</Group>
      <ID>g1</ID>
      <Name>Servers</Name>
    </Connection>
    <Connection>
      <ConnectionType>RDPConfigured</ConnectionType>
      <Group>Office\\Servers</Group>
      <ID>c1</ID>
      <Name>DC01</Name>
      <Url>10.0.0.5:3390</Url>
      <RDP>
        <UserName>CORP\\admin</UserName>
        <SafePassword>PLAIN:secret-rdp</SafePassword>
        <OptimizeForRetinaDisplays>True</OptimizeForRetinaDisplays>
      </RDP>
    </Connection>
    <Connection>
      <ConnectionType>SSHShell</ConnectionType>
      <Group>Office</Group>
      <ID>c2</ID>
      <Name>gateway</Name>
      <Terminal>
        <Host>ssh.example.test</Host>
        <Username>root</Username>
        <SafePassword>PLAIN:secret-ssh</SafePassword>
      </Terminal>
    </Connection>
  </Connections>
  <DatabaseID>db-123</DatabaseID>
  <Version>2</Version>
</RDMExport>`

// Fake codec: plain text is marked with a PLAIN: prefix.
const decodeRdm = (s: string) => (s.startsWith('PLAIN:') ? s.slice(6) : null)
const encodeRdm = (s: string) => `PLAIN:${s}`
// Fake vault: ciphertext = plain text (to check how the password is passed through).
const encryptPlain = (s: string): Secret => ({ ct: s, iv: '', tag: '' })
const decryptVault = (sec: Secret) => sec.ct

describe('.rdm parsing', () => {
  const parsed = parseRdm(SAMPLE)

  it('finds folders, RDP and SSH', () => {
    expect(parsed.connections.map((c) => c.kind)).toEqual(['folder', 'rdp', 'ssh'])
  })

  it('splits address and port', () => {
    const rdp = parsed.connections.find((c) => c.kind === 'rdp')!
    expect(rdp.host).toBe('10.0.0.5')
    expect(rdp.port).toBe(3390)
    expect(rdp.username).toBe('CORP\\admin')
    expect(rdp.safePassword).toBe('PLAIN:secret-rdp')
  })

  it('parent path for a connection and a folder', () => {
    const folder = parsed.connections.find((c) => c.kind === 'folder')!
    expect(folder.parentPath).toEqual(['Office']) // the Servers folder itself is inside Office
    const ssh = parsed.connections.find((c) => c.kind === 'ssh')!
    expect(ssh.parentPath).toEqual(['Office'])
  })
})

describe('tree building', () => {
  it('creates folders from paths and moves passwords', () => {
    const parsed = parseRdm(SAMPLE)
    const r = buildNodes(parsed, { decodeRdm, encryptPlain })
    expect(r.folders).toBe(2) // Office + Office\Servers
    expect(r.rdp).toBe(1)
    expect(r.ssh).toBe(1)
    expect(r.passwordsImported).toBe(2)
    expect(r.passwordsFailed).toBe(0)

    const office = r.nodes.find((n) => n.kind === 'folder' && n.name === 'Office') as FolderNode
    const servers = r.nodes.find((n) => n.kind === 'folder' && n.name === 'Servers') as FolderNode
    expect(servers.parentId).toBe(office.id)
    const dc = r.nodes.find((n) => n.name === 'DC01') as RdpNode
    expect(dc.parentId).toBe(servers.id)
    expect(dc.password!.ct).toBe('secret-rdp') // decoded and "encrypted" into the vault
  })

  it('an undecodable password is counted and does not break the import', () => {
    const parsed = parseRdm(SAMPLE.replace('PLAIN:secret-rdp', 'GARBAGE'))
    const r = buildNodes(parsed, { decodeRdm, encryptPlain })
    expect(r.passwordsFailed).toBe(1)
    expect(r.passwordsImported).toBe(1)
    const dc = r.nodes.find((n) => n.name === 'DC01') as RdpNode
    expect(dc.password).toBeNull()
  })
})

describe('export back', () => {
  it('structure and passwords survive import → export → import', () => {
    const r = buildNodes(parseRdm(SAMPLE), { decodeRdm, encryptPlain })
    const xml = exportRdm(r.nodes, { decryptVault, encodeRdm, databaseId: 'db-123' })
    const again = buildNodes(parseRdm(xml), { decodeRdm, encryptPlain })

    expect([again.folders, again.rdp, again.ssh]).toEqual([2, 1, 1])
    const dc = again.nodes.find((n) => n.name === 'DC01') as RdpNode
    expect(dc.host).toBe('10.0.0.5')
    expect(dc.port).toBe(3390)
    expect(dc.username).toBe('CORP\\admin')
    expect(dc.password!.ct).toBe('secret-rdp')
    const gw = again.nodes.find((n) => n.name === 'gateway') as SshNode
    expect(gw.host).toBe('ssh.example.test')
    expect(gw.password!.ct).toBe('secret-ssh')
  })

  it('leaves FTP connections out of .rdm (RDM has its own FTP format)', () => {
    const r = buildNodes(parseRdm(SAMPLE), { decodeRdm, encryptPlain })
    const ftp = { id: 'ftp1', kind: 'ftp', name: 'Hosting', parentId: null, order: 9, host: 'ftp.test', port: 21, username: '', password: null, encryption: 'explicit' } as const
    const xml = exportRdm([...r.nodes, ftp], { decryptVault, encodeRdm, databaseId: 'db-123' })
    expect(xml).not.toContain('Hosting')
    const again = buildNodes(parseRdm(xml), { decodeRdm, encryptPlain })
    expect([again.folders, again.rdp, again.ssh, again.ftp]).toEqual([2, 1, 1, 0])
  })

  it('keeps foreign fields (OptimizeForRetinaDisplays)', () => {
    const r = buildNodes(parseRdm(SAMPLE), { decodeRdm, encryptPlain })
    const xml = exportRdm(r.nodes, { decryptVault, encodeRdm, databaseId: 'db-123' })
    expect(xml).toContain('OptimizeForRetinaDisplays')
  })
})

describe('importing again and into a folder', () => {
  it('reuses folders and updates matching connections instead of duplicating', () => {
    const first = buildNodes(parseRdm(SAMPLE), { decodeRdm, encryptPlain })
    const changed = SAMPLE.replace('PLAIN:secret-rdp', 'PLAIN:new-pass').replace('CORP\\admin', 'CORP\\boss')
    const again = buildNodes(parseRdm(changed), { decodeRdm, encryptPlain, existing: first.nodes })
    expect([again.folders, again.rdp, again.ssh, again.updated]).toEqual([0, 0, 0, 2])
    expect(again.nodes).toHaveLength(first.nodes.length)
    const dc = again.nodes.find((n) => n.name === 'DC01') as RdpNode
    expect(dc.id).toBe((first.nodes.find((n) => n.name === 'DC01') as RdpNode).id)
    expect(dc.password!.ct).toBe('new-pass')
    expect(dc.username).toBe('CORP\\boss')
  })

  it('a different address in the same folder is a new connection', () => {
    const first = buildNodes(parseRdm(SAMPLE), { decodeRdm, encryptPlain })
    const again = buildNodes(parseRdm(SAMPLE.replace('10.0.0.5:3390', '10.0.0.6')), {
      decodeRdm,
      encryptPlain,
      existing: first.nodes
    })
    expect([again.rdp, again.updated]).toEqual([1, 1])
  })

  it('imports into a chosen folder', () => {
    const target: FolderNode = { id: 'T', kind: 'folder', name: 'Clients', parentId: null, order: 0 }
    const r = buildNodes(parseRdm(SAMPLE), { decodeRdm, encryptPlain, existing: [target], targetParentId: 'T' })
    const office = r.nodes.find((n) => n.name === 'Office')!
    expect(office.parentId).toBe('T')
  })

  it('only checked folders of the file, cut at the first unchecked one', () => {
    const parsed = parseRdm(SAMPLE)
    expect(fileFolders(parsed)).toEqual([['Office'], ['Office', 'Servers']])
    const onlyServers = selectFolders(parsed, new Set(['Office\u0000Servers']))
    const r = buildNodes(onlyServers, { decodeRdm, encryptPlain })
    const servers = r.nodes.find((n) => n.name === 'Servers')!
    expect(servers.parentId).toBeNull() // Office was not checked: Servers is top level
    expect(r.nodes.map((n) => n.name).sort()).toEqual(['DC01', 'Servers'])
  })
})

describe('exporting part of the tree', () => {
  it('writes only the chosen folders, paths starting at them', () => {
    const r = buildNodes(parseRdm(SAMPLE), { decodeRdm, encryptPlain })
    const servers = r.nodes.find((n) => n.name === 'Servers')!
    const xml = exportRdm(r.nodes, { decryptVault, encodeRdm, folders: new Set([servers.id]) })
    expect(xml).toContain('<Name>DC01</Name>')
    expect(xml).not.toContain('gateway')
    expect(xml).not.toContain('<Name>Office</Name>')
    expect(xml).toContain('<Group>Servers</Group>')
    const back = buildNodes(parseRdm(xml), { decodeRdm, encryptPlain })
    expect([back.folders, back.rdp, back.ssh]).toEqual([1, 1, 0])
  })
})

