import { useQuery } from '@tanstack/react-query'
import { Pause, Play, StepForward } from 'lucide-react'
import { useState, type ReactNode } from 'react'
import { api, formatDuration, formatHours, img, itemLabel, type ItemCard, type ItemDetail, type SeriesDetail } from '../api'
import { EpisodeList } from '../components/Episodes'
import { locale, t, tn } from '../i18n'
import { AfterToggle, Bars } from '../player/EpisodeMenu'
import { playItem, useNow, usePlayer } from '../player/Player'

// The page of a podcast: what is on, or what to listen to; its episodes; and on the side what it is about.

const day = (d: string | null | undefined) => (d ? new Date(d).toLocaleDateString(locale(), { day: 'numeric', month: 'long', year: 'numeric', ...(d.includes('T00:00:00') ? { timeZone: 'UTC' } : {}) }) : null)

/** The one to listen to now: the one that is on, the one that was begun, or the last one that came out and was not heard. */
function pickOf(s: SeriesDetail): { i: ItemCard; why: string } | null {
  const begun = s.items.filter(i => i.progress && !i.progress.finished && i.progress.percent > 0.005).sort((a, b) => (b.progress!.updatedAt ?? '').localeCompare(a.progress!.updatedAt ?? ''))[0]
  if (begun) return { i: begun, why: t('À reprendre') }
  const fresh = s.items.find(i => !i.progress?.finished)
  return fresh ? { i: fresh, why: fresh.id === s.items[0].id ? t('Le dernier épisode') : t('À écouter ensuite') } : s.items[0] ? { i: s.items[0], why: t('Tout est écouté') } : null
}

/** A wide card that lives with the player. */
export function OnAir({ s }: { s: SeriesDetail }) {
  const now = useNow()
  const mine = now.item?.card.seriesId === s.id ? now.item : null
  const picked = pickOf(s)
  const i = mine?.card ?? picked?.i
  const more = useQuery({ queryKey: ['item', i?.id], queryFn: () => api.get<ItemDetail>(`api/items/${i!.id}`), enabled: !!i, staleTime: 60_000 }).data
  if (!i) return null
  const name = itemLabel(i, { kind: 'podcast' }), cover = i.cover ?? s.cover
  const go = () => (mine ? now.toggle() : void playItem(now, i.id))
  const left = i.progress && !i.progress.finished && i.progress.percent > 0.005 ? t('{time} restantes', { time: formatHours(Math.max(0, i.duration - i.progress.position)) }) : i.duration > 0 ? formatHours(i.duration) : null
  return (
    <section className="onair" data-on={!!mine && now.playing} aria-label={mine ? t('En cours de lecture') : picked!.why}>
      {cover && <div className="onair-wash" aria-hidden><img src={img(cover, 200)} alt="" /></div>}
      {cover && <img src={img(cover, 400)} alt="" className="onair-art" />}
      <div className="min-w-0 flex-1">
        <p className="onair-why">{mine ? <><Bars on={now.playing} />{now.playing ? t('En cours de lecture') : t('En pause|read')}</> : picked!.why}</p>
        <h2 className="line-clamp-2">{name}</h2>
        {mine ? <Seek /> : <p className="onair-said">{[day(more?.publishedAt), left].filter(Boolean).join(', ')}</p>}
        {!mine && more?.summary && !more.seriesSummary && <p className="onair-text">{more.summary}</p>}
        {mine && <div className="onair-next">{now.after === 'next' && now.next ? <button type="button" onClick={() => void playItem(now, now.next!.id)}><StepForward size={15} /><span>{t('Ensuite')}</span><b>{itemLabel(now.next, { kind: 'podcast' })}</b></button> : <span>{now.after === 'next' ? t('C\'est le dernier à écouter.') : t('S\'arrête après cet épisode')}</span>}<AfterToggle className="onair-after" /></div>}
      </div>
      <button type="button" className="onair-go" onClick={go} title={mine && now.playing ? t('Pause') : t('Écouter')} aria-label={`${mine && now.playing ? t('Pause') : t('Écouter')} : ${name}`}>{mine && now.playing ? <Pause size={30} className="fill-current" /> : <Play size={30} className="ms-1 fill-current" />}</button>
    </section>
  )
}
/** The line of time of the one that is on. */
function Seek() {
  const p = usePlayer()
  return (
    <div className="onair-time" dir="ltr">
      <span>{formatDuration(p.position)}</span>
      <input type="range" className="slider" min={0} max={p.total || 1} step={1} value={p.position} aria-label={t('Position')} style={{ ['--fill' as string]: `${p.total ? p.position / p.total * 100 : 0}%` }} onChange={e => p.seek(parseFloat(e.target.value))} />
      <span>-{formatDuration(Math.max(0, p.total - p.position))}</span>
    </div>
  )
}

/** Episodes first; the rest one press away, so that it is not at the end of five hundred episodes. */
export function ShowBody({ s, aside, about, onPlay }: { s: SeriesDetail; aside: ReactNode; about: ReactNode; onPlay: (i: ItemCard) => void }) {
  const [tab, setTab] = useState<'episodes' | 'about'>('episodes')
  const heard = s.items.filter(i => i.progress?.finished), hours = heard.reduce((n, i) => n + i.duration, 0)
  return (
    <>
      <OnAir s={s} />
      <div className="mb-6 mt-9 flex flex-wrap items-center gap-x-6 gap-y-3">
        <div className="segments" role="tablist">
          <button role="tab" aria-selected={tab === 'episodes'} onClick={() => setTab('episodes')}>{t('Épisodes')}</button>
          <button role="tab" aria-selected={tab === 'about'} onClick={() => setTab('about')}>{t('À propos')}</button>
        </div>
        {heard.length > 0 && <p className="text-[.95rem] text-dim">{tn('{n} épisode écouté', '{n} épisodes écoutés', heard.length)}{hours > 1800 && `, ${formatHours(hours)}`}</p>}
      </div>
      {tab === 'episodes' ? (
        <div className={`grid grid-cols-[minmax(0,1fr)] items-start gap-x-10 gap-y-8 ${aside ? 'xl:grid-cols-[minmax(0,1fr)_21rem]' : ''}`}>
          <EpisodeList key={s.id} s={s} title={t('Épisodes')} onPlay={onPlay} />
          {aside && <aside className="hidden space-y-7 xl:block">{aside}</aside>}
        </div>
      ) : about}
    </>
  )
}
