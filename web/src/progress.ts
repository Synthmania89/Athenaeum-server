import type { QueryClient } from '@tanstack/react-query'
import { useQueryClient } from '@tanstack/react-query'
import { useEffect, useRef } from 'react'
import { api, type ItemDetail, type Progress } from './api'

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
  const run = fetch(`api/items/${itemId}/progress`, {
    method: 'PUT', keepalive: true, credentials: 'same-origin', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(body),
  }).then(async res => {
    if (res.status === 401) window.dispatchEvent(new Event('ath:unauthorized'))
    if (!res.ok || order.get(itemId) !== n) return
    const progress = await res.json() as Progress
    qc.setQueryData<ItemDetail>(['item', itemId], old => (old ? { ...old, card: { ...old.card, progress } } : old))
  }).catch(() => { /* offline: the next page turn saves again */ })
  const all = Promise.all([inflight.get(itemId), run])
  inflight.set(itemId, all)
  void all.then(() => { if (inflight.get(itemId) === all) inflight.delete(itemId) })
  return run
}

/** The item as the server has it now, with the last position saved from this browser included. */
export async function freshItem(id: number): Promise<ItemDetail> {
  await inflight.get(id)
  return api.get<ItemDetail>(`api/items/${id}`)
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
