import { useSyncExternalStore } from 'react'
import { savePref } from './userPrefs'

/**
 * How much fits on a page: the size of the covers (1 is the usual one), the density of the pages, and what is written under the covers. Chosen with the
 * "Affichage" button at the top, saved with the account. A phone may be denser than a computer: the density has one answer for each.
 * The covers follow the CSS variable --card-scale, and the pages the attributes of <html>: data-density, data-captions.
 */
export const CARD_MIN = 0.7, CARD_MAX = 2
export type Density = 'airy' | 'compact'
export type Captions = 'full' | 'title' | 'none'
const KEY = 'ath.cardSize', DENSE = .74
const small = window.matchMedia('(max-width: 639px)')
const densityKey = () => (small.matches ? 'ath.density.phone' : 'ath.density')
const listeners = new Set<() => void>()
const get = (k: string) => { try { return localStorage.getItem(k) } catch { return null } }

interface Look { size: number; density: Density; captions: Captions; scale: number }
function read(): Look {
  const n = Number(get(KEY)), size = n >= CARD_MIN && n <= CARD_MAX ? n : 1
  const density: Density = get(densityKey()) === 'compact' ? 'compact' : 'airy', c = get('ath.captions')
  return { size, density, captions: c === 'title' || c === 'none' ? c : 'full', scale: density === 'compact' ? size * DENSE : size }
}
let look = read()

function apply(next: Look) {
  look = next
  const el = document.documentElement
  el.style.setProperty('--card-scale', String(Math.round(next.scale * 1000) / 1000))
  el.dataset.density = next.density
  el.dataset.captions = next.captions
  listeners.forEach(l => l())
}
export const applyCardSize = () => apply(read())
/** While the slider moves: seen, and not saved yet. */
export const tryCardSize = (size: number) => apply({ ...look, size, scale: look.density === 'compact' ? size * DENSE : size })
export function saveCardSize(n: number) { savePref(KEY, n); apply(read()) }
export function saveDensity(d: Density) { savePref(densityKey(), d); apply(read()) }
export function saveCaptions(c: Captions) { savePref('ath.captions', c); apply(read()) }
small.addEventListener('change', applyCardSize)

const listen = (l: () => void) => { listeners.add(l); return () => { listeners.delete(l) } }
export const useLook = () => useSyncExternalStore(listen, () => look)
/** What the covers are drawn at: the size that was chosen, a little less on dense pages. */
export const useCardSize = () => useLook().scale
/** Which picture to ask for: a big poster needs a sharper one. */
export const posterWidth = (n: number) => (n > 1.3 ? 800 : 400)
