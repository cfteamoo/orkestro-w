// Friendly explanations for connection errors (RDP, SSH, SFTP, FTP).
//
// The raw text (FreeRDP error names, Node.js error codes, FTP replies) stays available under
// "Details"; the user first sees one plain line. Rules are checked in order: the more specific
// ones first (a locked account is also an authentication failure).

export type ErrorKey =
  | 'locked'
  | 'expired'
  | 'disabled'
  | 'noRight'
  | 'auth'
  | 'dns'
  | 'refused'
  | 'unreachable'
  | 'timeout'
  | 'reset'
  | 'nla'
  | 'tls'
  | 'license'
  | 'otherSession'

const RULES: [RegExp, ErrorKey][] = [
  [/ACCOUNT_LOCKED_OUT|account (is )?locked/i, 'locked'],
  [/PASSWORD_EXPIRED|PASSWORD_MUST_CHANGE|PASSWORD_CERTAINLY_EXPIRED|password (has )?expired/i, 'expired'],
  [/ACCOUNT_DISABLED|ACCOUNT_EXPIRED/i, 'disabled'],
  [/ACCOUNT_RESTRICTION|LOGON_TYPE_NOT_GRANTED|INSUFFICIENT_PRIVILEGES/i, 'noRight'],
  [
    /LOGON_FAILURE|WRONG_PASSWORD|AUTHENTICATION_FAILED|NO_OR_MISSING_CREDENTIALS|All configured authentication methods failed|^530\b|\b530 |Login incorrect|Login authentication failed/im,
    'auth'
  ],
  [/DNS_NAME_NOT_FOUND|ENOTFOUND|EAI_AGAIN|EAI_NONAME|getaddrinfo/i, 'dns'],
  [/ECONNREFUSED/i, 'refused'],
  [/EHOSTUNREACH|ENETUNREACH|EHOSTDOWN|ENETDOWN/i, 'unreachable'],
  [
    /ETIMEDOUT|Timed out while waiting for handshake|Timeout \(control socket\)|ERRCONNECT_CONNECT_FAILED|CONNECT_TRANSPORT_FAILED/i,
    'timeout'
  ],
  [/ECONNRESET|EPIPE|socket hang up/i, 'reset'],
  [/HYBRID_REQUIRED_BY_SERVER|SECURITY_NEGO_CONNECT_FAILED|SSL_REQUIRED_BY_SERVER|SSL_NOT_ALLOWED_BY_SERVER/i, 'nla'],
  [/TLS_CONNECT_FAILED|certificate|SSL routines|wrong version number|\b534\b/i, 'tls'],
  [/ERRINFO_LICENSE|LICENSING_FAILED/i, 'license'],
  [/DISCONNECTED_BY_OTHERCONNECTION|DISCONNECTED_BY_OTHER_CONNECTION/i, 'otherSession']
]

/** The plain explanation for a raw error text, or null when it isn't recognized. */
export function explainError(raw: string | undefined | null): ErrorKey | null {
  if (!raw) return null
  // The first line is the error itself; the rest may be a log with unrelated words.
  const first = raw.split('\n', 1)[0] ?? ''
  for (const text of [first, raw]) {
    for (const [re, key] of RULES) if (re.test(text)) return key
  }
  return null
}
