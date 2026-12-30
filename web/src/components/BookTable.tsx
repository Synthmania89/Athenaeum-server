import { useInfiniteQuery, useQuery, useQueryClient } from '@tanstack/react-query'
import { Link } from '@tanstack/react-router'
import { useWindowVirtualizer } from '@tanstack/react-virtual'
import { ArrowDown, ArrowUp, Check, Columns3 } from 'lucide-react'
import { useEffect, useLayoutEffect, useMemo, useRef, useState } from 'react'
import { api, ApiError, type LibraryKind, type NumberKind } from '../api'
import type { OwnField } from '../admin/Care'
import { useMay } from '../auth'
import { locale, num, t, tn } from '../i18n'
import { itemLabel } from '../titles'
import { savePref } from '../userPrefs'
import { weigh } from '../size'
import { languageName } from './About'
import { Img } from './Img'
import { Spinner, Toast } from './Modal'
import { Owl } from './Logo'

export interface TableRow { id: number; seriesId: number; libraryId: number; kind: LibraryKind; series: string; title: string | null; fileName: string; number: number | null; numberKind: NumberKind; numberLabel: string | null; isSpecial: boolean; saga: string | null; sagaNumber: number | null; authors: string | null; artists: string | null; narrators: string | null; genres: string | null; tags: string | null; publisher: string | null; year: number | null; language: string | null; isbn: string | null; rating: number | null; ageRating: string | null; pages: number; hours: number; size: number; addedAt: string; percent: number; finished: boolean; format: string; cover: string | null; alone: boolean; own: Record<string, string> }
/** key, name, width, what it is called when it is written (nothing: it is not written here), how it is ordered. */
const COLS: [key: string, name: string, width: string, write?: string, sort?: string][] = [
  ['title', 'Titre', 'minmax(13rem,2.2fr)', 'title', 'title'], ['series', 'Série', 'minmax(9rem,1.3fr)', undefined, 'series'], ['number', 'Numéro', '5.4rem', 'number', 'number'], ['authors', 'Auteurs', 'minmax(9rem,1.4fr)', 'authors', 'authors'], ['artists', 'Artistes', 'minmax(8rem,1fr)', 'artists'], ['narrators', 'Narrateurs', 'minmax(8rem,1fr)', 'narrators', 'narrators'],
  ['genres', 'Genres', 'minmax(9rem,1.3fr)', 'genres', 'genres'], ['tags', 'Mots-clés', 'minmax(8rem,1.1fr)', 'tags', 'tags'], ['saga', 'Saga', 'minmax(8rem,1fr)', 'saga', 'saga'], ['publisher', 'Éditeur', 'minmax(7rem,1fr)', 'publisher', 'publisher'], ['year', 'Année', '5rem', 'year', 'year'], ['language', 'Langue', '6rem', 'language', 'language'], ['isbn', 'ISBN', '8.6rem', 'isbn', 'isbn'],
  ['rating', 'Note', '4.6rem', 'rating', 'rating'], ['ageRating', 'Âge', '5rem', 'ageRating'], ['pages', 'Pages', '5rem', undefined, 'pages'], ['hours', 'Heures', '5.2rem', undefined, 'hours'], ['size', 'Poids', '5.6rem', undefined, 'size'], ['format', 'Format', '5rem'], ['addedAt', 'Ajouté', '6.6rem', undefined, 'added'], ['percent', 'Avancement', '5.4rem', undefined, 'percent'],
]
const USUAL = 'title,series,number,authors,genres,year,rating,size,percent', KEY = 'ath.table.cols'
const read = () => { try { return (localStorage.getItem(KEY) || USUAL).split(',') } catch { return USUAL.split(',') } }

/** Every book on a line, with the columns one chose. Who may edit writes in the cells. */
export function BookTable({ params }: { params: URLSearchParams }) {
  const qc = useQueryClient(), edit = useMay()('edit'), [cols, setCols] = useState(read), [picking, setPicking] = useState(false), [sort, setSort] = useState('series'), [dir, setDir] = useState<'asc' | 'desc'>('asc'), [at, setAt] = useState<string | null>(null), [error, setError] = useState<string | null>(null), box = useRef<HTMLDivElement>(null), [offset, setOffset] = useState(0)
  const own = useQuery({ queryKey: ['fields'], queryFn: () => api.get<OwnField[]>('api/fields'), staleTime: 60_000 }).data ?? []
  const q = new URLSearchParams(params); for (const k of ['sort', 'dir', 'limit', 'then', 'thenDir', 'one']) q.delete(k); q.set('sort', sort); q.set('dir', dir); q.set('limit', '100'); const key = ['find', 'table', q.toString()]
  const list = useInfiniteQuery({ queryKey: key, initialPageParam: 0, queryFn: ({ pageParam }) => api.get<{ total: number; items: TableRow[] }>(`api/find/table?${q}&offset=${pageParam}`), getNextPageParam: (last, all) => { const n = all.length * 100; return n < last.total ? n : undefined }, placeholderData: p => p, staleTime: 30_000 })
  const rows = useMemo(() => list.data?.pages.flatMap(p => p.items) ?? [], [list.data]), total = list.data?.pages[0]?.total ?? 0
  const all = [...COLS, ...own.map((f): (typeof COLS)[number] => [`own.${f.key}`, f.name, '7.5rem', `own.${f.key}`])], shown = cols.map(k => all.find(c => c[0] === k)).filter((c): c is (typeof COLS)[number] => !!c)
  const v = useWindowVirtualizer({ count: rows.length, estimateSize: () => 42, overscan: 14, scrollMargin: offset }), last = v.getVirtualItems().at(-1)?.index ?? 0
  useLayoutEffect(() => { const el = box.current; if (!el) return; const look = () => setOffset(el.getBoundingClientRect().top + window.scrollY); look(); const o = new ResizeObserver(look); o.observe(document.body); return () => o.disconnect() }, [rows.length > 0]) // eslint-disable-line react-hooks/exhaustive-deps
  const { hasNextPage, isFetchingNextPage, fetchNextPage } = list
  useEffect(() => { if (hasNextPage && !isFetchingNextPage && last > rows.length - 40) void fetchNextPage() }, [last, rows.length, hasNextPage, isFetchingNextPage, fetchNextPage])
  const order = (k: string) => { if (k === sort) setDir(d => d === 'asc' ? 'desc' : 'asc'); else { setSort(k); setDir(['year', 'rating', 'pages', 'hours', 'size', 'added', 'percent'].includes(k) ? 'desc' : 'asc') } }
  const keep = (n: string[]) => { setCols(n); savePref(KEY, n.join(',')) }
  const save = async (r: TableRow, write: string, text: string) => {
    setAt(null); const own2 = write.startsWith('own.') ? write.slice(4) : null, numeric = ['number', 'year', 'rating'].includes(write), n = Number(text.replace(',', '.')); if (numeric && text && !isFinite(n)) return
    const value = numeric ? text ? n : write === 'year' ? 0 : -1 : text, change = (x: TableRow): TableRow => x.id !== r.id ? x : own2 ? { ...x, own: { ...x.own, [own2]: text } } : { ...x, [write]: numeric ? (text ? n : null) : text || null }
    qc.setQueryData<typeof list.data>(key, d => d && { ...d, pages: d.pages.map(p => ({ ...p, items: p.items.map(change) })) })
    try { await (own2 ? api.put(`api/admin/items/${r.id}/fields`, { [own2]: text }) : api.put(`api/admin/items/${r.id}`, { [write]: value })) } catch (e) { setError(e instanceof ApiError ? e.message : t('Erreur')); window.setTimeout(() => setError(null), 3500); void list.refetch() }
  }
  const value = (r: TableRow, k: string): string => k.startsWith('own.') ? r.own[k.slice(4)] ?? '' : String((r as unknown as Record<string, unknown>)[k] ?? '')
  const say = (r: TableRow, k: string) => {
    if (k === 'size') return weigh(r.size); if (k === 'pages') return r.pages ? num(r.pages) : ''; if (k === 'hours') return r.hours ? num(r.hours) : ''; if (k === 'format') return r.format.toUpperCase(); if (k === 'language') return languageName(r.language ?? '') ?? r.language ?? ''; if (k === 'rating') return r.rating ? num(r.rating) : ''
    if (k === 'addedAt') return new Date(r.addedAt).toLocaleDateString(locale(), { day: 'numeric', month: 'short', year: '2-digit' }); if (k === 'percent') return r.finished ? <Check size={15} strokeWidth={3} className="text-accent" /> : r.percent > 0 ? `${Math.round(r.percent * 100)} %` : ''
    if (k.startsWith('own.') && own.find(f => f.key === k.slice(4))?.type === 'yes') return r.own[k.slice(4)] === 'yes' ? <Check size={15} strokeWidth={3} className="text-accent" /> : ''
    return value(r, k)
  }
  const grid = `2rem ${shown.map(c => c[2]).join(' ')}`
  if (list.isLoading) return <Spinner />
  return (
    <div>
      <div className="mb-3 flex items-center gap-3"><p className="me-auto text-sm text-dim">{tn('{n} livre', '{n} livres', total)}{edit && `. ${t('Cliquez dans une case pour la corriger.')}`}</p><button className={`btn btn-ghost h-9 ${picking ? 'is-on' : ''}`} aria-expanded={picking} onClick={() => setPicking(p => !p)}><Columns3 size={16} />{t('Colonnes')}</button></div>
      {picking && <div className="surface mb-4 flex flex-wrap gap-2 p-4">{all.map(([k, name]) => { const on = cols.includes(k); return <button key={k} className={`chip h-9 px-3 ${on ? 'chip-accent' : ''}`} aria-pressed={on} onClick={() => keep(on ? cols.length > 1 ? cols.filter(x => x !== k) : cols : [...cols, k])}>{on && <Check size={13} />}{k.startsWith('own.') ? name : t(name)}</button> })}</div>}
      {rows.length === 0 ? <div className="py-14 text-center text-dim"><Owl pose="searching" size={200} className="mb-3" />{t('Aucun résultat.')}</div> : (
        <div className="btable" role="table" aria-rowcount={total}><div className="bt-in">
          <div className="bt-line bt-head" role="row" style={{ gridTemplateColumns: grid }}><span />{shown.map(([k, name, , , s]) => <span key={k} role="columnheader" aria-sort={s && s === sort ? (dir === 'asc' ? 'ascending' : 'descending') : undefined}>{s ? <button onClick={() => order(s)}>{t(name)}{s === sort && (dir === 'asc' ? <ArrowUp size={13} /> : <ArrowDown size={13} />)}</button> : k.startsWith('own.') ? name : t(name)}</span>)}</div>
          <div ref={box} className="relative" style={{ height: v.getTotalSize() }}>{v.getVirtualItems().map(x => { const r = rows[x.index]; return (
            <div key={r.id} role="row" className="bt-line bt-row" style={{ gridTemplateColumns: grid, transform: `translateY(${x.start - offset}px)` }}><Link to="/item/$id" params={{ id: String(r.id) }} className="bl-cover" aria-label={r.title ?? r.fileName}><Img k={r.cover} width={200} alt="" title={r.title ?? r.fileName} className="h-full w-full" /></Link>
              {shown.map(([k, name, , write]) => { const cell = `${r.id}:${k}`, may = edit && write, f = k.startsWith('own.') ? own.find(o => o.key === k.slice(4)) : undefined
                if (at === cell && f && (f.type === 'choice' || f.type === 'yes')) return <span key={k} role="cell"><select autoFocus className="bt-input" defaultValue={value(r, k)} aria-label={name} onChange={e => void save(r, write!, e.target.value)} onBlur={() => setAt(null)}><option value="" />{(f.type === 'yes' ? ['yes'] : f.choices ?? []).map(o => <option key={o} value={o}>{o === 'yes' ? t('Oui') : o}</option>)}</select></span>
                if (at === cell) return <span key={k} role="cell"><input autoFocus className="bt-input" type={f?.type === 'date' ? 'date' : 'text'} aria-label={t(name)} defaultValue={value(r, k)} onFocus={e => e.target.select()} onBlur={e => { if (e.target.value !== value(r, k)) void save(r, write!, e.target.value.trim()); else setAt(null) }} onKeyDown={e => { if (e.key === 'Enter') e.currentTarget.blur(); if (e.key === 'Escape') { e.currentTarget.value = value(r, k); setAt(null) } if (e.key === 'Tab') { e.preventDefault(); e.currentTarget.blur(); const w = shown.filter(c => c[3]), i = w.findIndex(c => c[0] === k) + (e.shiftKey ? -1 : 1); if (w[i]) setAt(`${r.id}:${w[i][0]}`) } }} /></span>
                const said = k === 'title' ? r.title ?? itemLabel(r as never) : say(r, k)
                return <span key={k} role="cell" title={typeof said === 'string' ? said : undefined} className={k === 'title' ? 'bt-title' : undefined}>{may ? <button className="bt-cell" onClick={() => setAt(cell)}>{said || <i aria-hidden>·</i>}</button> : k === 'series' ? <Link to="/series/$id" params={{ id: String(r.seriesId) }} className="hover:text-accent">{said}</Link> : said}</span> })}</div>) })}</div>
        </div></div>)}
      {isFetchingNextPage && <Spinner />}{error && <Toast tone="error" text={error} />}
    </div>
  )
}
