import { useSyncExternalStore } from 'react'
import { savePref } from './userPrefs'

/**
 * Size of the posters on the home page and in the libraries: 1 is the usual size. Chosen in "My profile", saved with
 * the account like the theme. The posters follow the CSS variable --card-scale.
 */
export const CARD_MIN = 0.7, CARD_MAX = 2
const KEY = 'ath.cardSize'
const listeners = new Set<() => void>()

function read() {
  try { const n = Number(localStorage.getItem(KEY)); return n >= CARD_MIN && n <= CARD_MAX ? n : 1 } catch { return 1 }
}
let scale = read()

export function applyCardSize(n = read()) {
  scale = n
  document.documentElement.style.setProperty('--card-scale', String(n))
  listeners.forEach(l => l())
}
export function saveCardSize(n: number) { applyCardSize(n); savePref(KEY, n) }
export const useCardSize = () => useSyncExternalStore(l => { listeners.add(l); return () => { listeners.delete(l) } }, () => scale)
/** Which picture to ask for: a big poster needs a sharper one. */
export const posterWidth = (n: number) => (n > 1.3 ? 800 : 400)
