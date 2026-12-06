import type { OrkestroApi } from '@shared/ipc'

declare global {
  interface Window {
    orkestro: OrkestroApi
  }
}

export {}
