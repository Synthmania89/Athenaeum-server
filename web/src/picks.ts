import { useSyncExternalStore } from 'react'
import type { SeriesCard } from './api'

/** What somebody chose in a list, to do one thing with all of it. It lasts as long as the page. */
let on = false, chosen = new Map<number, SeriesCard>(), version = 0
const subs = new Set<() => void>(), tell = () => { version++; subs.forEach(f => f()) }
export const picks = {
  on: () => on, has: (id: number) => chosen.has(id), all: () => [...chosen.values()],
  begin: () => { on = true; tell() }, end: () => { on = false; chosen = new Map(); tell() },
  turn: (s: SeriesCard) => { chosen = new Map(chosen); if (!chosen.delete(s.id)) chosen.set(s.id, s); tell() },
  set: (all: SeriesCard[]) => { chosen = new Map(all.map(s => [s.id, s])); tell() },
  /** From the last one that was touched to this one, as with files. */
  reach: (list: SeriesCard[], to: SeriesCard) => { const last = [...chosen.keys()].at(-1), a = list.findIndex(s => s.id === last), b = list.findIndex(s => s.id === to.id); if (a < 0 || b < 0) return picks.turn(to); chosen = new Map(chosen); for (let i = Math.min(a, b); i <= Math.max(a, b); i++) chosen.set(list[i].id, list[i]); tell() },
}
export const usePicks = () => { useSyncExternalStore(f => { subs.add(f); return () => { subs.delete(f) } }, () => version); return picks }
/** While choosing, a touch on a cover takes it instead of opening it. */
export const catchPick = (list: SeriesCard[]) => (e: React.MouseEvent) => {
  if (!on) return; const el = (e.target as HTMLElement).closest<HTMLElement>('[data-pick]'); if (!el) return
  const s = list.find(x => x.id === Number(el.dataset.pick)); if (!s) return; e.preventDefault(); e.stopPropagation(); if (e.shiftKey) picks.reach(list, s); else picks.turn(s)
}
