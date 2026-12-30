import type { QueryClient } from '@tanstack/react-query'
import { useQueryClient } from '@tanstack/react-query'
import { useEffect, useRef } from 'react'
import { api, type ItemDetail, type Progress } from './api'
import { keep, keptOf, lost, offlineState } from './offline'
import { forgetPlaces, openPlaces, placeOf, remember, settled, unsent } from './places'

export interface ProgressBody { page?: number; locator?: string; pointer?: string; position?: number; percent?: number; finished?: boolean }

/** Saves on their way to the server, by item: opening a book waits for them. */
const inflight = new Map<number, Promise<unknown>>()
const order = new Map<number, number>()

/**
 * Save a reading or listening position. "keepalive" lets the request finish when the tab closes.
 * The answer goes into the item's cached copy, so no page can open the book from an older position.
 */
export function saveProgress(qc: QueryClient, itemId: number, body: ProgressBody): Promise<void> {
  const n = (order.get(itemId) ?? 0) + 1
  order.set(itemId, n)
  const show = (progress: Progress) => qc.setQueryData<ItemDetail>(['item', itemId], old => (old ? { ...old, card: { ...old.card, progress } } : old))
  const run = fetch(`api/items/${itemId}/progress`, {
    method: 'PUT', keepalive: true, credentials: 'same-origin', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(body),
  }).then(async res => {
    if (res.status === 401) window.dispatchEvent(new Event('ath:unauthorized'))
    if (res.headers.has('x-offline')) throw new Error('offline')
    if (!res.ok || order.get(itemId) !== n) return
    const progress = await res.json() as Progress
    if (placeOf(itemId) || keptOf(itemId)) settled(itemId, progress)
    show(progress)
    if (unsent().length) void sendPlaces(qc)
  }).catch(() => {
    // The server is out of reach: the place waits here until it is back.
    show(remember(itemId, body, qc.getQueryData<ItemDetail>(['item', itemId])?.card.progress ?? keptOf(itemId)?.info?.item.card.progress))
    lost()
  })
  const all = Promise.all([inflight.get(itemId), run])
  inflight.set(itemId, all)
  void all.then(() => { if (inflight.get(itemId) === all) inflight.delete(itemId) })
  return run
}

/** The item as the server has it now, with the last position saved from this browser included. */
export async function freshItem(id: number): Promise<ItemDetail> {
  await inflight.get(id)
  if (!offlineState().offline && placeOf(id)?.send) await sendPlaces()
  let item: ItemDetail
  try { item = await api.get<ItemDetail>(`api/items/${id}`) }
  catch (e) { const kept = keptOf(id); if (kept?.state !== 'done' || !kept.info) throw e; item = kept.info.item }
  const kept = keptOf(id), place = placeOf(id)
  // The file changed on the server: the copy kept here follows.
  if (!offlineState().offline && kept?.state === 'done' && kept.version !== item.version) keep(item)
  if (place?.send || offlineState().offline && place) return { ...item, card: { ...item.card, progress: place.progress ?? null } }
  return item
}

let sending: Promise<void> | null = null
/** Tells the server the places it missed, with how long ago they were true: one read further elsewhere since stays. */
export function sendPlaces(qc?: QueryClient): Promise<void> {
  return sending ??= (async () => {
    let sent = 0
    for (const p of unsent()) {
      try {
        const res = await fetch(`api/items/${p.id}/progress`, { method: 'PUT', credentials: 'same-origin', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify({ ...p.send, ago: Math.max(0.001, (Date.now() - p.at) / 1000) }) })
        if (res.ok) { settled(p.id, await res.json() as Progress, p.at); sent++ }
        else if (res.status === 404 || res.status === 400) settled(p.id, null, p.at)
        else break
      } catch { break }
    }
    if (sent) { void qc?.invalidateQueries({ queryKey: ['home'] }); void qc?.invalidateQueries({ queryKey: ['item'] }) }
  })().finally(() => { sending = null })
}

/** When the person is known, and each time the server is back: send what waited, then learn where they are in the books kept here. */
export async function syncPlaces(qc: QueryClient, user: number) {
  openPlaces(user)
  if (offlineState().offline) return
  await sendPlaces(qc)
  const ids = offlineState().items.flatMap(k => (k.info ? [k.info.item.card.id] : []))
  forgetPlaces(new Set(ids))
  if (!ids.length) return
  const now = await api.get<Record<string, Progress>>(`api/me/progress?ids=${ids.join()}`).catch(() => null)
  if (now) for (const id of ids) if (!placeOf(id)?.send) settled(id, now[id] ?? null)
}

/**
 * Position saver of a reader: waits a moment while pages are turned quickly, and saves at once
 * when the reader closes, the book changes, the tab is hidden or the browser quits.
 */
export function useProgressSaver(itemId: number, seriesId: number) {
  const qc = useQueryClient()
  const pending = useRef<ProgressBody | null>(null)
  const timer = useRef<number | undefined>(undefined)
  const saver = useRef({
    save: (_: ProgressBody) => {},
    flush: () => {},
  })
  useEffect(() => {
    const send = (body: ProgressBody) => {
      void saveProgress(qc, itemId, body).then(() => {
        void qc.invalidateQueries({ queryKey: ['home'] })
        void qc.invalidateQueries({ queryKey: ['series', seriesId] })
        void qc.invalidateQueries({ queryKey: ['shelves'] })
      })
    }
    const flush = () => {
      window.clearTimeout(timer.current)
      const body = pending.current
      pending.current = null
      if (body) send(body)
    }
    saver.current.flush = flush
    saver.current.save = body => {
      pending.current = body
      window.clearTimeout(timer.current)
      timer.current = window.setTimeout(flush, 600)
    }
    const hidden = () => { if (document.visibilityState === 'hidden') flush() }
    window.addEventListener('pagehide', flush)
    document.addEventListener('visibilitychange', hidden)
    return () => {
      window.removeEventListener('pagehide', flush)
      document.removeEventListener('visibilitychange', hidden)
      flush()
    }
  }, [qc, itemId, seriesId])
  return saver.current
}
