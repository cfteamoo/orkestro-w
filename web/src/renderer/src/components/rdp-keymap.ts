// KeyboardEvent.code → PC scancode (set 1) for RDP. ext = key with the 0xE0 prefix.

export const KBD_FLAGS_RELEASE = 0x8000
export const KBD_FLAGS_EXTENDED = 0x0100

export const PTR_MOVE = 0x0800
export const PTR_DOWN = 0x8000
export const PTR_BUTTON1 = 0x1000 // left
export const PTR_BUTTON2 = 0x2000 // right
export const PTR_BUTTON3 = 0x4000 // middle
// Extended mouse buttons (back / forward).
export const PTR_XFLAGS_DOWN = 0x8000
export const PTR_XFLAGS_BUTTON1 = 0x0001 // back
export const PTR_XFLAGS_BUTTON2 = 0x0002 // forward

interface Scan {
  code: number
  ext?: boolean
}

export const SCANCODES: Record<string, Scan> = {
  Escape: { code: 0x01 },
  Digit1: { code: 0x02 }, Digit2: { code: 0x03 }, Digit3: { code: 0x04 }, Digit4: { code: 0x05 },
  Digit5: { code: 0x06 }, Digit6: { code: 0x07 }, Digit7: { code: 0x08 }, Digit8: { code: 0x09 },
  Digit9: { code: 0x0a }, Digit0: { code: 0x0b },
  Minus: { code: 0x0c }, Equal: { code: 0x0d }, Backspace: { code: 0x0e }, Tab: { code: 0x0f },
  KeyQ: { code: 0x10 }, KeyW: { code: 0x11 }, KeyE: { code: 0x12 }, KeyR: { code: 0x13 },
  KeyT: { code: 0x14 }, KeyY: { code: 0x15 }, KeyU: { code: 0x16 }, KeyI: { code: 0x17 },
  KeyO: { code: 0x18 }, KeyP: { code: 0x19 }, BracketLeft: { code: 0x1a }, BracketRight: { code: 0x1b },
  Enter: { code: 0x1c }, ControlLeft: { code: 0x1d },
  KeyA: { code: 0x1e }, KeyS: { code: 0x1f }, KeyD: { code: 0x20 }, KeyF: { code: 0x21 },
  KeyG: { code: 0x22 }, KeyH: { code: 0x23 }, KeyJ: { code: 0x24 }, KeyK: { code: 0x25 }, KeyL: { code: 0x26 },
  Semicolon: { code: 0x27 }, Quote: { code: 0x28 }, Backquote: { code: 0x29 }, ShiftLeft: { code: 0x2a },
  Backslash: { code: 0x2b },
  KeyZ: { code: 0x2c }, KeyX: { code: 0x2d }, KeyC: { code: 0x2e }, KeyV: { code: 0x2f },
  KeyB: { code: 0x30 }, KeyN: { code: 0x31 }, KeyM: { code: 0x32 },
  Comma: { code: 0x33 }, Period: { code: 0x34 }, Slash: { code: 0x35 }, ShiftRight: { code: 0x36 },
  NumpadMultiply: { code: 0x37 }, AltLeft: { code: 0x38 }, Space: { code: 0x39 }, CapsLock: { code: 0x3a },
  F1: { code: 0x3b }, F2: { code: 0x3c }, F3: { code: 0x3d }, F4: { code: 0x3e }, F5: { code: 0x3f },
  F6: { code: 0x40 }, F7: { code: 0x41 }, F8: { code: 0x42 }, F9: { code: 0x43 }, F10: { code: 0x44 },
  NumLock: { code: 0x45 }, ScrollLock: { code: 0x46 },
  Numpad7: { code: 0x47 }, Numpad8: { code: 0x48 }, Numpad9: { code: 0x49 }, NumpadSubtract: { code: 0x4a },
  Numpad4: { code: 0x4b }, Numpad5: { code: 0x4c }, Numpad6: { code: 0x4d }, NumpadAdd: { code: 0x4e },
  Numpad1: { code: 0x4f }, Numpad2: { code: 0x50 }, Numpad3: { code: 0x51 }, Numpad0: { code: 0x52 },
  NumpadDecimal: { code: 0x53 }, F11: { code: 0x57 }, F12: { code: 0x58 },
  // The key between left Shift and Z on ISO keyboards (European and Russian MacBooks).
  // Chromium already reports it as IntlBackslash and the key left of 1 as Backquote.
  IntlBackslash: { code: 0x56 },
  NumpadEqual: { code: 0x59 },
  F13: { code: 0x64 }, F14: { code: 0x65 }, F15: { code: 0x66 }, F16: { code: 0x67 },
  F17: { code: 0x68 }, F18: { code: 0x69 }, F19: { code: 0x6a },
  IntlRo: { code: 0x73 }, IntlYen: { code: 0x7d },
  // Extended (0xE0)
  Insert: { code: 0x52, ext: true }, Delete: { code: 0x53, ext: true },
  Home: { code: 0x47, ext: true }, End: { code: 0x4f, ext: true },
  PageUp: { code: 0x49, ext: true }, PageDown: { code: 0x51, ext: true },
  ArrowUp: { code: 0x48, ext: true }, ArrowDown: { code: 0x50, ext: true },
  ArrowLeft: { code: 0x4b, ext: true }, ArrowRight: { code: 0x4d, ext: true },
  NumpadEnter: { code: 0x1c, ext: true }, NumpadDivide: { code: 0x35, ext: true },
  ControlRight: { code: 0x1d, ext: true }, AltRight: { code: 0x38, ext: true },
  MetaLeft: { code: 0x5b, ext: true }, MetaRight: { code: 0x5c, ext: true },
  ContextMenu: { code: 0x5d, ext: true },
  PrintScreen: { code: 0x37, ext: true }
}

export function scanFor(code: string): Scan | undefined {
  return SCANCODES[code]
}
