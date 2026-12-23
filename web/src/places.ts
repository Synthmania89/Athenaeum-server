import type { Progress } from './api'
import type { ProgressBody } from './progress'

/**
 * Places in books that the server does not know yet, because it was out of reach, and the last known ones of the books kept on this device.
 * In localStorage, for one person at a time.
 */
interface Place { progress?: Progress | null; send?: ProgressBody; at?: number }
let owner = ''
let places: Record<string, Place> = {}
const key = () => `ath.places.${owner}`

export function openPlaces(user: number) {
  if (owner === String(user)) return
  owner = String(user)
  try { places = JSON.parse(localStorage.getItem(key()) ?? '{}') as Record<string, Place> } catch { places = {} }
}
const write = () => { if (owner) try { localStorage.setItem(key(), JSON.stringify(places)) } catch { /* storage off or full */ } }

export const placeOf = (itemId: number): Place | undefined => places[itemId]
export const unsent = () => Object.entries(places).filter(([, p]) => p.send).map(([id, p]) => ({ id: Number(id), send: p.send!, at: p.at ?? Date.now() }))

/** The server has it. "at" says which save was answered: a newer one stays to be sent. */
export function settled(itemId: number, progress: Progress | null, at?: number) {
  const p = places[itemId]
  if (p?.send && at != null && p.at !== at) return
  places[itemId] = { progress }
  write()
}
export function forgetPlaces(keep: Set<number>) { let changed = false; for (const [id, p] of Object.entries(places)) if (!p.send && !keep.has(Number(id))) { delete places[id]; changed = true } if (changed) write() }

/** Kept here until the server can be told. Returns the place as it is now. */
export function remember(itemId: number, body: ProgressBody, before: Progress | null | undefined): Progress {
  const old = places[itemId]
  const was = old?.progress ?? before ?? { page: 0, locator: null, position: 0, percent: 0, finished: false, updatedAt: '' }
  const at = Date.now()
  const percent = body.percent ?? was.percent
  const progress: Progress = {
    page: body.page ?? was.page, locator: body.locator ?? was.locator, pointer: body.locator ? null : was.pointer, position: body.position ?? was.position,
    percent, finished: body.finished ?? percent >= 0.985, updatedAt: new Date(at).toISOString(),
  }
  places[itemId] = { progress, send: { ...old?.send, finished: undefined, ...body }, at }
  write()
  return progress
}
