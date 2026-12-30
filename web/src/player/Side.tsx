import { useQuery } from '@tanstack/react-query'
import { ListMusic, ListPlus, Plus, X } from 'lucide-react'
import { useMemo, useState } from 'react'
import { api, formatDuration, formatHours, img, itemLabel, type ItemDetail } from '../api'
import { Img } from '../components/Img'
import { OrderList } from '../components/OrderList'
import { t, tn } from '../i18n'
import { Chapters, PassageList, TAB_ICONS, type Chapter } from '../reader/Panel'
import { usePassages } from '../reader/passages'
import { dequeue, enqueue, queue, queued, setQueue } from './listen'
import { playItem, usePlayer } from './Player'
import { EndsAt } from './Tools'

type Tab = 'toc' | 'marks' | 'next'

/** The chapters of a recording for the list that the readers use too: how long each lasts at this speed, and which ones are behind. */
export const chaptersOf = (item: ItemDetail, rate = 1): Chapter[] => item.chapters.map((c, n) => { const end = c.end; return { key: String(n), title: c.title, depth: 0, from: c.start / (item.card.duration || 1), to: end / (item.card.duration || 1), note: formatDuration(Math.max(0, end - c.start) / rate) } })

/** A mark at the moment that is heard; a second time takes it away. */
export function useMoment(item: ItemDetail) {
  const p = usePlayer(), marks = usePassages(item.card.id), on = item.chapters.findLastIndex(c => c.start <= p.position + .5)
  const here = marks.all.find(m => m.position != null && Math.abs(m.position - p.position) < 6)
  const add = (note?: string) => { if (here && !note) void marks.remove(here.id); else if (here) void marks.change(here.id, { note }); else void marks.add({ position: Math.floor(p.position), percent: p.total ? p.position / p.total : 0, chapter: item.chapters[on]?.title, ...(note ? { note } : {}) }) }
  return { marks, here, add, on }
}

/** Beside what is on: its chapters, the moments that were marked, and what comes after it. */
export function PlayerSide({ item, className = '' }: { item: ItemDetail; className?: string }) {
  const p = usePlayer(), { marks, here, add, on } = useMoment(item), next = queue.use(), long = item.chapters.length > 1
  const [tab, setTab] = useState<Tab>(long ? 'toc' : 'next')
  const chapters = useMemo(() => chaptersOf(item, p.rate), [item, p.rate])
  const end = item.chapters[on]?.end ?? p.total
  const tabs = ([long && ['toc', 'Chapitres', TAB_ICONS.list, item.chapters.length], ['marks', 'Signets', TAB_ICONS.marks, marks.all.length], ['next', 'À suivre', ListMusic, next.length]] as ([Tab, string, typeof ListMusic, number] | false)[]).filter(x => !!x)
  return (
    <div className={`play-side ${className}`}>
      <div className="read-tabs" role="tablist">{tabs.map(([k, name, Icon, n]) => <button key={k} role="tab" aria-selected={tab === k} onClick={() => setTab(k)}><Icon size={16} /><span>{t(name)}</span>{n > 0 && <small>{n}</small>}</button>)}</div>
      {tab === 'toc' && long && <p className="play-ends"><span>{t('Ce chapitre :')} <EndsAt left={end - p.position} rate={p.rate} /></span><span>{t('Tout :')} <EndsAt left={p.total - p.position} rate={p.rate} /></span></p>}
      <div className="play-side-body">
        {tab === 'toc' && long ? <Chapters all={chapters} at={p.total ? p.position / p.total : 0} current={String(Math.max(0, on))} seconds={null} onPick={c => { p.seek(item.chapters[Number(c.key)].start); if (!p.playing) p.toggle() }} none="" />
          : tab === 'marks' ? <PassageList all={marks.all} onAdd={() => add()} added={!!here} onPick={m => { if (m.position != null) { p.seek(m.position); if (!p.playing) p.toggle() } }} onDelete={m => void marks.remove(m.id)} onNote={(m, note) => { if (m) void marks.change(m.id, { note }); else add(note) }} empty={t('Un signet garde ce moment, avec une note si vous voulez.')} />
            : <Next item={item} />}
      </div>
    </div>
  )
}

function Next({ item }: { item: ItemDetail }) {
  const all = queue.use(), player = usePlayer()
  // The next volume, one click away.
  const { data: after } = useQuery({ queryKey: ['item', item.nextId], queryFn: () => api.get<ItemDetail>(`api/items/${item.nextId}`), enabled: item.nextId != null && item.kind !== 'podcast' && !all.some(q => q.id === item.nextId), staleTime: 60_000 })
  const suggest = after && after.card.format === 'audio' && !all.some(q => q.id === after.card.id) ? after : null
  return (
    <div>
      {all.length > 0 && <div className="mb-1 flex items-center justify-between px-2 text-xs text-dim"><span>{tn('{n} à écouter', '{n} à écouter', all.length)}, {formatHours(all.reduce((n, q) => n + q.duration, 0) / player.rate)}</span><button className="font-semibold text-accent hover:underline" onClick={() => setQueue([])}>{t('Vider')}</button></div>}
      <OrderList items={all.map(q => ({ key: String(q.id), name: q.title, label: (
        <button type="button" className="flex w-full min-w-0 items-center gap-2.5 text-start" onClick={() => { dequeue(q.id); void playItem(player, q.id) }}>
          <span className="h-9 w-9 shrink-0 overflow-hidden rounded-md bg-well">{q.cover && <img src={img(q.cover, 100)} alt="" className="h-full w-full object-cover" />}</span>
          <span className="min-w-0"><b className="block truncate text-sm font-semibold">{q.title}</b><small className="block truncate text-xs text-dim">{q.by}, {formatHours(q.duration)}</small></span></button>),
        end: <button type="button" className="btn btn-icon h-8 w-8" onClick={() => dequeue(q.id)} title={t('Enlever')} aria-label={`${t('Enlever')} : ${q.title}`}><X size={15} /></button> }))} onOrder={k => setQueue(k.map(id => all.find(q => String(q.id) === id)!).filter(Boolean))} />
      {suggest && <button type="button" className="mt-2 flex w-full items-center gap-2.5 rounded-xl border border-dashed border-hair p-2 text-start hover:bg-fg/5" onClick={() => enqueue([queued(suggest.card, { series: suggest.seriesName, kind: suggest.kind, cover: suggest.seriesCover })])}>
        <span className="h-9 w-9 shrink-0 overflow-hidden rounded-md bg-well"><Img k={suggest.card.cover ?? suggest.seriesCover} width={100} className="h-full w-full" /></span><span className="min-w-0 flex-1"><small className="block text-xs text-dim">{t('Le suivant de la série')}</small><b className="block truncate text-sm font-semibold">{itemLabel(suggest.card, { series: suggest.seriesName, kind: suggest.kind })}</b></span><Plus size={17} className="text-accent" /></button>}
      {all.length === 0 && !suggest && <p className="px-3 py-3 leading-relaxed text-dim">{t('Rien pour l\'instant. Sur la page d\'un livre audio ou d\'un épisode, « Écouter ensuite » l\'ajoute ici.')}</p>}
    </div>
  )
}

/** On the page of something to listen to: after what is on, or at the end of the list. */
export function QueueButton({ item, className = 'btn btn-ghost btn-icon' }: { item: ItemDetail; className?: string }) {
  const all = queue.use(), player = usePlayer(), on = all.some(q => q.id === item.card.id)
  if (player.item?.card.id === item.card.id) return null
  const name = on ? t('Enlever de « À suivre »') : t('Écouter ensuite')
  return <button type="button" className={className} aria-pressed={on} title={name} aria-label={name} onClick={() => (on ? dequeue(item.card.id) : enqueue([queued(item.card, { series: item.seriesName, kind: item.kind, cover: item.seriesCover, alone: item.alone })]))}>{on ? <ListMusic size={18} className="text-accent" /> : <ListPlus size={18} />}</button>
}
