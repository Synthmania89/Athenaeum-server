import { useQuery, useQueryClient } from '@tanstack/react-query'
import { Link, useRouter, useRouterState } from '@tanstack/react-router'
import { BookOpen, Headphones, Star } from 'lucide-react'
import { useCallback, useEffect, useLayoutEffect, useRef, useState, type CSSProperties } from 'react'
import { createPortal } from 'react-dom'
import { api, formatHours, img, itemLabel, type ItemCard, type LibraryKind, type SeriesCard } from '../api'
import { t, tn } from '../i18n'
import { playItem, usePlayer } from '../player/Player'
import { savePref } from '../userPrefs'
import { seriesLabel } from '../titles'
import { blurUrl } from './Img'
import { Age, binding } from './Cards'
import { countBooks, FORM_NAMES } from './Shelf'

// Somebody stops at a cover: the book comes a little out of its shelf, and a leaf opens next to it with the first words of what it is about. With a mouse, by
// staying on it; with a finger, by keeping it pressed; with the arrows of the keyboard, by waiting. It asks the server for a few words only, and goes as it came.

interface Peeked {
  series: SeriesCard | null; item: ItemCard | null; seriesName: string; alone: boolean; kind: LibraryKind; summary: string | null; authors: string | null; narrators: string | null; genres: string | null
  rating: number | null; year: number | null; next: ItemCard | null; volumes: Volume[]; total: number
  /** Of a book that has no text of its own: what its series is about. */
  about?: string | null; ageRating?: string | null
}
interface Volume { id: number; cover: string | null; blurhash: string | null; title: string | null; number: number | null }
interface What { type: 'series' | 'item'; id: number }
interface Open extends What { card: HTMLElement; from: DOMRect; src: string; touch: boolean; key: number }

const KEY = 'ath.peek'
export const peekOn = () => { try { return localStorage.getItem(KEY) !== 'off' } catch { return true } }
export const setPeek = (on: boolean) => savePref(KEY, on ? 'on' : 'off')

/** Time to stop at a cover before it opens, and to come back to it before it closes. */
const STOP = 560, LEAVE = 130, HOLD = 420, AWAY = 170
/** A mouse that went further than this lately only passes: nothing opens before it rests. */
const FAR = 10, LATELY = 180

const wait = { of: (w: What) => ({ queryKey: ['peek', w.type, w.id], queryFn: () => api.get<Peeked>(`api/peek/${w.type}/${w.id}`), staleTime: 120_000 }) }

/** The card under the pointer, when it is that of a book or of a series. */
function cardOf(target: EventTarget | null): { card: HTMLElement; what: What } | null {
  const card = (target as Element | null)?.closest?.<HTMLElement>('a.card[href]')
  if (!card || card.matches('.poster-wide, .lane-more') || card.closest('[data-modal], [data-no-peek], .peek')) return null
  const m = /\/(series|item)\/(\d+)$/.exec(new URL((card as HTMLAnchorElement).href).pathname)
  return m && card.querySelector('.card-img') ? { card, what: { type: m[1] as What['type'], id: Number(m[2]) } } : null
}

export function Peek() {
  const qc = useQueryClient()
  const path = useRouterState({ select: s => s.location.href })
  const [open, setOpen] = useState<Open | null>(null)
  const [going, setGoing] = useState(false)
  const now = useRef<Open | null>(null); now.current = open
  const timers = useRef({ stop: 0, ask: 0, leave: 0, away: 0 })
  const near = useRef<HTMLElement | null>(null)
  const count = useRef(0)

  const leaving = useRef(false)
  const close = useCallback((at = 0) => {
    const T = timers.current
    clearTimeout(T.stop); clearTimeout(T.ask); clearTimeout(T.leave)
    // Once it goes, it goes: asked again meanwhile, it would never be gone.
    if (!now.current || leaving.current) return
    T.leave = window.setTimeout(() => { leaving.current = true; setGoing(true); T.away = window.setTimeout(() => { leaving.current = false; setOpen(null); setGoing(false) }, AWAY) }, at)
  }, [])
  /** At once, without its way back: the page moves under it, and its place on the shelf is not there any more. */
  const drop = useCallback(() => {
    const T = timers.current
    for (const n of Object.values(T)) clearTimeout(n)
    leaving.current = false; near.current = null
    if (now.current) { setOpen(null); setGoing(false) }
  }, [])

  useEffect(() => drop(), [path, drop])

  useEffect(() => {
    const T = timers.current
    const show = (card: HTMLElement, what: What, touch: boolean) => {
      const box = card.querySelector<HTMLElement>('.card-img')!, from = box.getBoundingClientRect()
      if (!card.isConnected || from.width === 0 || document.querySelector('[data-modal]')) return
      clearTimeout(T.leave); clearTimeout(T.away); leaving.current = false; setGoing(false)
      setOpen({ ...what, card, from, src: box.querySelector('img')?.currentSrc ?? '', touch, key: ++count.current })
    }
    /** Asked a moment before it is shown, so that the words are there when the leaf opens. */
    const arm = (card: HTMLElement, what: What, after: number, touch = false) => {
      clearTimeout(T.stop); clearTimeout(T.ask)
      T.ask = window.setTimeout(() => void qc.prefetchQuery(wait.of(what)), Math.min(140, after / 2))
      T.stop = window.setTimeout(() => {
        // Its small buttons are for something else.
        if (!touch && card.querySelector('.ath-card-actions:hover')) { arm(card, what, after); return }
        if (!touch && passing()) { arm(card, what, LATELY); return }
        show(card, what, touch)
      }, after)
    }
    /** Where the mouse went in the last moments. */
    let way: { x: number; y: number; at: number }[] = []
    /** Where the mouse was when the page moved under it: covers that come to it are not covers it stops at. Null when it moved since. */
    let parked: { x: number; y: number } | null = null, last = { x: 0, y: 0 }
    const seen = (e: PointerEvent) => {
      if (e.pointerType === 'touch') return
      last = { x: e.clientX, y: e.clientY }
      if (parked && Math.hypot(last.x - parked.x, last.y - parked.y) > 3) { parked = null; over(e) }
      const at = performance.now(); way = [...way.filter(w => at - w.at < LATELY), { x: e.clientX, y: e.clientY, at }]
    }
    const passing = () => { const at = performance.now(), w = way.filter(p => at - p.at < LATELY); return w.length > 1 && Math.hypot(Math.max(...w.map(p => p.x)) - Math.min(...w.map(p => p.x)), Math.max(...w.map(p => p.y)) - Math.min(...w.map(p => p.y))) > FAR }
    const disarm = () => { clearTimeout(T.stop); clearTimeout(T.ask); near.current = null }

    const over = (e: PointerEvent) => {
      // The browser moves a mouse of its own when something new comes under it: a finger that holds is not disturbed.
      if (e.pointerType === 'touch' || now.current?.touch || parked || !peekOn()) return
      if ((e.target as Element).closest?.('.peek')) { clearTimeout(T.leave); return }
      const c = cardOf(e.target)
      if (c?.card === near.current && c) return
      disarm()
      if (now.current && c?.card !== now.current.card) close(LEAVE)
      if (c && e.buttons === 0) { near.current = c.card; arm(c.card, c.what, STOP) }
    }
    const down = (e: PointerEvent) => {
      loud()
      if ((e.target as Element).closest?.('.peek')) return
      disarm()
      if (now.current) { close(); if (now.current.touch) { e.preventDefault(); hush() } return }
      if (e.pointerType !== 'touch' || !peekOn() || !e.isPrimary) return
      const c = cardOf(e.target), x = e.clientX, y = e.clientY
      if (!c) return
      near.current = c.card; arm(c.card, c.what, HOLD, true)
      const move = (m: PointerEvent) => { if (Math.hypot(m.clientX - x, m.clientY - y) > 9) end() }
      const end = () => { if (!now.current) disarm(); else hush(); window.removeEventListener('pointermove', move); window.removeEventListener('pointerup', end); window.removeEventListener('pointercancel', end) }
      window.addEventListener('pointermove', move, { passive: true }); window.addEventListener('pointerup', end); window.addEventListener('pointercancel', end)
    }
    /** The click that ends a long press, or that puts the leaf away, opens nothing, also when the leaf came under the finger. The next press is a press again. */
    let loud = () => {}
    const hush = () => {
      loud()
      const no = (e: MouseEvent) => { e.preventDefault(); e.stopPropagation(); loud() }, late = window.setTimeout(() => loud(), 350)
      loud = () => { clearTimeout(late); window.removeEventListener('click', no, true) }
      window.addEventListener('click', no, true)
    }
    const menu = (e: MouseEvent) => { if ((now.current?.touch || (e as PointerEvent).pointerType === 'touch') && (cardOf(e.target) || (e.target as Element).closest?.('.peek'))) e.preventDefault() }
    const focus = (e: FocusEvent) => {
      // A button of the leaf that is pressed takes the focus: the leaf stays until the finger is up, and the click arrives.
      if ((e.target as Element).closest?.('.peek')) return
      const c = cardOf(e.target); disarm(); if (now.current && !now.current.touch) close(); if (c && peekOn() && c.card.matches(':focus-visible')) { near.current = c.card; arm(c.card, c.what, 700) }
    }
    const key = (e: KeyboardEvent) => { if (e.key === 'Escape' && now.current) { e.stopPropagation(); close() } else if (now.current) close() }
    const moved = (e: Event) => {
      // Something else that moves by itself on the page, a banner for instance, is nothing to this book.
      const box = e.type === 'scroll' && (e.target as Node).nodeType === 1 ? e.target as Element : null
      if ((e.target as Node | null)?.nodeType === 1 && (e.target as Element).closest('.peek')) return
      if (box && !box.contains(now.current?.card ?? near.current)) return
      if (now.current?.touch) return
      parked = last; drop()
    }

    document.addEventListener('pointerover', over); document.addEventListener('pointermove', seen, { passive: true }); document.addEventListener('pointerdown', down, true); document.addEventListener('contextmenu', menu)
    document.addEventListener('focusin', focus); window.addEventListener('keydown', key, true); window.addEventListener('scroll', moved, { capture: true, passive: true }); window.addEventListener('wheel', moved, { passive: true }); window.addEventListener('resize', moved)
    const out = () => { disarm(); if (now.current && !now.current.touch) close(LEAVE) }
    document.documentElement.addEventListener('pointerleave', out)
    return () => {
      document.removeEventListener('pointerover', over); document.removeEventListener('pointermove', seen); document.removeEventListener('pointerdown', down, true); document.removeEventListener('contextmenu', menu)
      document.removeEventListener('focusin', focus); window.removeEventListener('keydown', key, true); window.removeEventListener('scroll', moved, true); window.removeEventListener('wheel', moved); window.removeEventListener('resize', moved)
      document.documentElement.removeEventListener('pointerleave', out)
      loud()
      for (const n of Object.values(T)) clearTimeout(n)
    }
  }, [qc, close, drop])

  if (!open) return null
  return createPortal(<>
    {open.touch && <div className="peek-dim" data-going={going} onClick={() => close()} />}
    <Leaf key={open.key} at={open} going={going} onLeave={() => close(LEAVE)} onDone={() => close()} />
  </>, document.body)
}

/** Where it stands: over its place on the shelf, a little larger, with the leaf on the side where there is room. */
function placeOf(from: DOMRect) {
  const vw = document.documentElement.clientWidth, vh = window.innerHeight, deck = document.querySelector('.deck')?.getBoundingClientRect().top ?? vh
  const high = Math.round(Math.min(Math.max(from.height * 1.16, 262), 340, vh - 110)), wide = Math.round(high * from.width / from.height)
  const leaf = Math.min(370, vw - wide - 32)
  const x = from.left + from.width / 2 - wide / 2, y = from.top + from.height / 2 - high / 2
  const right = x + wide + leaf < vw - 14 || x < leaf
  const left = Math.round(right ? Math.min(Math.max(12, x), vw - 14 - wide - leaf) : Math.max(12 + leaf, Math.min(x, vw - 12 - wide)))
  const top = Math.round(Math.max(84, Math.min(y, Math.min(vh, deck) - 12 - high)))
  return { high, wide, leaf, left, top, side: right ? 'right' : 'left', dx: from.left + from.width / 2 - (left + wide / 2), dy: from.top + from.height / 2 - (top + high / 2), scale: from.width / wide }
}

/** Its text: the first lines, and all of it when that is asked for. */
function Words({ text, of }: { text: string; of?: string | null }) {
  const box = useRef<HTMLParagraphElement>(null)
  const [whole, setWhole] = useState(false), [cut, setCut] = useState(false)
  useLayoutEffect(() => {
    const p = box.current
    if (!p || whole) return
    const look = () => setCut(p.scrollHeight > p.clientHeight + 4)
    const o = new ResizeObserver(look); look(); o.observe(p)
    return () => o.disconnect()
  }, [text, whole])
  return <>
    <p ref={box} className="peek-text" data-whole={whole} data-cut={cut && !whole}>{of && <b>{of}</b>}{text}</p>
    {(cut || whole) && <button type="button" className="peek-more" tabIndex={-1} aria-expanded={whole} onClick={() => { setWhole(v => !v); box.current?.scrollTo(0, 0) }}>{whole ? t('Réduire') : t('Tout lire')}</button>}
  </>
}

/** The first volumes of a series, as many as there is room for next to the button. */
function Volumes({ list, total }: { list: Volume[]; total: number }) {
  const box = useRef<HTMLDivElement>(null)
  const [room, setRoom] = useState(5)
  useLayoutEffect(() => {
    const el = box.current, foot = el?.parentElement
    if (!el || !foot) return
    const look = () => {
      const others = [...foot.children].filter(x => x !== el).reduce((n, x) => n + (x as HTMLElement).offsetWidth + 14, 0), one = (el.querySelector('a')?.offsetWidth ?? 38) + 6
      setRoom(Math.max(1, Math.floor((foot.clientWidth - others - (total > 1 ? 34 : 0)) / one)))
    }
    const o = new ResizeObserver(look); look(); o.observe(foot)
    return () => o.disconnect()
  }, [total])
  const shown = list.slice(0, Math.min(room, total > 5 ? 4 : 5))
  return (
    <div ref={box} className="peek-books">
      {shown.map(v => <Link key={v.id} to="/item/$id" params={{ id: String(v.id) }} title={v.title ?? undefined} aria-label={v.title ?? String(v.number ?? '')} tabIndex={-1} style={{ backgroundImage: blurUrl(v.blurhash) ? `url(${blurUrl(v.blurhash)})` : undefined }}>{v.cover && <img src={img(v.cover, 200)} alt="" />}</Link>)}
      {total > shown.length && <span>+{total - shown.length}</span>}
    </div>
  )
}

const people = (s: string | null | undefined) => (s ?? '').split(',').map(x => x.trim()).filter(Boolean)

function Leaf({ at, going, onLeave, onDone }: { at: Open; going: boolean; onLeave: () => void; onDone: () => void }) {
  const { data: d } = useQuery(wait.of(at))
  const router = useRouter(), player = usePlayer()
  const box = useRef<HTMLDivElement>(null)
  const [p] = useState(() => placeOf(at.from))
  // Its place on the shelf is empty while it is out.
  useLayoutEffect(() => { at.card.classList.add('peeked'); return () => at.card.classList.remove('peeked') }, [at.card])
  useEffect(() => { if (at.touch) navigator.vibrate?.(8) }, [at.touch])

  const square = d ? d.kind === 'audiobook' || d.kind === 'podcast' : at.from.width / at.from.height > .9
  const cover = d ? d.series?.cover ?? d.item?.cover : null
  const name = d ? d.series ? seriesLabel(d.series) : itemLabel(d.item!, { series: d.seriesName, kind: d.kind, alone: d.alone }) : at.card.querySelector('.card-img img')?.getAttribute('alt') ?? ''
  const to = at.type === 'series' ? { to: '/series/$id', params: { id: String(at.id) } } as const : { to: '/item/$id', params: { id: String(at.id) } } as const
  const next = d?.next, audio = next?.format === 'audio', begun = !!next?.progress && !next.progress.finished && next.progress.percent > .004
  const go = begun ? t('Reprendre') : audio ? t('Écouter') : t('Lire')
  const start = () => { onDone(); if (audio) void playItem(player, next!.id); else void router.navigate({ to: '/read/$id', params: { id: String(next!.id) } }) }
  const card = d?.series ?? d?.item
  const length = !d ? null : d.series ? countBooks(d.total, d.kind) : d.item!.format === 'audio' ? d.item!.duration > 0 ? formatHours(d.item!.duration) : null : d.item!.pageCount > 0 ? tn('{n} page', '{n} pages', d.item!.pageCount) : null
  const said = d ? [d.series && d.series.form && !d.alone && d.kind !== 'podcast' ? t(FORM_NAMES[d.series.form]) : null, d.year, length].filter(Boolean) : []
  const percent = d?.series ? d.total > 0 ? (d.series.finished ?? 0) / d.total : 0 : d?.item?.progress?.finished ? 1 : d?.item?.progress?.percent ?? 0
  const wash = blurUrl(card?.blurhash)
  const who = people(d?.authors)
  const volumes = d?.volumes ?? []
  const read = percent > 0 && <span className="peek-read"><span className="meter"><span style={{ width: `${percent * 100}%` }} /></span><small>{d?.series ? t('{n} sur {total} terminés', { n: d.series.finished ?? 0, total: d.total }) : percent >= 1 ? t('Terminé') : `${Math.round(percent * 100)} %`}</small></span>

  return (
    <div ref={box} className="peek" data-side={p.side} data-touch={at.touch} data-going={going} data-square={square} data-bare={!!d && !d.summary && !d.about && volumes.length < 4} role="group" aria-label={name} onPointerLeave={e => { if (e.pointerType !== 'touch') onLeave() }}
      style={{ left: at.touch ? undefined : p.left, top: at.touch ? undefined : p.top, height: at.touch ? undefined : p.high, '--wide': at.touch ? undefined : `${p.wide}px`, '--leaf': `${p.leaf}px`, '--dx': `${p.dx}px`, '--dy': `${p.dy}px`, '--from': p.scale } as CSSProperties}>
      <Link {...to} className={`peek-cover ${binding(square, d?.kind)}`} tabIndex={-1} aria-hidden style={{ backgroundImage: at.src ? `url("${at.src}")` : undefined }}>
        {cover && <img src={img(cover, 400)} alt="" />}
      </Link>
      <div className="peek-leaf">
        <div className="peek-page">
          {wash && <i className="peek-wash" aria-hidden style={{ backgroundImage: `url(${wash})` }} />}
          <Link {...to} className="peek-name" tabIndex={-1}>{name}</Link>
          <div className="peek-said">
            {who.length > 0 && <b>{who.slice(0, 2).join(', ')}{who.length > 2 ? ` +${who.length - 2}` : ''}</b>}
            {said.map(x => <span key={String(x)}>{x}</span>)}
            {d?.ageRating && <Age value={d.ageRating} />}
            {!!d?.rating && <span className="peek-stars"><Star size={13} className="fill-current" />{d.rating.toFixed(1)}</span>}
          </div>
          {!d ? <div className="peek-wait" aria-hidden><i /><i /><i /></div>
            : d.summary || d.about ? <Words text={(d.summary ?? d.about)!} of={d.summary ? null : d.seriesName} />
              : <p className="peek-text">{[d.genres?.split(',').slice(0, 4).map(g => g.trim()).join(', '), d.narrators && t('Lu par {name}', { name: d.narrators.split(',')[0] })].filter(Boolean).join('. ')}</p>}
          {volumes.length > 1 && read}
          <div className="peek-foot">
            {volumes.length > 1 && <Volumes list={volumes} total={d!.total} />}
            {next && <button type="button" className="btn btn-primary h-9 shrink-0 px-3.5 text-[.9rem]" tabIndex={-1} onClick={start}>{audio ? <Headphones size={16} /> : <BookOpen size={16} />}{go}</button>}
            {volumes.length <= 1 && read}
          </div>
        </div>
      </div>
    </div>
  )
}
