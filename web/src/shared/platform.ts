// Which system the app runs on: macOS (Orkestro) or Windows (Orkestro for Windows). Works in the
// main process (process.platform) and in the sandboxed renderer (the user agent).

export function isWindows(): boolean {
  if (typeof process !== 'undefined' && typeof process.platform === 'string') return process.platform === 'win32'
  return typeof navigator !== 'undefined' && /Windows/i.test(navigator.userAgent)
}
