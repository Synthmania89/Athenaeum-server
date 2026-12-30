import { Owl } from '../components/Logo'
import { useInfiniteQuery, useQuery } from '@tanstack/react-query'
import { useParams } from '@tanstack/react-router'
import { ArrowDownAZ, ArrowUpZA, Brush, Building2, Feather, LayoutGrid, Layers, Library as Shelves3, ListFilter, Rows3, SlidersHorizontal, SquareLibrary, Table2, type LucideIcon } from 'lucide-react'
import { useCallback, useDeferredValue, useEffect, useRef, useState } from 'react'
import { api, isSquare, kindLabel, type DrawnType, type Library, type LibraryKind, type PagedSeries, type ShelfBlock, type ShelfPart, type Shelves, type Way } from '../api'
import { useMe } from '../auth'
import { SHELF_SORTS, SORTS } from '../sorts'
import { BookGrid } from '../components/BookGrid'
import { BookList } from '../components/BookList'
import { BookTable } from '../components/BookTable'
import { ListMenu } from '../components/ListMenu'
import { PickBar } from '../components/PickBar'
import { FilterButton, FilterChips } from '../components/Filters'
import { clean, isEmpty, toParams, type Filter } from '../find'
import { Atmosphere } from '../components/Atmosphere'
import { ContinueCard, itemInfo, seriesInfo, useVisible } from '../components/Cards'
import { ExtFilterButtons, ExtLibraryButtons } from '../components/ExtSlots'
import { kindIcon, useLibraries } from '../components/Layout'
import { Spinner } from '../components/Modal'
import { Row } from '../components/Row'
import { Cases, OnShelf, partLabel } from '../components/Shelf'
import { MakerDialog, ViewDialog } from '../components/ShelfDialogs'
import { SubscribeButton, WaitingShows } from '../podcasts/Podcasts'
import { savePref } from '../userPrefs'
import { t, tn } from '../i18n'

type View = 'grid' | 'list' | 'table' | 'shelves'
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
  const [mode, setMode] = useState(() => saved(`ath.view.${id}`) as View | null)
  const [by, setBy] = useState(() => saved(`ath.by.${id}`) as Way | null)
  const [filter, setFilter] = useState('')
  const q = useDeferredValue(filter.trim())
  const [letter, setLetter] = useState<string | null>(null)
  const [seen, setSeen] = useState<string | null>(null)
  const [arrange, setArrange] = useState(false)
  // What is filtered stays while one goes to a book and comes back.
  const [f, keepFilter] = useState<Filter>(() => { try { return clean(JSON.parse(sessionStorage.getItem(`ath.filter.${id}`) ?? '{}') as Filter) } catch { return {} } })
  const setF = (x: Filter) => { keepFilter(clean(x)); try { sessionStorage.setItem(`ath.filter.${id}`, JSON.stringify(clean(x))) } catch { /* off */ } }
  const [then, setThen] = useState(''), [found, setFound] = useState<number>()
  // What somebody chose here lasts as long as the visit. Before that, the order that the administrator gave to the library.
  const [picked, setPicked] = useState(() => ({ grid: sessionStorage.getItem(`ath.sort.${id}`), shelves: sessionStorage.getItem(`ath.shelves.sort.${id}`) }))
  const pick = (k: 'grid' | 'shelves', v: string) => { setPicked(p => ({ ...p, [k]: v })); sessionStorage.setItem(k === 'grid' ? `ath.sort.${id}` : `ath.shelves.sort.${id}`, v); setTurned(false) }
  const [turned, setTurned] = useState(false)
  // The first page says what the administrator chose, and which ways this library has.
  const first = useQuery({ queryKey: ['shelves', id, 'first'], queryFn: () => api.get<Shelves>(`api/libraries/${id}/shelves?limit=1${by ? `&by=${by}` : ''}`), staleTime: 60_000 })
  const chosen: View | null = mode ?? first.data?.mode ?? null
  // What answers to a filter is not a shelf any more.
  const filtered = !isEmpty(f), now: View | null = filtered && chosen === 'shelves' ? 'grid' : chosen
  const usual = first.data?.sort ?? 'name', sort = picked.grid ?? usual, shelfSort = picked.shelves ?? (SHELF_SORTS.some(([k]) => k === usual) ? usual : 'name')
  // Dates and numbers begin with the last ones, names with A.
  const up = ['name', 'author', 'random'].includes(sort) !== turned, dir = up ? 'asc' : 'desc'
  const way = by && first.data?.ways.includes(by) ? by : first.data?.by ?? null
  const turn = (m: View) => { setMode(m); savePref(`ath.view.${id}`, m); setLetter(null) }
  const order = (w: Way) => { setBy(w); savePref(`ath.by.${id}`, w); setLetter(null); if (now !== 'shelves') turn('shelves') }

  const asks = toParams({ ...f, lib: id }); if (q) asks.set('q', q)
  const Icon = lib ? kindIcon(lib.kind, lib.category, lib.icon) : null
  const total = lib ? lib.itemCount : null
  return (
    <div className="page lib max-w-[1900px]">
      {first.data?.backdrop !== false && <Atmosphere k={seen ?? lib?.cover} />}
      <header className="lib-head">
        <div className="lib-name">
          {Icon && <span className="lib-icon"><Icon /></span>}
          <div className="min-w-0">
            <h1 className="page-title truncate">{lib?.name ?? '…'}</h1>
            <div className="lib-count">{lib && lib.name !== kindLabel(lib.kind, lib.category) && <span>{kindLabel(lib.kind, lib.category)}</span>}{total != null ? lib!.kind === 'podcast' ? tn('{n} émission', '{n} émissions', lib!.seriesCount) : lib!.kind === 'comic' || lib!.kind === 'manga' ? tn('{n} tome', '{n} tomes', total) : tn('{n} livre', '{n} livres', total) : ''}</div>
          </div>
        </div>
        {now && (
          <div className="segments lib-ways" role="tablist" aria-label={t('Présentation')}>
            {(first.data?.ways ?? []).map(w => { const [name, I] = WAYS[w]; return <button key={w} role="tab" aria-selected={now === 'shelves' && way === w} onClick={() => order(w)}><I size={16} />{t(name)}</button> })}
            {(first.data?.ways.length ?? 0) === 0 && <button role="tab" aria-selected={now === 'shelves'} onClick={() => turn('shelves')}><Shelves3 size={16} />{t('Étagères')}</button>}
            <button role="tab" aria-selected={now === 'grid'} onClick={() => turn('grid')}><LayoutGrid size={16} />{t('Grille')}</button>
            <button role="tab" aria-selected={now === 'list'} onClick={() => turn('list')}><Rows3 size={16} />{t('Liste')}</button>
            {lib?.kind !== 'podcast' && <button role="tab" aria-selected={now === 'table'} onClick={() => turn('table')}><Table2 size={16} />{t('Tableau')}</button>}
          </div>
        )}
        <div className="lib-tools">
          {lib && <ExtLibraryButtons library={{ ...lib, collections: first.data?.ways.includes('collection') }} />}
          {lib?.kind === 'podcast' && <SubscribeButton library={lib.id} />}
          {me.isAdmin && now && <button className="btn btn-ghost h-[2.35rem]" onClick={() => setArrange(true)} title={t('Ce que cette bibliothèque montre en premier, pour tout le monde')}><SlidersHorizontal size={16} /><span>{t('Présentation')}</span></button>}
        </div>
        <div className="lib-find">
          <div className="find"><ListFilter size={16} /><input className="input" placeholder={t('Filtrer…')} aria-label={t('Filtrer…')} value={filter} onChange={e => setFilter(e.target.value)} /></div>
          <FilterButton lib={id} f={f} set={setF} two={now === 'shelves' ? undefined : { sort, then, setThen }} admin={me.isAdmin} total={filtered ? found : undefined} />
          {now === 'shelves' && (
            <select className="input" value={shelfSort} onChange={e => pick('shelves', e.target.value)} aria-label={t('Ordre')}>
              {SHELF_SORTS.map(([v, l]) => <option key={v} value={v}>{t(l)}</option>)}
            </select>
          )}
          {(now === 'grid' || now === 'list') && <>
            <select className="input" value={sort} onChange={e => pick('grid', e.target.value)} aria-label={t('Ordre')}>
              {SORTS.map(([v, l]) => <option key={v} value={v}>{t(l)}</option>)}
            </select>
            <button className="btn btn-ghost btn-icon shrink-0" onClick={() => setTurned(x => !x)} title={t('Ordre')} aria-label={t('Ordre')}>{dir === 'asc' ? <ArrowDownAZ size={18} /> : <ArrowUpZA size={18} />}</button>
          </>}
          {now !== 'shelves' && now && <ListMenu params={asks} canPick={now !== 'table'} />}
        </div>
      </header>
      {filtered && <div className="lib-body"><FilterChips f={f} set={setF}><ExtFilterButtons filter={{ ...f, lib: id }} title={null} total={found ?? 0} /></FilterChips></div>}
      {(now === 'grid' || now === 'list') && <Grid id={id} lib={lib} f={f} then={then} onFound={setFound} sort={sort} dir={dir} q={q} letter={letter} setLetter={setLetter} list={now === 'list'} onSort={k => (k === sort ? setTurned(x => !x) : pick('grid', k))} />}
      {now === 'table' && <div className="lib-body"><BookTable params={asks} /></div>}
      {now === 'shelves' && way && <ByShelf key={way} id={id} lib={lib} by={way} sort={shelfSort} q={q} letter={letter} setLetter={setLetter} onSeen={setSeen} />}
      {!now && (first.isError ? <p className="py-20 text-center text-dim">{t('Page introuvable.')}</p> : <Spinner />)}
      {arrange && <ViewDialog id={Number(id)} onClose={() => setArrange(false)} />}
    </div>
  )
}

/** The alphabet is written from left to right in every language of the interface. */
function Letters({ letter, set }: { letter: string | null; set: (l: string | null) => void }) {
  return (
    <div dir="ltr" className="letters">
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
      <div className="lib-body"><Letters letter={letter} set={setLetter} /></div>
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
  const cards = p.cards.filter(c => (c.series ? visible(seriesInfo(c.series, 'library')) : !c.book || visible(itemInfo(c.book.item, p.key === 'continue' ? 'continue' : 'library', kind, c.book.seriesName))))
  if (cards.length === 0) return null
  return <Row title={partLabel(p.key, kind)}>{cards.map(c => (p.key === 'continue' && c.book ? <ContinueCard key={c.book.item.id} c={c.book} /> : <div key={c.series ? `s${c.series.id}` : `i${c.book!.item.id}`}><OnShelf c={{ ...c, hand: null }} kind={kind} /></div>))}</Row>
}

// ------------------------------------------------------------------ the grid

/** The whole library in one request, drawn with a virtual grid: thousands of series scroll smoothly. */
function Grid({ id, lib, f, then, onFound, sort, dir, q, letter, setLetter, list, onSort }: { id: string; sort: string; dir: 'asc' | 'desc'; lib?: Library; q: string; letter: string | null; setLetter: (l: string | null) => void; f: Filter; then: string; onFound: (n: number) => void; list?: boolean; onSort: (key: string) => void }) {
  const [type, setType] = useState<DrawnType | null>(null)

  const params = toParams(f); params.set('sort', sort); params.set('dir', dir); params.set('limit', '0')
  if (then) { params.set('then', then); if (!['name', 'author'].includes(then)) params.set('thenDir', 'desc') }
  if (q) params.set('q', q)
  if (letter) params.set('letter', letter)
  const visible = useVisible()
  const { data, isLoading } = useQuery({
    queryKey: ['series-list', id, params.toString()],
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
  useEffect(() => onFound(items.length), [items.length, onFound])
  return (
    <div className="lib-body">
      <Letters letter={letter} set={setLetter} />
      {(types.length > 1 || type) && !f.origin && (
        <div className="-mt-3 mb-6 flex flex-wrap gap-2">
          <button className={`chip ${type == null ? 'chip-accent' : ''}`} aria-pressed={type == null} onClick={() => setType(null)}>{t('Tout')}</button>
          {types.map(x => <button key={x.k} className={`chip ${type === x.k ? 'chip-accent' : ''}`} aria-pressed={type === x.k} onClick={() => setType(type === x.k ? null : x.k)}>{t(TYPE_NAMES[x.k])}<span className="ms-1.5 opacity-60">{x.n}</span></button>)}
        </div>
      )}
      {lib?.kind === 'podcast' && <WaitingShows library={lib.id} />}
      {isLoading && !data ? <Spinner /> : list && items.length > 0 ? <BookList items={items} square={square} kind={lib?.kind} sort={sort} dir={dir} onSort={onSort} /> : <BookGrid items={items} square={square} kind={lib?.kind} />}
      <PickBar items={items} />
    </div>
  )
}
