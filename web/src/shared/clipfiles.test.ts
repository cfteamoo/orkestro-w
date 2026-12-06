import { describe, expect, it } from 'vitest'
import {
  describeSet,
  fileUrlToPath,
  parseFileList,
  parseFilenamesPlist,
  parseUriList,
  toUriList,
  SpeedMeter,
  summarize
} from './clipfiles'
import { formatBytes, strings } from './i18n'

const EN = strings('en')
const RU = strings('ru')

describe('parseFileList', () => {
  it('reads helper lines and skips junk', () => {
    const list = parseFileList('1\t0\tПапка\n0\t600\tПапка/a\tb.txt\n0\t5\ttop.bin\nbad line\n\n')
    expect(list).toEqual([
      { dir: true, size: 0, path: 'Папка' },
      { dir: false, size: 600, path: 'Папка/a\tb.txt' },
      { dir: false, size: 5, path: 'top.bin' }
    ])
  })
})

describe('summarize / describeSet', () => {
  it('counts files and top-level items', () => {
    const s = summarize(parseFileList('1\t0\tA\n0\t10\tA/x\n0\t20\tA/y\n0\t5\tb.txt\n'))
    expect(s).toEqual({ files: 3, bytes: 35, roots: ['A', 'b.txt'] })
    expect(describeSet(s, RU)).toBe('3 файла')
    expect(describeSet(s, EN)).toBe('3 files')
    expect(describeSet({ files: 1, roots: ['report.pdf'] }, EN)).toBe('report.pdf')
  })

  it('Russian plurals', () => {
    expect([1, 2, 5, 11, 21, 22, 25, 112].map((n) => RU.plural(n, 'файл', 'файла', 'файлов'))).toEqual([
      'файл',
      'файла',
      'файлов',
      'файлов',
      'файл',
      'файла',
      'файлов',
      'файлов'
    ])
  })
})

describe('formatBytes', () => {
  it('uses short units', () => {
    expect(formatBytes(512, RU)).toBe('512 Б')
    expect(formatBytes(1536, RU)).toBe('1,5 КБ')
    expect(formatBytes(25 * 1024 * 1024, RU)).toBe('25 МБ')
    expect(formatBytes(3 * 1024 ** 3, RU)).toBe('3,0 ГБ')
    expect(formatBytes(1536, EN)).toBe('1.5 KB')
  })
})

describe('NSFilenamesPboardType plist', () => {
  it('reads a Finder plist and ignores non-path strings', () => {
    const xml =
      '<?xml version="1.0"?><plist version="1.0"><array><string>/Users/x/a.txt</string>' +
      '<string>/Users/x/R&amp;D &lt;2026&gt;</string></array></plist>'
    expect(parseFilenamesPlist(xml)).toEqual(['/Users/x/a.txt', '/Users/x/R&D <2026>'])
    expect(parseFilenamesPlist('')).toEqual([])
    expect(parseFilenamesPlist('<plist><string>hello</string></plist>')).toEqual([])
  })
})

describe('text/uri-list', () => {
  it('round-trips paths with spaces, Cyrillic and URL characters', () => {
    const paths = ['/Users/me/Отчёт & итоги #2 (100%).pdf', '/tmp/a b?c;d', '/Volumes/Data/Папка']
    const list = toUriList(paths)
    expect(list.split('\r\n')).toHaveLength(3)
    expect(list.startsWith('file:///Users/me/')).toBe(true)
    expect(parseUriList(list)).toEqual(paths)
  })

  it('reads lists written by others: raw UTF-8, comments, LF line ends, non-file URLs', () => {
    const text = '# comment\nfile:///Users/me/Документы/a%20b.txt\nhttps://example.com/x\nfile:///Users/me/Folder/\n'
    expect(parseUriList(text)).toEqual(['/Users/me/Документы/a b.txt', '/Users/me/Folder'])
    expect(parseUriList('')).toEqual([])
  })
})

describe('fileUrlToPath', () => {
  it('decodes file URLs', () => {
    expect(fileUrlToPath('file:///Users/me/a%20b.txt')).toBe('/Users/me/a b.txt')
    expect(fileUrlToPath('file:///Users/me/Folder/')).toBe('/Users/me/Folder')
    expect(fileUrlToPath('https://x')).toBeNull()
  })
})

describe('SpeedMeter', () => {
  it('measures over a sliding window', () => {
    const m = new SpeedMeter(3000)
    expect(m.bytesPerSecond).toBe(0)
    m.add(0, 0)
    m.add(1000, 1_000_000)
    expect(m.bytesPerSecond).toBe(1_000_000)
    m.add(5000, 2_000_000)
    // The first sample fell out of the window: (2M − 1M) / 4 s.
    expect(m.bytesPerSecond).toBe(250_000)
  })
})
