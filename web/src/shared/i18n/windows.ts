// Orkestro for Windows: the strings that speak of the Mac (⌘ shortcuts, Finder, .dmg…) say it the
// Windows way. Only those keys; everything else is the same dictionary.

import type { Strings } from '.'

type DeepPartial<T> = { [K in keyof T]?: T[K] extends (...a: never[]) => unknown ? T[K] : T[K] extends object ? DeepPartial<T[K]> : T[K] }

export const winEn: DeepPartial<Strings> = {
  tree: { empty: ['Nothing here yet.', 'Ctrl+Shift+N — new RDP connection.'] },
  home: { noConnections: 'No connections yet. Ctrl+Shift+N — create one.' },
  settings: {
    // AutoFill, Dictation and Emoji are items of the macOS Edit menu: nothing to say on Windows.
    languageHint: '',
    files: { editorSystem: 'The default app for the file type' },
    notify: {
      autoDownloadHint: 'Files copied on the server up to this size come to this computer without asking; larger sets wait for Download.',
      downloadDoneHint: 'A Windows notification while Orkestro is in the background.',
      dock: 'Progress on the taskbar button',
      dockHint: 'A bar on Orkestro’s taskbar button while files are copied.'
    },
    fontSizeHint: 'Also Ctrl+= and Ctrl+− in a terminal tab.',
    rdpInputHint: 'By characters, text is typed in this computer’s layout whatever layout the server has. Shortcuts with Ctrl, Alt or Win are always sent as keys.',
    rdpInputs: { keys: 'By keys', chars: 'By characters (this computer’s layout)' },
    sounds: { local: 'Play on this computer', remote: 'Leave on the server', off: 'Off' },
    masterHint:
      'Passwords in the file are always encrypted. Without a master password the key is kept on this computer; with it, the file can be opened on another computer (Mac or Windows) if you know the password.',
    masterOffConfirm: 'Turn off the master password? The file will open without a password on this computer.',
    showInFinder: 'Show in Explorer',
    retinaHint:
      'High DPI: the server gets the full resolution of a high-resolution screen — thin, sharp text. More network traffic (4× the pixels). The size of things follows Picture scale.',
    vpnSwitchOthersHint: 'Before a company’s VPN comes up. Off: Orkestro only connects the VPN it needs; Windows may still keep the other one.',
    updatesHint: 'New versions are published on GitHub Releases (cfteamoo/orkestro-w). To install: download the installer and run it.'
  },
  vault: {
    noKey:
      'the encryption key for this file was not found. If the file was moved from another computer, turn on the master password there and move the file again.',
    backupOtherKey:
      'this backup was encrypted with another key: it was made on another computer, or this computer’s key was lost (in versions before 0.12 it was replaced when the connections file was deleted). It cannot be opened on this computer. The current connections were not changed.'
  },
  backup: { otherKey: 'another encryption key — cannot be opened on this computer' },
  conn: { noVpns: 'No VPN in Windows Settings (Network & internet → VPN)' },
  vpn: { notFound: (name: string) => `VPN “${name}” was not found in Windows Settings` },
  files: { pasteInFinder: 'Files are on the clipboard — paste them in Explorer (Ctrl+V)' },
  fileTab: { show: 'Show in Explorer' }
}

export const winRu: DeepPartial<Strings> = {
  tree: { empty: ['Пока пусто.', 'Ctrl+Shift+N — новое RDP-подключение.'] },
  home: { noConnections: 'Подключений пока нет. Ctrl+Shift+N — создать.' },
  settings: {
    languageHint: '',
    files: { editorSystem: 'Программа по умолчанию для типа файла' },
    notify: {
      autoDownloadHint: 'Файлы, скопированные на сервере, до этого размера попадают на компьютер без вопроса; наборы побольше ждут «Скачать».',
      downloadDoneHint: 'Уведомление Windows, когда Orkestro в фоне.',
      dock: 'Прогресс на кнопке в панели задач',
      dockHint: 'Полоска на кнопке Orkestro в панели задач, пока копируются файлы.'
    },
    fontSizeHint: 'Ещё Ctrl+= и Ctrl+− во вкладке терминала.',
    rdpInputHint: 'По символам текст печатается в раскладке этого компьютера, какая бы раскладка ни была на сервере. Сочетания с Ctrl, Alt или Win всегда передаются клавишами.',
    rdpInputs: { keys: 'По клавишам', chars: 'По символам (раскладка этого компьютера)' },
    sounds: { local: 'Воспроизводить на этом компьютере', remote: 'Оставлять на сервере', off: 'Выключен' },
    masterHint:
      'Пароли в файле зашифрованы всегда. Без мастер-пароля ключ хранится на этом компьютере; с ним — файл можно открыть на другом компьютере (Mac или Windows), зная пароль.',
    masterOffConfirm: 'Выключить мастер-пароль? Файл будет открываться без пароля на этом компьютере.',
    showInFinder: 'Показать в Проводнике',
    retinaHint:
      'High DPI: сервер получает полное разрешение экрана высокой чёткости — текст тонкий и резкий. Нагрузка на сеть выше (пикселей в 4 раза больше). Размер элементов задаёт «Масштаб картинки».',
    vpnSwitchOthersHint: 'Перед подключением VPN компании. Выключено: Orkestro только подключает нужный VPN, а старый Windows может оставить подключённым.',
    updatesHint: 'Новые версии публикуются в GitHub Releases (cfteamoo/orkestro-w). Установка — скачать установщик и запустить.'
  },
  vault: {
    noKey:
      'не найден ключ шифрования для этого файла. Если файл перенесён с другого компьютера, включите там мастер-пароль и перенесите файл снова.',
    backupOtherKey:
      'этот бэкап зашифрован другим ключом: он сделан на другом компьютере, или ключ этого компьютера потерян (до версии 0.12 он заменялся, когда удаляли файл подключений). На этом компьютере его не открыть. Текущие подключения не изменены.'
  },
  backup: { otherKey: 'другой ключ шифрования — на этом компьютере не открыть' },
  conn: { noVpns: 'В параметрах Windows нет VPN (Сеть и Интернет → VPN)' },
  vpn: { notFound: (name: string) => `VPN «${name}» не найден в параметрах Windows` },
  files: { pasteInFinder: 'Файлы в буфере обмена — вставьте в Проводнике (Ctrl+V)' },
  fileTab: { show: 'Показать в Проводнике' }
}

/** `base` with `over` laid on top (arrays and functions are replaced whole). */
export function overlay<T>(base: T, over: DeepPartial<T>): T {
  const out = { ...base } as Record<string, unknown>
  for (const [k, v] of Object.entries(over as Record<string, unknown>)) {
    const b = (base as Record<string, unknown>)[k]
    out[k] = v && typeof v === 'object' && !Array.isArray(v) && b && typeof b === 'object' ? overlay(b, v as never) : v
  }
  return out as T
}
