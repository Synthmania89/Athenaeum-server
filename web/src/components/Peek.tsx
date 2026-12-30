import { useQueryClient } from '@tanstack/react-query'
import { Link, useRouter, useRouterState } from '@tanstack/react-router'
import { BookOpen, Headphones, Star } from 'lucide-react'
import { useEffect, useLayoutEffect, useRef, useState } from 'react'
import { createPortal } from 'react-dom'
import { api, formatHours, itemLabel, type ItemCard, type LibraryKind, type SeriesCard } from '../api'
import { t, tn } from '../i18n'
import { playItem, usePlayer } from '../player/Player'
import { seriesLabel } from '../titles'
import { savePref } from '../userPrefs'
import { Age } from './Cards'
import { blurUrl } from './Img'
import { countBooks, FORM_NAMES } from './Shelf'

// A small note next to a cover, for somebody who stays on it: what it is, how it begins, and a button to open it. The cover itself does not change and can be clicked
// all along. With a mouse, by resting on it for a second; with a finger, by keeping it pressed; with the keyboard, by waiting on it.

interface Peeked {
  series: SeriesCard | null; item: ItemCard | null; seriesName: string; alone: boolean; kind: LibraryKind; summary: string | null; about?: string | null; authors: string | null
  rating: number | null; year: number | null; ageRating?: string | null; next: ItemCard | null; total: number
}
interface On { card: HTMLElement; type: 'series' | 'item'; id: number }
interface Open extends On { data: Peeked; touch: boolean }

const KEY = 'ath.peek'
export const peekOn = () => { try { return localStorage.getItem(KEY) !== 'off' } catch { return true } }
export const setPeek = (on: boolean) => savePref(KEY, on ? 'on' : 'off')

/** How long to stay on a cover, to keep a finger on it, to go from the cover to the note, and for the note to fade. */
const REST = 1000, HOLD = 450, LEAVE = 160, FADE = 110

const ask = (w: On) => ({ queryKey: ['peek', w.type, w.id], queryFn: () => api.get<Peeked>(`api/peek/${w.type}/${w.id}`), staleTime: 120_000 })

/** The cover under the pointer, when it is that of a book or of a series. The wide cards say it all themselves. */
function coverOf(target: EventTarget | null): On | null {
  const card = (target as Element | null)?.closest?.<HTMLElement>('a.card[href]')
  if (!card || card.matches('.poster-wide, .lane-more') || card.closest('[data-modal], [data-no-peek]') || !card.querySelector('.card-img')) return null
  const m = /\/(series|item)\/(\d+)$/.exec(new URL((card as HTMLAnchorElement).href).pathname)
  return m && { card, type: m[1] as On['type'], id: Number(m[2]) }
}
const inNote = (target: EventTarget | null) => !!(target as Element | null)?.closest?.('.peek')

export function Peek() {
  const qc = useQueryClient()
  const path = useRouterState({ select: s => s.location.href })
  const [open, setOpen] = useState<Open | null>(null), [going, setGoing] = useState(false)
  const act = useRef({ hide: () => {}, stay: () => {}, gone: () => {} })
  useEffect(() => act.current.gone(), [path])

  useEffect(() => {
    let near: On | null = null, live: Open | null = null, wait = 0, early = 0, leave = 0, fade = 0, stirred = 0
    let at = { x: 0, y: 0 }, parked = false

    const forget = () => { clearTimeout(wait); clearTimeout(early); near = null }
    const stay = () => { clearTimeout(leave); clearTimeout(fade); setGoing(false) }
    const gone = () => { forget(); clearTimeout(leave); clearTimeout(fade); if (live) { live = null; setOpen(null); setGoing(false) } }
    const hide = (after = 0) => { clearTimeout(leave); if (live) leave = window.setTimeout(() => { setGoing(true); clearTimeout(fade); fade = window.setTimeout(gone, FADE) }, after) }
    /** Shown once the mouse is still and the words are there: nothing opens empty. */
    const rest = (on: On, ms: number, touch = false) => {
      near = on; clearTimeout(wait); clearTimeout(early)
      early = window.setTimeout(() => void qc.prefetchQuery(ask(on)), ms / 2)
      wait = window.setTimeout(() => {
        if (!touch && (performance.now() - stirred < 130 || on.card.querySelector('.ath-card-actions:hover'))) { rest(on, 180); return }
        qc.fetchQuery(ask(on)).then(data => {
          if (near?.card !== on.card || !on.card.isConnected || document.querySelector('[data-modal]')) return
          stay(); live = { ...on, data, touch }; setOpen(live)
        }, () => {})
      }, ms)
    }

    const over = (e: PointerEvent) => {
      if (e.pointerType === 'touch' || live?.touch || parked || !peekOn()) return
      if (inNote(e.target)) { stay(); return }
      const on = coverOf(e.target)
      if (on && on.card === near?.card) { if (live?.card === on.card) stay(); return }
      forget()
      if (live && live.card === on?.card) { near = on; stay(); return }
      hide(LEAVE)
      if (on && e.buttons === 0) rest(on, REST)
    }
    const move = (e: PointerEvent) => {
      if (e.pointerType === 'touch' || Math.hypot(e.clientX - at.x, e.clientY - at.y) < 5) return
      at = { x: e.clientX, y: e.clientY }; stirred = performance.now()
      // The page moved under a mouse that did not: only now does it choose a cover again.
      if (parked) { parked = false; over(e) }
    }
    const down = (e: PointerEvent) => {
      loud()
      if (inNote(e.target)) return
      const was = live; gone()
      if (was?.touch) { hush(); return }
      const on = coverOf(e.target), x = e.clientX, y = e.clientY
      if (e.pointerType !== 'touch' || !e.isPrimary || !on || !peekOn()) return
      rest(on, HOLD, true)
      const slid = (m: PointerEvent) => { if (Math.hypot(m.clientX - x, m.clientY - y) > 9) end() }
      const end = () => { if (live) hush(); else forget(); window.removeEventListener('pointermove', slid); window.removeEventListener('pointerup', end); window.removeEventListener('pointercancel', end) }
      window.addEventListener('pointermove', slid, { passive: true }); window.addEventListener('pointerup', end); window.addEventListener('pointercancel', end)
    }
    /** The click that ends a long press, or that puts the note away, opens nothing. The next press is a press again. */
    let loud = () => {}
    const hush = () => {
      const no = (e: MouseEvent) => { e.preventDefault(); e.stopPropagation(); loud() }, late = window.setTimeout(() => loud(), 350)
      loud = () => { clearTimeout(late); window.removeEventListener('click', no, true) }
      window.addEventListener('click', no, true)
    }
    const menu = (e: MouseEvent) => { if ((live?.touch || (e as PointerEvent).pointerType === 'touch') && (coverOf(e.target) || inNote(e.target))) e.preventDefault() }
    const focus = (e: FocusEvent) => {
      if (inNote(e.target) || live?.touch) return
      const on = coverOf(e.target)
      if (on && on.card === near?.card) return
      if (on?.card.matches(':focus-visible') && peekOn()) { gone(); rest(on, REST) }
    }
    const key = (e: KeyboardEvent) => { if (live && e.key === 'Escape') e.stopPropagation(); if (!inNote(e.target)) gone() }
    const scrolled = (e: Event) => {
      const box = e.target as Node
      // Something else that moves by itself on the page, a banner for instance, is nothing to this cover.
      if (live?.touch || inNote(e.target) || (e.type === 'scroll' && box.nodeType === 1 && !box.contains(live?.card ?? near?.card ?? null))) return
      parked = true; gone()
    }
    const out = () => { forget(); if (!live?.touch) hide(LEAVE) }
    act.current = { hide: () => hide(LEAVE), stay, gone }

    const off = new AbortController(), signal = off.signal, quick = { signal, passive: true }
    document.addEventListener('pointerover', over, quick); document.addEventListener('pointermove', move, quick); document.addEventListener('pointerdown', down, { signal, capture: true })
    document.addEventListener('contextmenu', menu, { signal }); document.addEventListener('focusin', focus, { signal }); window.addEventListener('keydown', key, { signal, capture: true })
    window.addEventListener('scroll', scrolled, { ...quick, capture: true }); window.addEventListener('wheel', scrolled, quick); window.addEventListener('resize', gone, { signal })
    document.documentElement.addEventListener('pointerleave', out, { signal })
    return () => { off.abort(); loud(); gone() }
  }, [qc])

  return open && createPortal(<>
    {open.touch && <div className="peek-dim" data-going={going} onClick={() => act.current.gone()} />}
    <Note key={`${open.type}${open.id}`} at={open} going={going} onLeave={() => act.current.hide()} onDone={() => act.current.gone()} />
  </>, document.body)
}

/** Next to the cover, on the side where there is room, and never over it. */
function place(card: HTMLElement, note: HTMLElement) {
  const r = card.querySelector('.card-img')!.getBoundingClientRect(), vw = document.documentElement.clientWidth, w = note.offsetWidth, h = note.offsetHeight
  const floor = Math.min(window.innerHeight, document.querySelector('.deck')?.getBoundingClientRect().top ?? Infinity), right = r.right + 12, left = r.left - 12 - w
  const x = right + w <= vw - 10 ? right : left >= 10 ? left : r.left > vw - r.right ? 10 : vw - 10 - w
  note.style.left = `${Math.round(x)}px`; note.style.top = `${Math.round(Math.max(78, Math.min(r.top + (r.height - h) / 2, floor - 12 - h)))}px`
}

function Note({ at, going, onLeave, onDone }: { at: Open; going: boolean; onLeave: () => void; onDone: () => void }) {
  const d = at.data, router = useRouter(), player = usePlayer(), box = useRef<HTMLDivElement>(null)
  useLayoutEffect(() => { if (!at.touch && box.current) place(at.card, box.current) }, [at])

  const name = d.series ? seriesLabel(d.series) : itemLabel(d.item!, { series: d.seriesName, kind: d.kind, alone: d.alone })
  const to = at.type === 'series' ? { to: '/series/$id', params: { id: String(at.id) } } as const : { to: '/item/$id', params: { id: String(at.id) } } as const
  const next = d.next, audio = next?.format === 'audio', begun = !!next?.progress && !next.progress.finished && next.progress.percent > .004
  const start = () => { onDone(); if (audio) void playItem(player, next!.id); else void router.navigate({ to: '/read/$id', params: { id: String(next!.id) } }) }
  const length = d.series ? countBooks(d.total, d.kind) : d.item!.format === 'audio' ? d.item!.duration > 0 && formatHours(d.item!.duration) : d.item!.pageCount > 0 && tn('{n} page', '{n} pages', d.item!.pageCount)
  const facts = [d.series?.form && !d.alone && d.kind !== 'podcast' ? t(FORM_NAMES[d.series.form]) : null, d.year, length].filter(Boolean)
  const percent = d.series ? d.total > 0 ? (d.series.finished ?? 0) / d.total : 0 : d.item!.progress?.finished ? 1 : d.item!.progress?.percent ?? 0
  const who = (d.authors ?? '').split(',').map(x => x.trim()).filter(Boolean), wash = blurUrl((d.series ?? d.item)?.blurhash), text = d.summary ?? d.about
  // Of a series: which of its books the button opens.
  const which = d.series && d.total > 1 && next ? next.numberLabel ?? next.number : null

  return (
    <div ref={box} className="peek" data-touch={at.touch} data-going={going} role="group" aria-label={name} onPointerLeave={e => { if (e.pointerType !== 'touch') onLeave() }}>
      {wash && <i aria-hidden style={{ backgroundImage: `url(${wash})` }} />}
      <Link {...to} className="peek-name" tabIndex={-1}>{name}</Link>
      {who.length > 0 && <div className="peek-by">{who.slice(0, 2).join(', ')}{who.length > 2 ? ` +${who.length - 2}` : ''}</div>}
      <div className="peek-facts">
        {!!d.rating && <span className="peek-stars"><Star size={13} className="fill-current" />{d.rating.toFixed(1)}</span>}
        {d.ageRating && <Age value={d.ageRating} />}
        {facts.map(x => <span key={String(x)}>{x}</span>)}
      </div>
      {text && <p className="peek-text">{text}</p>}
      {(next || percent > 0) && <div className="peek-foot">
        {next && <button type="button" className="btn btn-primary h-9 shrink-0 px-3.5 text-[.9rem]" tabIndex={-1} onClick={start}>{audio ? <Headphones size={16} /> : <BookOpen size={16} />}{begun ? t('Reprendre') : audio ? t('Écouter') : t('Lire')}{which != null && <span className="font-normal opacity-75">· {which}</span>}</button>}
        {percent > 0 && <span className="peek-read"><span className="meter"><span style={{ width: `${percent * 100}%` }} /></span><small>{d.series ? t('{n} sur {total} terminés', { n: d.series.finished ?? 0, total: d.total }) : percent >= 1 ? t('Terminé') : `${Math.round(percent * 100)} %`}</small></span>}
      </div>}
    </div>
  )
}
