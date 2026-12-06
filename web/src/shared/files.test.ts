import { describe, it, expect } from 'vitest'
import {
  sortEntries,
  visibleEntries,
  joinPath,
  parentPath,
  baseName,
  crumbs,
  validName,
  modeString,
  permsToOctal,
  parseOctal,
  ownerFromLongname,
  freeName,
  type RemoteEntry
} from './files'

const e = (
  name: string,
  type: RemoteEntry['type'],
  size = 0,
  mtime: number | null = 0,
  extra: Partial<RemoteEntry> = {}
): RemoteEntry => ({
  name,
  type,
  size,
  mtime,
  ...extra
})

describe('sorting remote entries', () => {
  const list = [
    e('b.txt', 'file', 30, 3),
    e('config', 'dir'),
    e('A.txt', 'file', 10, 9),
    e('file10', 'file', 1),
    e('file2', 'file', 2),
    e('www', 'link', 0, 0, { linkTo: 'dir' })
  ]

  it('folders (and links to folders) first, then names A–Z, natural numbers, any case', () => {
    expect(sortEntries(list, 'name', false).map((x) => x.name)).toEqual(['config', 'www', 'A.txt', 'b.txt', 'file2', 'file10'])
  })
  it('descending keeps folders first', () => {
    expect(sortEntries(list, 'name', true).map((x) => x.name)).toEqual(['www', 'config', 'file10', 'file2', 'b.txt', 'A.txt'])
  })
  it('by size and by date', () => {
    expect(
      sortEntries(list, 'size', false)
        .map((x) => x.name)
        .slice(2)
    ).toEqual(['file10', 'file2', 'A.txt', 'b.txt'])
    expect(
      sortEntries(list, 'mtime', true)
        .map((x) => x.name)
        .slice(2, 4)
    ).toEqual(['A.txt', 'b.txt'])
  })
  it('hides dot files unless asked', () => {
    const l = [e('.env', 'file'), e('a', 'file')]
    expect(visibleEntries(l, false).map((x) => x.name)).toEqual(['a'])
    expect(visibleEntries(l, true)).toHaveLength(2)
  })
})

describe('remote paths', () => {
  it('join, parent, base name', () => {
    expect(joinPath('/', 'var')).toBe('/var')
    expect(joinPath('/var/www/', 'shop')).toBe('/var/www/shop')
    expect(parentPath('/var/www/shop')).toBe('/var/www')
    expect(parentPath('/var')).toBe('/')
    expect(parentPath('/')).toBe('/')
    expect(baseName('/var/www/shop')).toBe('shop')
    expect(baseName('/')).toBe('/')
  })
  it('breadcrumbs', () => {
    expect(crumbs('/var/www')).toEqual([
      { name: '/', path: '/' },
      { name: 'var', path: '/var' },
      { name: 'www', path: '/var/www' }
    ])
  })
  it('valid names', () => {
    expect(validName('new folder')).toBe(true)
    expect(validName('a/b')).toBe(false)
    expect(validName('..')).toBe(false)
    expect(validName('  ')).toBe(false)
  })
  it('free names for downloads', () => {
    const taken = new Set(['a.txt', 'a (2).txt', 'dir'])
    expect(freeName('a.txt', (n) => taken.has(n))).toBe('a (3).txt')
    expect(freeName('dir', (n) => taken.has(n))).toBe('dir (2)')
    expect(freeName('b.txt', (n) => taken.has(n))).toBe('b.txt')
  })
})

describe('permissions', () => {
  it('mode to ls-style string', () => {
    expect(modeString(0o040755)).toBe('drwxr-xr-x')
    expect(modeString(0o100640)).toBe('-rw-r-----')
    expect(modeString(0o120777)).toBe('lrwxrwxrwx')
    expect(modeString(0o104755)).toBe('-rwsr-xr-x')
    expect(modeString(0o041777)).toBe('drwxrwxrwt')
  })
  it('string to octal and back', () => {
    expect(permsToOctal('drwxr-xr-x')).toBe('755')
    expect(permsToOctal('-rw-r-----')).toBe('640')
    expect(parseOctal('644')).toBe(0o644)
    expect(parseOctal('0755')).toBe(0o755)
    expect(parseOctal('9')).toBeNull()
  })
  it('owner from an SFTP long name', () => {
    expect(ownerFromLongname('-rw-r--r--    1 root     wheel        4100 Nov  3 08:55 nginx.conf')).toBe('root')
  })
})
