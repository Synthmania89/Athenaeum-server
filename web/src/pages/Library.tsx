import { Owl } from '../components/Logo'
import { useQuery } from '@tanstack/react-query'
import { Link, useParams } from '@tanstack/react-router'
import { useWindowVirtualizer } from '@tanstack/react-virtual'
import { ArrowDownAZ, ArrowUpZA, Feather, ListFilter } from 'lucide-react'
import { useDeferredValue, useEffect, useLayoutEffect, useMemo, useRef, useState } from 'react'
import { api, isSquare, kindLabel, type DrawnType, type LibraryKind, type PagedSeries } from '../api'
import { useCardSize } from '../cardSize'
import { SeriesPoster, seriesInfo, useVisible } from '../components/Cards'
import { ExtLibraryButtons } from '../components/ExtSlots'
import { kindIcon, useLibraries } from '../components/Layout'
import { Spinner } from '../components/Modal'
import { SubscribeButton, WaitingShows } from '../podcasts/Podcasts'
import { t, tn } from '../i18n'

const SORTS = [['name', 'Nom'], ['added', 'Date d\u2019ajout'], ['updated', 'Dernier ajout'], ['released', 'Dernière sortie'], ['year', 'Année'], ['count', 'Nombre de tomes'], ['random', 'Aléatoire']] as const
const TYPE_NAMES: Record<DrawnType, string> = { manga: 'Mangas', manhwa: 'Manhwas', manhua: 'Manhuas' }
const LETTERS = ['#', ...'ABCDEFGHIJKLMNOPQRSTUVWXYZ']

/** The whole library in one request, drawn with a virtual grid: thousands of series scroll smoothly. */
export function LibraryPage() {
  const { id } = useParams({ strict: false }) as { id: string }
  const libs = useLibraries()
  const lib = libs.data?.find(l => l.library.id === Number(id))?.library
  const [sort, setSort] = useState(() => sessionStorage.getItem(`ath.sort.${id}`) ?? 'name')
  // Dates and numbers begin with the last ones, names with A.
  const [dir, setDir] = useState<'asc' | 'desc'>(() => (['name', 'random'].includes(sort) ? 'asc' : 'desc'))
  const [letter, setLetter] = useState<string | null>(null)
  const [filter, setFilter] = useState('')
  const q = useDeferredValue(filter)
  const [type, setType] = useState<DrawnType | null>(null)
  useEffect(() => setType(null), [id])
  useEffect(() => { sessionStorage.setItem(`ath.sort.${id}`, sort) }, [id, sort])

  const params = new URLSearchParams({ sort, dir, limit: '0' })
  if (q.trim()) params.set('q', q.trim())
  if (letter) params.set('letter', letter)
  const visible = useVisible()
  const { data, isLoading } = useQuery({
    queryKey: ['series-list', id, sort, dir, letter, q],
    queryFn: () => api.get<PagedSeries>(`api/libraries/${id}/series?${params}`),
    placeholderData: prev => prev,
    staleTime: 30_000,
  })
  const square = lib ? isSquare(lib.kind) : false
  // Manga, manhwa and manhua share a library: one button for each type it holds.
  const all = data?.items ?? []
  // In a manga library, what no source knows is taken for a manga.
  const originOf = (s: PagedSeries['items'][number]) => s.origin ?? (lib?.kind === 'manga' ? 'manga' : null)
  const types = (['manga', 'manhwa', 'manhua'] as const).map(k => ({ k, n: all.filter(s => originOf(s) === k).length })).filter(x => x.n > 0)
  const items = all.filter(s => (type == null || originOf(s) === type) && visible(seriesInfo(s, 'library')))

  const Icon = lib ? kindIcon(lib.kind) : null
  return (
    <div className="page max-w-[1900px]">
      <div className="mb-5 flex flex-wrap items-center gap-x-3 gap-y-4">
        <div className="me-auto flex items-center gap-4">
          {Icon && <span className="grid h-14 w-14 shrink-0 place-items-center rounded-2xl bg-accent-soft text-accent"><Icon size={27} /></span>}
          <div>
            <h1 className="page-title">{lib?.name ?? '…'}</h1>
            <div className="mt-0.5 text-[.95rem] text-dim">{lib && lib.name !== kindLabel(lib.kind) && <span className="me-2.5">{kindLabel(lib.kind)}</span>}{data ? tn('{n} série', '{n} séries', data.total) : '\u00a0'}</div>
          </div>
        </div>
        {lib && <ExtLibraryButtons library={lib} />}
        {lib?.kind === 'podcast' && <SubscribeButton library={lib.id} />}
        {(lib?.kind === 'book' || lib?.kind === 'audiobook') && <Link to="/people" className="btn btn-ghost h-[2.35rem]"><Feather size={16} />{t('Auteurs et narrateurs')}</Link>}
        <div className="flex w-full gap-2 sm:w-auto">
          <div className="find min-w-0 flex-1 sm:w-60 sm:flex-none"><ListFilter size={16} /><input className="input" placeholder={t('Filtrer…')} aria-label={t('Filtrer…')} value={filter} onChange={e => setFilter(e.target.value)} /></div>
          <select className="input h-[2.35rem] w-36 shrink-0 rounded-full text-[.9rem] sm:w-44" value={sort} onChange={e => { setSort(e.target.value); setDir(['name', 'random'].includes(e.target.value) ? 'asc' : 'desc') }} aria-label={t('Ordre')}>
            {SORTS.map(([v, l]) => <option key={v} value={v}>{t(l)}</option>)}
          </select>
          <button className="btn btn-ghost btn-icon h-[2.35rem] w-[2.35rem] shrink-0" onClick={() => setDir(d => (d === 'asc' ? 'desc' : 'asc'))} title={t('Ordre')} aria-label={t('Ordre')}>{dir === 'asc' ? <ArrowDownAZ size={18} /> : <ArrowUpZA size={18} />}</button>
        </div>
      </div>
      {/* The alphabet is written from left to right in every language of the interface. */}
      <div dir="ltr" className="letters mb-7">
        <button aria-pressed={letter == null} onClick={() => setLetter(null)}>{t('Tout')}</button>
        {LETTERS.map(l => <button key={l} aria-pressed={letter === l} onClick={() => setLetter(letter === l ? null : l)}>{l}</button>)}
      </div>
      {(types.length > 1 || type) && (
        <div className="-mt-3 mb-6 flex flex-wrap gap-2">
          <button className={`chip ${type == null ? 'chip-accent' : ''}`} aria-pressed={type == null} onClick={() => setType(null)}>{t('Tout')}</button>
          {types.map(x => <button key={x.k} className={`chip ${type === x.k ? 'chip-accent' : ''}`} aria-pressed={type === x.k} onClick={() => setType(type === x.k ? null : x.k)}>{t(TYPE_NAMES[x.k])}<span className="ms-1.5 opacity-60">{x.n}</span></button>)}
        </div>
      )}
      {lib?.kind === 'podcast' && <WaitingShows library={lib.id} />}
      {isLoading && !data ? <Spinner /> : <VirtualGrid items={items} square={square} kind={lib?.kind} />}
    </div>
  )
}

function VirtualGrid({ items, square, kind }: { items: PagedSeries['items']; square: boolean; kind?: LibraryKind }) {
  const box = useRef<HTMLDivElement>(null)
  const [width, setWidth] = useState(1200)
  const [offset, setOffset] = useState(0)
  useLayoutEffect(() => {
    const el = box.current
    if (!el) return
    const ro = new ResizeObserver(() => { setWidth(el.clientWidth); setOffset(el.getBoundingClientRect().top + window.scrollY) })
    ro.observe(el)
    return () => ro.disconnect()
  }, [])
  const cardW = (width < 640 ? (square ? 168 : 144) : square ? 184 : 164) * useCardSize()
  const gap = width < 640 ? 14 : 20
  const cols = Math.max(1, Math.floor((width + gap) / (cardW + gap)))
  // The posters fill the row, so they are a little wider than asked.
  const real = (width - gap * (cols - 1)) / cols
  const rowH = (square ? real : real * 1.5) + 52
  const rows = useMemo(() => Math.ceil(items.length / cols), [items.length, cols])
  // The name of a trilogy, the volume and the title take three lines.
  const tall = (r: number) => items.slice(r * cols, r * cols + cols).some(s => s.only)
  const v = useWindowVirtualizer({ count: rows, estimateSize: r => rowH + gap + (tall(r) ? 42 : 0), overscan: 4, scrollMargin: offset })
  useEffect(() => { v.measure() }, [rowH, v, items, cols])

  if (items.length === 0) return <div className="py-14 text-center text-dim"><Owl pose={square ? 'listening' : 'searching'} size={220} className="mb-3" />{t('Aucune série.')}</div>
  return (
    <div ref={box} className="relative pb-10" style={{ height: v.getTotalSize() }}>
      {v.getVirtualItems().map(r => (
        <div key={r.key} className="absolute inset-x-0 grid" style={{ transform: `translateY(${r.start - offset}px)`, gridTemplateColumns: `repeat(${cols}, minmax(0, 1fr))`, gap }}>
          {items.slice(r.index * cols, r.index * cols + cols).map(s => (
            <div key={s.id} className="[&>a]:w-full"><SeriesPoster s={s} square={square} kind={kind} /></div>
          ))}
        </div>
      ))}
    </div>
  )
}
