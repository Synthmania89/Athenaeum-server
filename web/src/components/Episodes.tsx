import { keepPreviousData, useInfiniteQuery } from '@tanstack/react-query'
import { Link } from '@tanstack/react-router'
import { Check, ListFilter, Pause, Play, Star } from 'lucide-react'
import { useDeferredValue, useEffect, useRef, useState } from 'react'
import { api, formatHours, itemLabel, type Episode, type ItemCard, type SeriesDetail } from '../api'
import { ext, useExt } from '../ext'
import { locale, t } from '../i18n'
import { CardActions, CardBadges, itemInfo } from './Cards'
import { Img } from './Img'
import { Bars, Live } from '../player/EpisodeMenu'
import { useNow } from '../player/Player'
import { Portrait } from './People'

const STEP = 30
type Show = 'all' | 'new' | 'started' | 'done'
const SHOWS: [Show, string][] = [['all', 'Tous'], ['new', 'À écouter'], ['started', 'Commencés'], ['done', 'Écoutés']]
const is = (i: ItemCard, show: Show) => show === 'all' || (show === 'done' ? !!i.progress?.finished : show === 'started' ? !i.progress?.finished && (i.progress?.percent ?? 0) > 0 : !i.progress || (!i.progress.finished && i.progress.percent === 0))

/**
 * The episodes of a show, one under the other: the picture on the side, and the title, the day, the rating, what it is about and who speaks next to it.
 * The words come some at a time, as the page goes down; until then, or without a connection, the titles that are known already.
 */
export function EpisodeList({ s, title, onPlay }: { s: SeriesDetail; title: string; onPlay: (i: ItemCard) => void }) {
  const [text, setText] = useState('')
  const [order, setOrder] = useState<'newest' | 'oldest'>('newest')
  const [show, setShow] = useState<Show>('all')
  const q = useDeferredValue(text.trim())
  const list = useInfiniteQuery({
    queryKey: ['series', s.id, 'episodes', q, order, show], initialPageParam: 0, placeholderData: keepPreviousData,
    queryFn: ({ pageParam }) => api.get<{ total: number; items: Episode[] }>(`api/series/${s.id}/episodes?limit=${STEP}&offset=${pageParam}&order=${order}&show=${show}&q=${encodeURIComponent(q)}`),
    getNextPageParam: (last, all) => { const n = all.reduce((sum, p) => sum + p.items.length, 0); return last.items.length > 0 && n < last.total ? n : undefined },
  })
  const { hasNextPage, isFetchingNextPage, fetchNextPage } = list
  const end = useRef<HTMLDivElement>(null)
  useEffect(() => {
    if (!end.current || !hasNextPage || isFetchingNextPage) return
    const o = new IntersectionObserver(seen => { if (seen.some(e => e.isIntersecting)) void fetchNextPage() }, { rootMargin: '900px' })
    o.observe(end.current)
    return () => o.disconnect()
  }, [hasNextPage, isFetchingNextPage, fetchNextPage])

  const bare = (i: ItemCard): Episode => ({ item: i, summary: null, publishedAt: null, rating: null, people: [] })
  const known = order === 'newest' ? s.items : [...s.items].reverse()
  const rows = list.data?.pages.flatMap(p => p.items) ?? known.filter(i => is(i, show) && itemLabel(i, { kind: 'podcast' }).toLowerCase().includes(q.toLowerCase())).slice(0, list.isError ? undefined : STEP).map(bare)
  const total = list.data?.pages[0].total ?? s.items.length
  return (
    <section>
      <div className="mb-5 flex flex-wrap items-center gap-x-4 gap-y-3">
        <h2 className="sect-title sm:me-2">{title}<small>{total}</small></h2>
        {s.items.length > 3 && <div className="flex flex-wrap gap-1.5 sm:me-auto" role="tablist" aria-label={t('Montrer')}>{SHOWS.filter(([k]) => k === 'all' || k === show || s.items.some(i => is(i, k))).map(([k, name]) => <button key={k} role="tab" aria-selected={show === k} className={`chip h-8 px-3.5 text-[.86rem] ${show === k ? 'chip-accent' : ''}`} onClick={() => setShow(k)}>{t(name)}</button>)}</div>}
        {s.items.length > 8 && <div className="flex w-full gap-2 sm:w-auto">
          <div className="find min-w-0 flex-1 sm:w-56 sm:flex-none"><ListFilter size={16} /><input className="input" placeholder={t('Filtrer…')} aria-label={t('Filtrer…')} value={text} onChange={e => setText(e.target.value)} /></div>
          <select className="input h-[2.35rem] w-44 shrink-0 rounded-full text-[.9rem] sm:w-52" aria-label={t('Ordre')} value={order} onChange={e => setOrder(e.target.value as 'newest' | 'oldest')}>
            <option value="newest">{t('Les plus récents d\'abord')}</option><option value="oldest">{t('Les plus anciens d\'abord')}</option>
          </select>
        </div>}
      </div>
      {rows.length === 0 ? <p className="py-6 text-dim">{q ? t('Aucun résultat.') : t('Aucun épisode ici.')}</p> : <ul className={`episodes surface ${rows.filter(e => filmed(e.item)).length * 2 > rows.length ? 'episodes-film' : ''}`}>{rows.map(e => <EpisodeRow key={e.item.id} e={e} s={s} onPlay={onPlay} />)}</ul>}
      <div ref={end} aria-hidden />
    </section>
  )
}

/** Its picture is that of a video: wider than high. */
const filmed = (i: ItemCard) => i.cover != null && i.aspect > 1.3

/** `named`: with the name of its show, in a list of several. */
export function EpisodeRow({ e, s, onPlay, named }: { e: Episode; s: Pick<SeriesDetail, 'id' | 'name' | 'kind' | 'cover' | 'blurhash' | 'rating'>; onPlay: (i: ItemCard) => void; named?: boolean }) {
  useExt()
  const i = e.item
  const now = useNow()
  // What the player really does, and not what the list remembers.
  const on = now.item?.card.id === i.id, next = !on && now.after === 'next' && now.next?.id === i.id
  const name = itemLabel(i, { kind: 'podcast' })
  const pct = i.progress?.finished ? 1 : i.progress?.percent ?? 0
  const info = itemInfo(i, 'series', s.kind, s.name)
  const to = { to: '/item/$id', params: { id: String(i.id) } } as const
  // Few episodes are rated by themselves: the others have the opinion that people have of the show.
  const rating = e.rating ?? s.rating
  const invited = e.people.some(p => p.role === 'guest')
  const date = e.publishedAt ? new Date(e.publishedAt).toLocaleDateString(locale(), { day: 'numeric', month: 'short', year: 'numeric', ...(e.publishedAt.includes('T00:00:00') ? { timeZone: 'UTC' } : {}) }) : i.year
  return (
    <li className={`episode ${filmed(i) ? 'episode-wide' : ''} ${on ? 'episode-on' : i.progress?.finished ? 'episode-done' : ''}`} aria-current={on}>
      <Link {...to} className="card episode-card" tabIndex={-1}>
        <div className={`card-img ${filmed(i) ? 'aspect-video' : 'aspect-square'}`}>
          <Img k={i.cover ?? s.cover} hash={i.blurhash ?? s.blurhash} width={400} title={name} className="h-full w-full" />
          <CardBadges info={info} />
          <CardActions info={info} />
          {!ext.hideBuiltInBadges() && i.progress?.finished && <span className="absolute start-1.5 top-1.5 z-[2] grid h-6 w-6 place-items-center rounded-full bg-accent text-on-accent shadow"><Check size={14} strokeWidth={3} /></span>}
          {on && <span className="episode-live"><Bars on={now.playing} /></span>}
          {!on && pct > 0 && pct < 1 && <div className="progress-track absolute inset-x-0 bottom-0"><div className="progress-bar" style={{ width: `${pct * 100}%` }} /></div>}
        </div>
      </Link>
      <div className="min-w-0">
        <h3 className="text-[1.05rem] font-bold leading-snug sm:text-[1.15rem]"><Link {...to} className="hover:text-accent line-clamp-2">{name}</Link></h3>
        <div className="mt-1 flex flex-wrap items-center gap-x-3 gap-y-0.5 text-[.88rem] text-dim">
          {named && <Link to="/series/$id" params={{ id: String(s.id) }} className="font-semibold text-accent hover:underline">{s.name}</Link>}
          {date && <span>{date}</span>}
          {on ? <Live bar /> : i.progress?.finished ? <span>{t('Écouté')}</span> : i.duration > 0 && <span>{pct > 0 && pct < 1 ? t('{time} restantes', { time: formatHours(Math.max(0, i.duration - (i.progress?.position ?? 0))) })   : formatHours(i.duration)}</span>}
          {next && <span className="font-semibold text-accent">{t('Suivant')}</span>}
          {rating != null && <span className="flex items-center gap-1 font-semibold text-fg" title={e.rating == null ? t('Note du podcast') : t('Note de l\'épisode')}><Star size={14} className={`text-accent ${e.rating == null ? '' : 'fill-current'}`} />{rating.toFixed(1)}</span>}
        </div>
        {e.summary && <p className="mt-2 line-clamp-2 max-w-[95ch] text-[.93rem] leading-relaxed text-dim sm:line-clamp-3">{e.summary}</p>}
        {e.people.length > 0 && (
          <div className="mt-2.5 flex flex-wrap items-center gap-x-4 gap-y-1.5 text-[.88rem] font-semibold">
            {e.people.slice(0, 6).map(p => {
              const face = <><Portrait name={p.name} k={p.portrait} hash={p.blurhash} size={26} />{p.name}</>
              // Who receives is the same everywhere: on a phone, the guests are enough.
              const look = `items-center gap-2 ${p.role === 'host' && invited ? 'hidden sm:flex' : 'flex'}`
              return p.id == null ? <span key={p.name} className={look}>{face}</span>
                : <Link key={p.id} to="/person/$id" params={{ id: String(p.id) }} className={`${look} hover:text-accent`}>{face}</Link>
            })}
            {e.people.length > 6 && <span className="text-dim">+{e.people.length - 6}</span>}
          </div>
        )}
      </div>
      <button className="episode-play" title={on && now.playing ? t('Pause') : t('Écouter')} aria-label={`${on && now.playing ? t('Pause') : t('Écouter')} : ${name}`} onClick={() => (on ? now.toggle() : onPlay(i))}>{on && now.playing ? <Pause size={18} className="fill-current" /> : <Play size={18} className="ms-0.5 fill-current" />}</button>
    </li>
  )
}
