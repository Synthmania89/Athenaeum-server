import { useQuery } from '@tanstack/react-query'
import { Link, useNavigate, useSearch } from '@tanstack/react-router'
import { ArrowDownAZ, ArrowUpZA, BookOpenCheck, CalendarPlus, Clock3, Compass, Hourglass, LayoutGrid, ListFilter, Rows3, Sparkles, Star, Table2, type LucideIcon } from 'lucide-react'
import { useDeferredValue, useState } from 'react'
import { api, img, isSquare, type PagedSeries } from '../api'
import { useMe } from '../auth'
import { BookGrid } from '../components/BookGrid'
import { BookList } from '../components/BookList'
import { BookTable } from '../components/BookTable'
import { ListMenu } from '../components/ListMenu'
import { PickBar } from '../components/PickBar'
import { seriesInfo, useVisible } from '../components/Cards'
import { ExtFilterButtons } from '../components/ExtSlots'
import { FilterButton, FilterChips } from '../components/Filters'
import { Spinner } from '../components/Modal'
import { clean, isEmpty, toParams, told, type Filter } from '../find'
import { t, tn } from '../i18n'
import { SORTS } from '../sorts'
import { savePref } from '../userPrefs'

interface GenreTile { name: string; count: number; covers: string[] }
const saved = (k: string) => { try { return sessionStorage.getItem(k) } catch { return null } }

/** Ways in, for whoever does not know what to read. */
const DOORS: [string, string, LucideIcon, Filter][] = [
  ['Pas encore commencés', 'Ce qui attend sur vos étagères', Hourglass, { state: 'unread' }], ['Les mieux notés', 'Huit et plus', Star, { rating: '8' }], ['Arrivés ce mois-ci', 'Les trente derniers jours', CalendarPlus, { days: '30' }],
  ['Vite lus', 'Moins de 150 pages', Clock3, { maxPages: '150' }], ['Longues histoires', 'Plus de 700 pages', BookOpenCheck, { minPages: '700' }],
]

/** All the books of all the libraries that answer to something: a genre, a language, a length… With nothing asked, the genres that are here. */
export function BooksPage() {
  const f = clean(useSearch({ strict: false }) as Filter), go = useNavigate(), me = useMe(), visible = useVisible()
  const set = (x: Filter) => void go({ to: '/books', search: clean(x), replace: !isEmpty(f) })
  const [q, setQ] = useState(''), find = useDeferredValue(q.trim())
  const [sort, setSort] = useState(() => saved('ath.sort.books') ?? 'name'), [then, setThen] = useState(''), [turned, setTurned] = useState(false), [view, setView] = useState(() => saved('ath.view.books') ?? 'grid'), list = view === 'list', [one1, setOne1] = useState(() => { try { return localStorage.getItem('ath.works.one') !== '0' } catch { return true } })
  const keep = (k: string, v: string) => { try { sessionStorage.setItem(k, v) } catch { /* off */ } }
  const order = (k: string) => { if (k === sort) setTurned(x => !x); else { setSort(k); setTurned(false); keep('ath.sort.books', k) } }
  const up = ['name', 'author', 'random'].includes(sort) !== turned, dir = up ? 'asc' : 'desc'
  const asked = told(f), one = asked.length === 1 && !asked[0].not ? asked[0] : null, empty = isEmpty(f) && !find
  const params = toParams(f); params.set('sort', sort); params.set('dir', dir); params.set('limit', '0'); if (find) params.set('q', find); if (one1) params.set('one', 'true'); if (then) { params.set('then', then); if (!['name', 'author'].includes(then)) params.set('thenDir', 'desc') }
  const { data, isLoading } = useQuery({ queryKey: ['series-list', 'find', params.toString()], queryFn: () => api.get<PagedSeries>(`api/find?${params}`), placeholderData: p => p, staleTime: 30_000, enabled: !empty })
  const items = (data?.items ?? []).filter(s => visible(seriesInfo(s, 'library'))), square = items.length > 0 && items.every(s => s.kind != null && isSquare(s.kind))
  return (
    <div className="page lib max-w-[1900px]">
      <header className="lib-head">
        <div className="lib-name">
          <span className="lib-icon"><Compass /></span>
          <div className="min-w-0"><h1 className="page-title truncate">{one ? one.text : t('Explorer')}</h1>
            <div className="lib-count">{empty ? <span>{t('Par genre, par longueur, par langue…')}</span> : data && <span>{tn('{n} titre', '{n} titres', items.length)}</span>}{one && <Link to="/books" search={{}} className="text-accent hover:underline">{t('Tous les genres')}</Link>}</div></div>
        </div>
        {!empty && <div className="segments lib-ways" role="tablist" aria-label={t('Présentation')}>
          <button role="tab" aria-selected={view === 'grid'} onClick={() => { setView('grid'); keep('ath.view.books', 'grid') }}><LayoutGrid size={16} />{t('Grille')}</button>
          <button role="tab" aria-selected={list} onClick={() => { setView('list'); keep('ath.view.books', 'list') }}><Rows3 size={16} />{t('Liste')}</button>
          <button role="tab" aria-selected={view === 'table'} onClick={() => { setView('table'); keep('ath.view.books', 'table') }}><Table2 size={16} />{t('Tableau')}</button>
        </div>}
        <div className="lib-tools">{!empty && !isEmpty(f) && <ExtFilterButtons filter={f} title={one?.text ?? null} total={items.length} />}</div>
        <div className="lib-find">
          <div className="find"><ListFilter size={16} /><input className="input" placeholder={t('Filtrer…')} aria-label={t('Filtrer…')} value={q} onChange={e => setQ(e.target.value)} /></div>
          <FilterButton f={f} set={set} two={{ sort, then, setThen }} admin={me.isAdmin} total={empty ? undefined : items.length} />
          {!empty && <>
            <select className="input" value={sort} onChange={e => { if (e.target.value !== sort) order(e.target.value) }} aria-label={t('Ordre')}>{SORTS.map(([v, l]) => <option key={v} value={v}>{t(l)}</option>)}</select>
            <button className="btn btn-ghost btn-icon shrink-0" onClick={() => setTurned(x => !x)} title={t('Ordre')} aria-label={t('Ordre')}>{dir === 'asc' ? <ArrowDownAZ size={18} /> : <ArrowUpZA size={18} />}</button>
            <ListMenu params={params} canPick={view !== 'table'} one={{ on: one1, set: v => { setOne1(v); savePref('ath.works.one', v ? '1' : '0') } }} />
          </>}
        </div>
      </header>
      <div className="lib-body">
        {!one && <FilterChips f={f} set={set} />}
        {empty ? <Genres /> : view === 'table' ? <BookTable params={params} /> : isLoading && !data ? <Spinner /> : list && items.length > 0 ? <BookList items={items} square={square} sort={sort} dir={dir} onSort={order} /> : <BookGrid items={items} square={square} />}
        <PickBar items={items} />
      </div>
    </div>
  )
}

function Genres() {
  const { data } = useQuery({ queryKey: ['find', 'genres'], queryFn: () => api.get<GenreTile[]>('api/find/genres'), staleTime: 60_000 })
  if (!data) return <Spinner />
  return (
    <>
      <div className="doors">{DOORS.map(([name, about, Icon, f]) => <Link key={name} to="/books" search={f} className="door surface"><Icon size={20} className="text-accent" /><span className="min-w-0"><b>{t(name)}</b><small>{t(about)}</small></span></Link>)}</div>
      {data.length > 0 && <h2 className="sect-title mb-4 mt-9"><Sparkles size={18} className="me-2 inline text-accent" />{t('Genres')}<small>{data.length}</small></h2>}
      <div className="genre-wall">
        {data.map(g => (
          <Link key={g.name} to="/books" search={{ genre: g.name }} className="genre-tile">
            <span className="genre-covers" aria-hidden>{g.covers.map(c => <img key={c} src={img(c, 160)} alt="" loading="lazy" draggable={false} />)}</span>
            <span className="genre-name"><b>{g.name}</b><small>{tn('{n} titre', '{n} titres', g.count)}</small></span>
          </Link>
        ))}
      </div>
    </>
  )
}

/** The genres of a book or a series: each one opens all that carries it. */
export function GenreChips({ genres, className = 'mb-5' }: { genres: string | null | undefined; className?: string }) {
  const all = (genres ?? '').split(',').map(g => g.trim()).filter(Boolean)
  if (all.length === 0) return null
  return <div className={`${className} flex flex-wrap gap-2`}>{all.map(g => <Link key={g} to="/books" search={{ genre: g }} className="chip chip-link" title={t('Tout ce qui est de ce genre')}>{g}</Link>)}</div>
}
