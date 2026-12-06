import { describe, expect, it } from 'vitest'
import { DEFAULT_SETTINGS } from './model'

describe('defaults chosen by the owner (1.30 / Windows 0.10)', () => {
  it('FTP/SFTP: ask when a name is taken, hidden files shown, 4 transfers at a time', () => {
    expect(DEFAULT_SETTINGS.filesConflict).toBe('ask')
    expect(DEFAULT_SETTINGS.filesShowHidden).toBe(true)
    expect(DEFAULT_SETTINGS.filesParallel).toBe(4)
  })
  it('VPN: switching does not ask first', () => {
    expect(DEFAULT_SETTINGS.vpnAskSwitch).toBe(false)
  })
})
