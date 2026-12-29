import { Owl } from '../components/Logo'
import { useInfiniteQuery, useQuery } from '@tanstack/react-query'
import { useParams } from '@tanstack/react-router'
import { useWindowVirtualizer } from '@tanstack/react-virtual'
import { ArrowDownAZ, ArrowUpZA, Brush, Building2, Feather, LayoutGrid, Layers, Library as Shelves3, ListFilter, SlidersHorizontal, SquareLibrary, type LucideIcon } from 'lucide-react'
import { useCallback, useDeferredValue, useEffect, useLayoutEffect, useMemo, useRef, useState } from 'react'
import { api, isSquare, kindLabel, type DrawnType, type Library, type LibraryKind, type PagedSeries, type ShelfBlock, type ShelfPart, type Shelves, type Way } from '../api'
import { useMe } from '../auth'
import { useCardSize } from '../cardSize'
import { Atmosphere } from '../components/Atmosphere'
import { ContinueCard, SeriesPoster, seriesInfo, useVisible } from '../components/Cards'
import { ExtLibraryButtons } from '../components/ExtSlots'
import { kindIcon, useLibraries } from '../components/Layout'
import { Spinner } from '../components/Modal'
import { Row } from '../components/Row'
import { Cases, OnShelf, partLabel } from '../components/Shelf'
import { MakerDialog, ViewDialog } from '../components/ShelfDialogs'
import { SubscribeButton, WaitingShows } from '../podcasts/Podcasts'
import { savePref } from '../userPrefs'
import { t, tn } from '../i18n'

const SORTS = [['name', 'Nom'], ['added', 'Date d\u2019ajout'], ['updated', 'Dernier ajout'], ['released', 'Dernière sortie'], ['year', 'Année'], ['count', 'Nombre de tomes'], ['random', 'Aléatoire']] as const
const SHELF_SORTS = [['name', 'Nom'], ['added', 'Dernier ajout'], ['year', 'Année'], ['count', 'Nombre de livres']] as const
const TYPE_NAMES: Record<DrawnType, string> = { manga: 'Mangas', manhwa: 'Manhwas', manhua: 'Manhuas' }
const LETTERS = ['#', ...'ABCDEFGHIJKLMNOPQRSTUVWXYZ']
const WAYS: Record<Way, [string, LucideIcon]> = { author: ['Auteurs', Feather], artist: ['Artistes', Brush], studio: ['Studios', Building2], series: ['Séries', Layers], collection: ['Collections', SquareLibrary] }
const saved = (key: string) => { try { return localStorage.getItem(key) } catch { return null } }

/** A library: as shelves, by author, series, studio or collection; or as a grid. The administrator says which comes first, and everybody turns it as they like. */
export function LibraryPage() {
  const { id } = useParams({ strict: false }) as { id: string }
  const libs = useLibraries()
  const lib = libs.data?.find(l => l.library.id === Number(id))?.library
  // One library is not the other: nothing of the page before stays.
  return <LibraryView key={id} id={id} lib={lib} />
}

function LibraryView({ id, lib }: { id: string; lib?: Library }) {
  const me = useMe()
  const [mode, setMode] = useState(() => saved(`ath.view.${id}`) as 'grid' | 'shelves' | null)
  const [by, setBy] = useState(() => saved(`ath.by.${id}`) as Way | null)
  const [filter, setFilter] = useState('')
  const q = useDeferredValue(filter.trim())
  const [letter, setLetter] = useState<string | null>(null)
  const [seen, setSeen] = useState<string | null>(null)
  const [arrange, setArrange] = useState(false)
  const [shelfSort, setShelfSort] = useState(() => sessionStorage.getItem(`ath.shelves.sort.${id}`) ?? 'name')
  const [sort, setSort] = useState(() => sessionStorage.getItem(`ath.sort.${id}`) ?? 'name')
  // Dates and numbers begin with the last ones, names with A.
  const [dir, setDir] = useState<'asc' | 'desc'>(() => (['name', 'random'].includes(sort) ? 'asc' : 'desc'))
  useEffect(() => { sessionStorage.setItem(`ath.sort.${id}`, sort); sessionStorage.setItem(`ath.shelves.sort.${id}`, shelfSort) }, [id, sort, shelfSort])
  // The first page says what the administrator chose, and which ways this library has.
  const first = useQuery({ queryKey: ['shelves', id, 'first'], queryFn: () => api.get<Shelves>(`api/libraries/${id}/shelves?limit=1${by ? `&by=${by}` : ''}`), staleTime: 60_000 })
  const now = mode ?? first.data?.mode ?? null
  const way = by && first.data?.ways.includes(by) ? by : first.data?.by ?? null
  const turn = (m: 'grid' | 'shelves') => { setMode(m); savePref(`ath.view.${id}`, m); setLetter(null) }
  const order = (w: Way) => { setBy(w); savePref(`ath.by.${id}`, w); setLetter(null); if (now !== 'shelves') turn('shelves') }

  const Icon = lib ? kindIcon(lib.kind, lib.category) : null
  const total = lib ? lib.itemCount : null
  return (
    <div className="page max-w-[1900px] !px-0">
      {first.data?.backdrop !== false && <Atmosphere k={seen ?? lib?.cover} />}
      <div className="mb-5 flex flex-wrap items-center gap-x-3 gap-y-4 px-4 sm:px-8">
        <div className="me-auto flex items-center gap-4">
          {Icon && <span className="grid h-14 w-14 shrink-0 place-items-center rounded-2xl bg-accent-soft text-accent"><Icon size={27} /></span>}
          <div>
            <h1 className="page-title">{lib?.name ?? '…'}</h1>
            <div className="mt-0.5 text-[.95rem] text-dim">{lib && lib.name !== kindLabel(lib.kind, lib.category) && <span className="me-2.5">{kindLabel(lib.kind, lib.category)}</span>}{total != null ? lib!.kind === 'podcast' ? tn('{n} émission', '{n} émissions', lib!.seriesCount) : lib!.kind === 'comic' || lib!.kind === 'manga' ? tn('{n} tome', '{n} tomes', total) : tn('{n} livre', '{n} livres', total) : '\u00a0'}</div>
          </div>
        </div>
        {lib && <ExtLibraryButtons library={{ ...lib, collections: first.data?.ways.includes('collection') }} />}
        {lib?.kind === 'podcast' && <SubscribeButton library={lib.id} />}
        {me.isAdmin && now && <button className="btn btn-ghost h-[2.35rem]" onClick={() => setArrange(true)}><SlidersHorizontal size={16} />{t('Présentation')}</button>}
      </div>
      <div className="mb-6 flex flex-wrap items-center gap-3 px-4 sm:px-8">
        {now && (
          <div className="segments" role="tablist" aria-label={t('Affichage')}>
            {(first.data?.ways ?? []).map(w => { const [name, I] = WAYS[w]; return <button key={w} role="tab" aria-selected={now === 'shelves' && way === w} onClick={() => order(w)}><I size={16} />{t(name)}</button> })}
            {(first.data?.ways.length ?? 0) === 0 && <button role="tab" aria-selected={now === 'shelves'} onClick={() => turn('shelves')}><Shelves3 size={16} />{t('Étagères')}</button>}
            <button role="tab" aria-selected={now === 'grid'} onClick={() => turn('grid')}><LayoutGrid size={16} />{t('Grille')}</button>
          </div>
        )}
        <div className="ms-auto flex w-full min-w-0 gap-2 sm:w-auto">
          <div className="find min-w-0 flex-1 sm:w-56 sm:flex-none"><ListFilter size={16} /><input className="input" placeholder={t('Filtrer…')} aria-label={t('Filtrer…')} value={filter} onChange={e => setFilter(e.target.value)} /></div>
          {now === 'shelves' && (
            <select className="input h-[2.35rem] w-40 shrink-0 rounded-full text-[.9rem]" value={shelfSort} onChange={e => setShelfSort(e.target.value)} aria-label={t('Ordre')}>
              {SHELF_SORTS.map(([v, l]) => <option key={v} value={v}>{t(l)}</option>)}
            </select>
          )}
          {now === 'grid' && <>
            <select className="input h-[2.35rem] w-40 shrink-0 rounded-full text-[.9rem]" value={sort} onChange={e => { setSort(e.target.value); setDir(['name', 'random'].includes(e.target.value) ? 'asc' : 'desc') }} aria-label={t('Ordre')}>
              {SORTS.map(([v, l]) => <option key={v} value={v}>{t(l)}</option>)}
            </select>
            <button className="btn btn-ghost btn-icon h-[2.35rem] w-[2.35rem] shrink-0" onClick={() => setDir(d => (d === 'asc' ? 'desc' : 'asc'))} title={t('Ordre')} aria-label={t('Ordre')}>{dir === 'asc' ? <ArrowDownAZ size={18} /> : <ArrowUpZA size={18} />}</button>
          </>}
        </div>
      </div>
      {now === 'grid' && <Grid id={id} lib={lib} sort={sort} dir={dir} q={q} letter={letter} setLetter={setLetter} />}
      {now === 'shelves' && way && <ByShelf key={way} id={id} lib={lib} by={way} sort={shelfSort} q={q} letter={letter} setLetter={setLetter} onSeen={setSeen} />}
      {!now && (first.isError ? <p className="py-20 text-center text-dim">{t('Page introuvable.')}</p> : <Spinner />)}
      {arrange && <ViewDialog id={Number(id)} onClose={() => setArrange(false)} />}
    </div>
  )
}

/** The alphabet is written from left to right in every language of the interface. */
function Letters({ letter, set }: { letter: string | null; set: (l: string | null) => void }) {
  return (
    <div dir="ltr" className="letters mb-7">
      <button aria-pressed={letter == null} onClick={() => set(null)}>{t('Tout')}</button>
      {LETTERS.map(l => <button key={l} aria-pressed={letter === l} onClick={() => set(letter === l ? null : l)}>{l}</button>)}
    </div>
  )
}

// ------------------------------------------------------------------ shelves

const STEP = 10

function ByShelf({ id, lib, by, sort, q, letter, setLetter, onSeen }: { id: string; sort: string; lib?: Library; by: Way; q: string; letter: string | null; setLetter: (l: string | null) => void; onSeen: (k: string | null) => void }) {
  const me = useMe()
  const kind = lib?.kind ?? 'book'
  const [maker, setMaker] = useState<ShelfBlock | null>(null)
  const list = useInfiniteQuery({
    queryKey: ['shelves', id, by, sort, letter, q], initialPageParam: 0, staleTime: 30_000,
    queryFn: ({ pageParam }) => api.get<Shelves>(`api/libraries/${id}/shelves?${new URLSearchParams({ by, sort, offset: String(pageParam), limit: String(STEP), ...(q ? { q } : {}), ...(letter ? { letter } : {}) })}`),
    getNextPageParam: (last, all) => { const n = all.length * STEP; return last.blocks.length > 0 && n < last.total ? n : undefined },
  })
  const { hasNextPage, isFetchingNextPage, fetchNextPage } = list
  const end = useRef<HTMLDivElement>(null)
  useEffect(() => {
    if (!end.current || !hasNextPage || isFetchingNextPage) return
    const o = new IntersectionObserver(x => { if (x.some(e => e.isIntersecting)) void fetchNextPage() }, { rootMargin: '1400px' })
    o.observe(end.current)
    return () => o.disconnect()
  }, [hasNextPage, isFetchingNextPage, fetchNextPage])
  const pages = list.data?.pages ?? [], head = pages[0]
  const seen = useCallback((b: ShelfBlock) => onSeen(b.backdrop ?? b.cover), [onSeen])
  const blocks = pages.flatMap(p => p.blocks)
  // Before anything was looked at: the first one there is.
  const lead = blocks[0]?.backdrop ?? head?.top?.[0]?.cards.map(c => c.series?.cover ?? c.book?.item.cover).find(Boolean) ?? blocks[0]?.cover ?? null
  useEffect(() => { if (lead) onSeen(lead) }, [lead, onSeen])
  return (
    <>
      <div className="px-4 sm:px-8"><Letters letter={letter} set={setLetter} /></div>
      {head?.top?.map(p => <TopShelf key={p.key} p={p} kind={kind} />)}
      {blocks.length > 0 && <Cases items={blocks} kind={kind} rows={head!.rows} onSeen={seen} onArrange={me.isAdmin ? setMaker : undefined} />}
      {list.isLoading || isFetchingNextPage ? <Spinner /> : blocks.length === 0 && <div className="py-14 text-center text-dim"><Owl pose={isSquare(kind) ? 'listening' : 'searching'} size={220} className="mb-3" />{q || letter ? t('Aucun résultat.') : t('Aucun livre pour l\'instant.')}</div>}
      <div ref={end} aria-hidden />
      {maker && <MakerDialog library={Number(id)} b={maker} kind={kind} onClose={() => setMaker(null)} />}
    </>
  )
}

function TopShelf({ p, kind }: { p: ShelfPart; kind: LibraryKind }) {
  const visible = useVisible()
  const cards = p.cards.filter(c => !c.series || visible(seriesInfo(c.series, 'library')))
  if (cards.length === 0) return null
  return <Row title={partLabel(p.key, kind)}>{cards.map(c => (p.key === 'continue' && c.book ? <ContinueCard key={c.book.item.id} c={c.book} /> : <div key={c.series ? `s${c.series.id}` : `i${c.book!.item.id}`}><OnShelf c={{ ...c, hand: null }} kind={kind} /></div>))}</Row>
}

// ------------------------------------------------------------------ the grid

/** The whole library in one request, drawn with a virtual grid: thousands of series scroll smoothly. */
function Grid({ id, lib, sort, dir, q, letter, setLetter }: { id: string; sort: string; dir: 'asc' | 'desc'; lib?: Library; q: string; letter: string | null; setLetter: (l: string | null) => void }) {
  const [type, setType] = useState<DrawnType | null>(null)

  const params = new URLSearchParams({ sort, dir, limit: '0' })
  if (q) params.set('q', q)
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
  // In a manga library, what no source knows is taken for a manga; in one of manhwa, for a manhwa.
  const originOf = (s: PagedSeries['items'][number]) => s.origin ?? (lib?.kind === 'manga' ? lib.category === 'manhwa' ? 'manhwa' : 'manga' : null)
  const types = (['manga', 'manhwa', 'manhua'] as const).map(k => ({ k, n: all.filter(s => originOf(s) === k).length })).filter(x => x.n > 0)
  const items = all.filter(s => (type == null || originOf(s) === type) && visible(seriesInfo(s, 'library')))
  return (
    <div className="px-4 sm:px-8">
      <Letters letter={letter} set={setLetter} />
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
