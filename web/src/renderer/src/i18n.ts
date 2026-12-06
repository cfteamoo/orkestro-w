// UI strings in the language chosen in Settings → General.

import { strings, type Strings } from '@shared/i18n'
import { useStore } from './store'

/** Strings for components; re-renders when the language changes. */
export function useT(): Strings {
  return strings(useStore((s) => s.settings.language))
}

/** Strings outside components (store actions, event handlers). */
export function tr(): Strings {
  return strings(useStore.getState().settings.language)
}
