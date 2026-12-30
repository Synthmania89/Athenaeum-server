import { useInfiniteQuery, useQuery } from '@tanstack/react-query'
import { useNavigate, useSearch } from '@tanstack/react-router'
import { Highlighter, LayoutGrid, Rows3, Search } from 'lucide-react'
import { useDeferredValue, useEffect, useMemo, useRef, useState } from 'react'
import { api, formatHours, isSquare, type ContinueEntry } from '../api'
import { CardGrid } from '../components/CardGrid'
import { ItemPoster } from '../components/Cards'
import { Img } from '../components/Img'
import { Owl } from '../components/Logo'
import { Spinner } from '../components/Modal'
import { ReadingDialog, ReadingLine, STATE_ICONS, Stars } from '../components/ReadState'
import { locale, t, tn } from '../i18n'
import { STATES, type BookState, type Reading } from '../journal'
import { savePref } from '../userPrefs'
import { Passages } from './Passages'

interface Page { total: number; years: { year: number; count: number }[]; reads: Reading[] }
const TABS: BookState[] = ['want', 'reading', 'finished', 'paused', 'dropped']
export type ReadingsTab = BookState | 'passages'

/** "My readings": what this person wants to read, reads, has read, and when. */
export function ReadingsPage() {
  const { tab, item } = useSearch({ strict: false }) as { tab?: ReadingsTab; item?: number }, now: ReadingsTab = tab === 'passages' || tab && TABS.includes(tab) ? tab : 'finished'
  const go = useNavigate(), tabs = useRef<HTMLDivElement>(null)
  useEffect(() => { const b = tabs.current, on = b?.querySelector<HTMLElement>('[aria-selected=true]'); if (b && on) b.scrollLeft = on.offsetLeft - (b.clientWidth - on.offsetWidth) / 2 }, [now])
  return (
    <div className="page max-w-[84rem]">
      <h1 className="page-title mb-4">{t('Mes lectures')}</h1>
      <div ref={tabs} className="segments relative mb-6" role="tablist" aria-label={t('Mes lectures')}>
        {TABS.map(s => { const I = STATE_ICONS[s]; return <button key={s} role="tab" aria-selected={s === now} onClick={() => void go({ to: '/history', search: { tab: s }, replace: true })}><I size={16} />{t(s === 'finished' ? 'Terminés' : s === 'dropped' ? 'Abandonnés' : STATES[s])}</button> })}
        <button role="tab" aria-selected={now === 'passages'} onClick={() => void go({ to: '/history', search: { tab: 'passages' }, replace: true })}><Highlighter size={16} />{t('Passages')}</button>
      </div>
      {now === 'passages' ? <Passages item={item} /> : now === 'want' ? <Wanted /> : <Reads key={now} state={now} />}
    </div>
  )
}

const Empty = ({ text }: { text: string }) => <div className="py-14 text-center text-dim"><Owl pose="searching" size={200} className="mb-3" />{text}</div>

function Wanted() {
  const { data } = useQuery({ queryKey: ['me', 'wanted'], queryFn: () => api.get<ContinueEntry[]>('api/me/wanted') })
  if (!data) return <Spinner />
  if (data.length === 0) return <Empty text={t('Rien pour l\'instant. Sur la page d\'un livre, « Ma lecture » puis « À lire ».')} />
  return <CardGrid>{data.map(c => <ItemPoster key={c.item.id} i={c.item} square={isSquare(c.kind)} kind={c.kind} seriesName={c.seriesName} alone={c.alone} even />)}</CardGrid>
}

function Reads({ state }: { state: BookState }) {
  const [year, setYear] = useState<number | null>(null), [text, setText] = useState(''), q = useDeferredValue(text.trim())
  const [list, setList] = useState(() => { try { return localStorage.getItem('ath.history.view') === 'list' } catch { return false } })
  const [open, setOpen] = useState<Reading | null>(null)
  const all = useInfiniteQuery({
    queryKey: ['me', 'reads', state, year, q], initialPageParam: 0,
    queryFn: ({ pageParam }) => api.get<Page>(`api/me/reads?${new URLSearchParams({ state, offset: String(pageParam), limit: '60', ...(year ? { year: String(year) } : {}), ...(q ? { q } : {}) })}`),
    getNextPageParam: (last, pages) => { const n = pages.length * 60; return n < last.total ? n : undefined },
  })
  const { hasNextPage, isFetchingNextPage, fetchNextPage } = all, end = useRef<HTMLDivElement>(null)
  useEffect(() => {
    if (!end.current || !hasNextPage || isFetchingNextPage) return
    const o = new IntersectionObserver(x => { if (x.some(e => e.isIntersecting)) void fetchNextPage() }, { rootMargin: '900px' }); o.observe(end.current)
    return () => o.disconnect()
  }, [hasNextPage, isFetchingNextPage, fetchNextPage])
  const reads = useMemo(() => all.data?.pages.flatMap(p => p.reads) ?? [], [all.data]), head = all.data?.pages[0]
  // Month after month, and at the end what nobody knows the day of.
  const months = useMemo(() => {
    const out: { key: string; name: string; reads: Reading[] }[] = []
    for (const r of reads) {
      const d = r.endedAt ?? (r.state === 'finished' ? null : r.at), key = d ? d.slice(0, 7) : ''
      if (out.at(-1)?.key !== key) out.push({ key, name: d ? new Date(d).toLocaleDateString(locale(), { month: 'long', year: 'numeric' }) : t('Sans date'), reads: [] })
      out.at(-1)!.reads.push(r)
    }
    return out
  }, [reads])
  if (all.isLoading) return <Spinner />
  return (
    <>
      <div className="mb-6 flex flex-wrap items-center gap-2">
        {state === 'finished' && (head?.years.length ?? 0) > 0 && <>
          <button className={`chip ${year == null ? 'chip-accent' : ''}`} aria-pressed={year == null} onClick={() => setYear(null)}>{t('Toujours')}</button>
          {head!.years.map(y => <button key={y.year} className={`chip ${year === y.year ? 'chip-accent' : ''}`} aria-pressed={year === y.year} onClick={() => setYear(year === y.year ? null : y.year)}>{y.year}<span className="opacity-70">{y.count}</span></button>)}
        </>}
        <div className="find ms-auto w-full sm:w-56"><Search size={16} /><input className="input" placeholder={t('Chercher…')} aria-label={t('Chercher…')} value={text} onChange={e => setText(e.target.value)} /></div>
        <button className="btn btn-ghost btn-icon" title={list ? t('Couvertures') : t('Liste')} aria-label={list ? t('Couvertures') : t('Liste')} onClick={() => { savePref('ath.history.view', list ? 'covers' : 'list'); setList(!list) }}>{list ? <LayoutGrid size={18} /> : <Rows3 size={18} />}</button>
      </div>
      {reads.length === 0 && <Empty text={q ? t('Rien trouvé.') : t('Rien ici pour l\'instant.')} />}
      {months.map(m => (
        <section key={m.key || 'none'} className="mb-8">
          <h2 className="sect-title mb-3.5 first-letter:uppercase">{m.name}<small>{tn('{n} livre', '{n} livres', m.reads.length)}{(() => { const s = m.reads.reduce((n, r) => n + r.seconds, 0); return s > 59 ? `, ${formatHours(s)}` : '' })()}</small></h2>
          {list ? (
            <div className="surface divide-y divide-[var(--hair)] overflow-hidden">
              {m.reads.map(r => (
                <div key={r.id} className="flex items-center gap-3.5 px-3.5 py-2.5 hover:bg-fg/4">
                  <Cover r={r} className={`w-10 shrink-0 rounded-md ${isSquare(r.kind) ? 'aspect-square' : 'aspect-[2/3]'}`} />
                  <button className="min-w-0 flex-1 text-start" onClick={() => setOpen(r)}>
                    <span className="block truncate font-semibold">{r.title}</span>
                    <span className="flex flex-wrap items-center gap-x-3 text-[.92rem]"><ReadingLine r={r} /></span>
                  </button>
                </div>
              ))}
            </div>
          ) : (
            <CardGrid base={128}>
              {m.reads.map(r => (
                <div key={r.id} className="min-w-0">
                  <button className="card block w-full text-start" onClick={() => setOpen(r)} title={r.title}>
                    <span className="card-img block" style={{ aspectRatio: isSquare(r.kind) ? '1' : '2 / 3' }}><Cover r={r} className="h-full w-full" />{r.nth > 1 && <span className="ath-badge !absolute end-2 top-2">{t('{n}e fois', { n: r.nth })}</span>}</span>
                    <span className="cap block"><span className="block truncate text-[.88rem] font-semibold">{r.title}</span><span className="flex items-center gap-2 text-[.8rem] text-dim">{r.rating != null ? <Stars value={r.rating} /> : <span className="truncate">{r.maker?.split(',')[0]}</span>}</span></span>
                  </button>
                </div>
              ))}
            </CardGrid>
          )}
        </section>
      ))}
      {isFetchingNextPage && <Spinner />}
      <div ref={end} aria-hidden />
      {open && <ReadingDialog item={open.itemId} r={open} onClose={() => setOpen(null)} />}
    </>
  )
}

function Cover({ r, className }: { r: Reading; className: string }) {
  const c = r.item?.item, picture = <Img k={c?.cover ?? r.item?.seriesCover ?? null} hash={c?.blurhash ?? null} width={200} alt="" title={r.title} className="h-full w-full" />
  return <span className={`relative block overflow-hidden ${className}`}>{picture}</span>
}
