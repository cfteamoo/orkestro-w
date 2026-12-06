import { describe, it, expect } from 'vitest'
import { explainError } from './errors'

describe('friendly connection errors', () => {
  it('RDP (FreeRDP error names)', () => {
    expect(explainError('logon failure (ERRCONNECT_LOGON_FAILURE, 0x00020014)\n\nnla: …')).toBe('auth')
    expect(explainError('account locked out (ERRCONNECT_ACCOUNT_LOCKED_OUT, 0x00020022)')).toBe('locked')
    expect(explainError('password expired (ERRCONNECT_PASSWORD_EXPIRED, 0x0002000E)')).toBe('expired')
    expect(explainError('dns error (ERRCONNECT_DNS_NAME_NOT_FOUND, 0x00020005)')).toBe('dns')
    expect(explainError('connect failed (ERRCONNECT_CONNECT_FAILED, 0x00020006)')).toBe('timeout')
    expect(explainError('nego failed (ERRCONNECT_SECURITY_NEGO_CONNECT_FAILED, 0x0002000C)')).toBe('nla')
  })

  it('SSH and SFTP (ssh2 / Node.js)', () => {
    expect(explainError('All configured authentication methods failed')).toBe('auth')
    expect(explainError('connect ECONNREFUSED 10.0.0.5:22')).toBe('refused')
    expect(explainError('getaddrinfo ENOTFOUND srv.example')).toBe('dns')
    expect(explainError('connect EHOSTUNREACH 10.9.9.9:22')).toBe('unreachable')
    expect(explainError('Timed out while waiting for handshake')).toBe('timeout')
    expect(explainError('read ECONNRESET')).toBe('reset')
  })

  it('FTP replies', () => {
    expect(explainError('530 Login incorrect.')).toBe('auth')
    expect(explainError('Timeout (control socket)')).toBe('timeout')
    expect(explainError('534 Policy requires SSL.')).toBe('tls')
  })

  it('the first line decides; unknown errors stay raw', () => {
    // A log line mentioning a certificate doesn't turn a password error into a TLS one.
    expect(explainError('logon failure (ERRCONNECT_LOGON_FAILURE)\ncertificate accepted')).toBe('auth')
    expect(explainError('something new happened')).toBeNull()
    expect(explainError(undefined)).toBeNull()
  })
})
