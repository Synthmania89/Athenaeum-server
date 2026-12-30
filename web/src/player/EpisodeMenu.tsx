import { useInfiniteQuery } from '@tanstack/react-query'
import { Link } from '@tanstack/react-router'
import { ArrowDownNarrowWide, ArrowUpNarrowWide, Check, ListFilter, ListVideo, CircleStop, Play, RotateCcw, StepForward } from 'lucide-react'
import { useDeferredValue, useEffect, useRef, useState } from 'react'
import { api, formatDuration, formatHours, img, itemLabel, type Episode, type ItemCard, type ItemDetail } from '../api'
import { locale, t } from '../i18n'
import { playItem, useNow, usePlayer } from './Player'

// The episodes of the show, over the bar of the player: which one is on, what comes next, and where each one was left.

/** Little bars that move while something is heard, and stand still when it is paused. */
export const Bars = ({ on }: { on: boolean }) => <span className="bars" data-on={on} aria-hidden><i /><i /><i /><i /></span>

/** After this episode: the next one by itself, or silence. */
export function AfterToggle({ className = '', wide }: { className?: string; wide?: boolean }) {
  const { after, setAfter, next } = useNow()
  const on = after === 'next'
  if (wide) return (
    <div className={`segments ${className}`} role="radiogroup" aria-label={t('Après cet épisode')}>
      <button role="radio" aria-checked={on} aria-selected={on} onClick={() => setAfter('next')}><StepForward size={15} />{t('Continuer')}</button>
      <button role="radio" aria-checked={!on} aria-selected={!on} onClick={() => setAfter('stop')}><CircleStop size={14} />{t('Arrêter')}</button>
    </div>
  )
  const label = on ? next ? t('Ensuite : {name}', { name: itemLabel(next, { kind: 'podcast' }) }) : t('Continue avec l\'épisode suivant') : t('S\'arrête après cet épisode')
  return <button type="button" role="switch" aria-checked={on} aria-label={t('Continuer avec l\'épisode suivant')} title={label} onClick={() => setAfter(on ? 'stop' : 'next')} className={`btn btn-icon h-9 w-9 hover:bg-fg/10 ${on ? 'text-accent' : 'text-dim'} ${className}`}>{on ? <StepForward size={19} /> : <CircleStop size={18} />}</button>
}

export function EpisodesButton({ item }: { item: ItemDetail }) {
  const [open, setOpen] = useState(false)
  const box = useRef<HTMLDivElement>(null)
  useEffect(() => {
    if (!open) return
    const out = (e: PointerEvent) => { if (!box.current?.contains(e.target as Node)) setOpen(false) }
    const esc = (e: KeyboardEvent) => { if (e.key === 'Escape') { e.stopPropagation(); setOpen(false) } }
    document.addEventListener('pointerdown', out); window.addEventListener('keydown', esc, true)
    return () => { document.removeEventListener('pointerdown', out); window.removeEventListener('keydown', esc, true) }
  }, [open])
  return (
    <div ref={box} className="contents">
      <button type="button" className={`btn h-9 px-2.5 hover:bg-fg/10 ${open ? 'text-accent' : ''}`} aria-expanded={open} aria-haspopup="dialog" title={t('Épisodes')} aria-label={t('Épisodes')} onClick={() => setOpen(v => !v)}><ListVideo size={20} /><span className="hidden xl:inline">{t('Épisodes')}</span></button>
      {open && <Menu item={item} onClose={() => setOpen(false)} />}
    </div>
  )
}

const STEP = 40
function Menu({ item, onClose }: { item: ItemDetail; onClose: () => void }) {
  const now = useNow()
  const [text, setText] = useState('')
  const q = useDeferredValue(text.trim())
  /** One that was begun: it is asked whether to go on or to start again. */
  const [asked, setAsked] = useState<number | null>(null)
  const list = useRef<HTMLUListElement>(null)
  // It opens on the episode that is on, however old it is.
  const first = q ? 0 : Math.max(0, Math.floor((now.place - 4) / STEP) * STEP)
  const [from] = useState(first)
  const eps = useInfiniteQuery({
    queryKey: ['series', item.card.seriesId, 'episodes', 'menu', q, q ? 0 : from], initialPageParam: q ? 0 : from,
    queryFn: ({ pageParam }) => api.get<{ total: number; items: Episode[] }>(`api/series/${item.card.seriesId}/episodes?limit=${STEP}&offset=${pageParam}&q=${encodeURIComponent(q)}`),
    getNextPageParam: (last, _, at) => (last.items.length > 0 && at + STEP < last.total ? at + STEP : undefined),
    getPreviousPageParam: (_, __, at) => (at > 0 ? Math.max(0, at - STEP) : undefined),
  })
  const rows = eps.data?.pages.flatMap(p => p.items) ?? []
  const placed = useRef(false)
  useEffect(() => {
    if (placed.current || rows.length === 0 || q) return
    const on = list.current?.querySelector<HTMLElement>('[aria-current=true]')
    if (on && list.current) { list.current.scrollTop = on.offsetTop - list.current.clientHeight / 3; placed.current = true }
  }, [rows.length, q])
  const onScroll = () => { const l = list.current; if (l && l.scrollTop + l.clientHeight > l.scrollHeight - 300 && eps.hasNextPage && !eps.isFetchingNextPage) void eps.fetchNextPage() }
  const start = (i: ItemCard, at?: number) => { setAsked(null); void playItem(now, i.id, at); onClose() }
  const pick = (i: ItemCard) => {
    if (i.id === item.card.id) { now.toggle(); return }
    const p = i.progress
    if (p && !p.finished && p.percent > 0.005) setAsked(a => (a === i.id ? null : i.id))
    else start(i, p?.finished ? 0 : undefined)
  }
  const up = now.way === 'newer'
  return (
    <div className="pop ep-menu" role="dialog" aria-label={t('Épisodes de {name}', { name: item.seriesName })}>
      <header>
        <Link to="/series/$id" params={{ id: String(item.card.seriesId) }} onClick={onClose} className="flex min-w-0 items-center gap-3">
          {item.seriesCover && <img src={img(item.seriesCover, 200)} alt="" className="h-11 w-11 shrink-0 rounded-lg object-cover shadow-md" />}
          <span className="min-w-0"><b className="block truncate text-[1.02rem] font-bold">{item.seriesName}</b><span className="block text-[.85rem] text-dim">{t('Après cet épisode')}</span></span>
        </Link>
        <div className="flex items-center gap-2">
          <AfterToggle wide />
          {now.after === 'next' && <button type="button" className="btn btn-ghost btn-icon h-[2.9rem] w-[2.9rem] shrink-0" onClick={() => now.setWay(up ? 'older' : 'newer')} title={up ? t('Vers les plus récents') : t('Vers les plus anciens')} aria-label={up ? t('Vers les plus récents') : t('Vers les plus anciens')}>{up ? <ArrowUpNarrowWide size={18} /> : <ArrowDownNarrowWide size={18} />}</button>}
        </div>
        {(eps.data?.pages[0].total ?? 0) > 8 || text ? <div className="find"><ListFilter size={16} /><input className="input" value={text} onChange={e => setText(e.target.value)} placeholder={t('Chercher un épisode…')} aria-label={t('Chercher un épisode…')} /></div> : null}
      </header>
      <ul ref={list} onScroll={onScroll}>
        {eps.hasPreviousPage && <li><button type="button" className="ep-more" disabled={eps.isFetchingPreviousPage} onClick={() => void eps.fetchPreviousPage()}>{t('Plus récents')}</button></li>}
        {rows.map(({ item: i, publishedAt }) => {
          const on = i.id === item.card.id, p = i.progress, begun = !!p && !p.finished && p.percent > 0.005
          const name = itemLabel(i, { kind: 'podcast' })
          return (
            <li key={i.id} aria-current={on} data-done={!on && !!p?.finished}>
              <button type="button" className="ep-line" onClick={() => pick(i)} aria-expanded={begun && !on ? asked === i.id : undefined}>
                <span className="ep-sign">{on ? <Bars on={now.playing} /> : p?.finished ? <Check size={17} className="text-accent" /> : <Play size={15} className="fill-current" />}</span>
                <span className="min-w-0 flex-1">
                  <span className="ep-name">{name}</span>
                  <span className="ep-said">
                    {on ? <Live /> : <>
                      {publishedAt && <span>{new Date(publishedAt).toLocaleDateString(locale(), { day: 'numeric', month: 'short', year: 'numeric', ...(publishedAt.includes('T00:00:00') ? { timeZone: 'UTC' } : {}) })}</span>}
                      <span>{p?.finished ? t('Écouté') : begun ? t('{time} restantes', { time: formatHours(Math.max(0, i.duration - p.position)) }) : i.duration > 0 ? formatHours(i.duration) : ''}</span></>}
                    {!on && now.after === 'next' && now.next?.id === i.id && <b>{t('Suivant')}</b>}
                  </span>
                  {begun && !on && <span className="meter mt-1.5 block !h-[.2rem]"><span style={{ width: `${p.percent * 100}%` }} /></span>}
                </span>
              </button>
              {asked === i.id && begun && (
                <div className="ep-ask">
                  <button type="button" className="btn btn-primary h-9 text-sm" autoFocus onClick={() => start(i)}><Play size={15} />{t('Reprendre à {time}', { time: formatDuration(p.position) })}</button>
                  <button type="button" className="btn btn-ghost h-9 text-sm" onClick={() => start(i, 0)}><RotateCcw size={15} />{t('Recommencer')}</button>
                </div>
              )}
            </li>
          )
        })}
        {!eps.isLoading && rows.length === 0 && <li className="py-8 text-center text-dim">{t('Aucun résultat.')}</li>}
      </ul>
    </div>
  )
}

/** The time of the one that is on, second by second. Alone, so that nothing else is drawn again. */
export function Live({ bar }: { bar?: boolean }) {
  const { position, total, playing } = usePlayer()
  return <>
    <span className="font-semibold text-accent">{playing ? t('En cours de lecture') : t('En pause|read')}</span>
    <span className="tabular-nums">{formatDuration(position)} / {formatDuration(total)}</span>
    {bar && <span className="meter w-full max-w-md"><span style={{ width: `${total ? position / total * 100 : 0}%` }} /></span>}
  </>
}
