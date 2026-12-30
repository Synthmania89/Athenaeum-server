import { useSyncExternalStore } from 'react'
import type { ItemCard, ItemDetail, LibraryKind } from '../api'
import { itemLabel } from '../api'
import { savePref } from '../userPrefs'

/** A small thing that several parts of the player look at. */
function store<T>(first: () => T) {
  let now = first(); const subs = new Set<() => void>(), sub = (f: () => void) => { subs.add(f); return () => { subs.delete(f) } }
  return { get: () => now, set: (v: T) => { now = v; subs.forEach(f => f()) }, use: () => useSyncExternalStore(sub, () => now), again: () => { now = first(); subs.forEach(f => f()) } }
}
const text = (k: string) => { try { return localStorage.getItem(k) } catch { return null } }
const num = (k: string, d: number) => { const v = parseFloat(text(k) ?? ''); return Number.isFinite(v) ? v : d }
const json = <T,>(k: string, d: T): T => { try { return JSON.parse(text(k) ?? '') as T } catch { return d } }

// ------------------------------------------------------------------ how one listens

export const SKIPS = [5, 10, 15, 20, 30, 45, 60]
export interface Ways { back: number; fwd: number; /** After a pause, a few seconds before where it was. */ rewind: boolean; /** Hours without a sign before asking whether somebody is still there; 0: never. */ still: number; shake: boolean }
export const ways = store<Ways>(() => ({ back: num('ath.skip.back', 30), fwd: num('ath.skip.fwd', 30), rewind: text('ath.listen.rewind') !== 'off', still: num('ath.listen.still', 0), shake: text('ath.listen.shake') === 'on' }))
export function setWays(x: Partial<Ways>) {
  ways.set({ ...ways.get(), ...x })
  if (x.back != null) savePref('ath.skip.back', String(x.back)); if (x.fwd != null) savePref('ath.skip.fwd', String(x.fwd))
  if (x.rewind != null) savePref('ath.listen.rewind', x.rewind ? 'on' : 'off'); if (x.still != null) savePref('ath.listen.still', String(x.still)); if (x.shake != null) savePref('ath.listen.shake', x.shake ? 'on' : 'off')
}
/** How far to go back after a pause: the longer it was, the more is forgotten. */
export const rewindOf = (ms: number, slept = false) => (!ways.get().rewind ? 0 : slept ? 45 : ms > 86_400_000 ? 30 : ms > 3_600_000 ? 20 : ms > 600_000 ? 10 : ms > 60_000 ? 4 : 0)

// ------------------------------------------------------------------ the speed of each book

type Rates = Record<string, number>
const rates = store<Rates>(() => json<Rates>('ath.rates', {}))
export const RATE_MIN = .5, RATE_MAX = 4
/** The speed that was chosen for this series, or null: that of everything else. */
export const rateOf = (item: ItemDetail | null) => (item ? rates.get()[item.card.seriesId] ?? null : null)
export const useRates = () => rates.use()
export function keepRate(item: ItemDetail, r: number | null) {
  const next = { ...rates.get() }; delete next[item.card.seriesId]
  // The last hundred are plenty; the oldest go first.
  const all = Object.entries(next).slice(-99); if (r != null) all.push([String(item.card.seriesId), r])
  rates.set(Object.fromEntries(all)); savePref('ath.rates', JSON.stringify(rates.get()))
}

// ------------------------------------------------------------------ what comes after

export interface Queued { id: number; series: number; title: string; by: string; cover: string | null; kind: LibraryKind; duration: number }
export const queue = store<Queued[]>(() => json<Queued[]>('ath.queue', []).filter(q => q?.id > 0).slice(0, 200))
const keepQueue = (q: Queued[]) => { queue.set(q); savePref('ath.queue', JSON.stringify(q)) }
export const queued = (card: ItemCard, x: { series: string; kind: LibraryKind; cover?: string | null; alone?: boolean }): Queued => ({ id: card.id, series: card.seriesId, title: itemLabel(card, { series: x.series, kind: x.kind, alone: x.alone, here: true }), by: x.series, cover: card.cover ?? x.cover ?? null, kind: x.kind, duration: Math.round(card.duration) })
export const enqueue = (some: Queued[], first = false) => { const old = queue.get().filter(q => !some.some(s => s.id === q.id)); keepQueue((first ? [...some, ...old] : [...old, ...some]).slice(0, 200)) }
export const dequeue = (id: number) => keepQueue(queue.get().filter(q => q.id !== id))
export const setQueue = keepQueue
export const shiftQueue = () => { const [one, ...rest] = queue.get(); if (one) keepQueue(rest); return one ?? null }

// ------------------------------------------------------------------ falling asleep

/** `until`: a time of the clock. `end`: a place in the book, the end of a chapter. */
export interface Sleep { until: number | null; end: number | null; chapters: number; minutes: number }
const AWAKE: Sleep = { until: null, end: null, chapters: 0, minutes: 0 }
export const sleep = store<Sleep>(() => AWAKE)
export const wake = () => sleep.set(AWAKE)
export const sleepIn = (minutes: number) => sleep.set({ until: Date.now() + minutes * 60_000, end: null, chapters: 0, minutes })
/** At the end of this chapter (1), or of the second or the third one from here. */
export function sleepAfter(chapters: number, item: ItemDetail, position: number) {
  const list = item.chapters, at = Math.max(0, list.findLastIndex(c => c.start <= position + .5)), last = list[Math.min(list.length - 1, at + chapters - 1)]
  sleep.set({ until: null, end: last?.end ?? item.card.duration, chapters, minutes: 0 })
}
/** A shake of the phone: a little more of the same. */
export function longer(item: ItemDetail | null) {
  const s = sleep.get()
  if (s.until != null) sleep.set({ ...s, until: Math.max(Date.now(), s.until) + Math.max(5, Math.min(20, s.minutes || 10)) * 60_000 })
  else if (s.end != null && item) { const next = item.chapters.find(c => c.start >= s.end! - 1); sleep.set({ ...s, end: next?.end ?? item.card.duration }) }
}

window.addEventListener('ath:prefs', () => { ways.again(); rates.again(); queue.again() })
