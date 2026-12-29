import { Link } from '@tanstack/react-router'
import { ChevronLeft, ChevronRight, SlidersHorizontal } from 'lucide-react'
import { useCallback, useEffect, useRef, useState, type KeyboardEvent, type ReactNode } from 'react'
import { isSquare, type Form, type LibraryKind, type ShelfBlock, type ShelfCard, type ShelfPart } from '../api'
import { t, tn } from '../i18n'
import { ItemPoster, itemInfo, SeriesPoster, seriesInfo, useVisible } from './Cards'
import { Portrait } from './People'

// The library as shelves: each author, studio, collection or series has a plate with its name, and its books stand next to it.

export const FORM_NAMES: Record<Form, string> = { series: 'Série', saga: 'Saga', trilogy: 'Trilogie' }
const PART_NAMES: Record<string, string> = { trilogy: 'Trilogies', saga: 'Sagas', series: 'Séries', added: 'Arrivés récemment', released: 'Dernières sorties', continue: 'Reprendre' }
/** "Romans seuls": what stands alone has the name of what the library holds. */
const ALONE: Record<LibraryKind, string> = { book: 'Livres seuls', audiobook: 'Livres audio seuls', comic: 'BD seules', manga: 'One-shots', podcast: 'Épisodes' }
export const partLabel = (key: string, kind: LibraryKind) => t(key === 'alone' ? ALONE[kind] : PART_NAMES[key] ?? key)
export const years = (x: { from: number | null; to: number | null }) => (x.from ? (x.to && x.to !== x.from ? `${x.from} – ${x.to}` : String(x.from)) : null)
export const countBooks = (n: number, kind: LibraryKind) => (kind === 'comic' || kind === 'manga' ? tn('{n} tome', '{n} tomes', n) : kind === 'podcast' ? tn('{n} épisode', '{n} épisodes', n) : tn('{n} livre', '{n} livres', n))

/** One to three rows that move sideways together. The arrows of the keyboard go from one book to the next; the wheel and a finger work as everywhere. */
export function Lane({ label, rows = 1, children, count }: { label: string; rows?: number; children: ReactNode; count?: number }) {
  const box = useRef<HTMLDivElement>(null)
  const [edge, setEdge] = useState({ start: true, end: true })
  const look = useCallback(() => {
    const el = box.current
    if (!el) return
    const at = Math.abs(el.scrollLeft)
    setEdge(was => { const now = { start: at < 8, end: at + el.clientWidth > el.scrollWidth - 8 }; return was.start === now.start && was.end === now.end ? was : now })
  }, [])
  useEffect(() => {
    const el = box.current
    if (!el) return
    look()
    const ro = new ResizeObserver(look)
    ro.observe(el)
    return () => ro.disconnect()
  }, [look, count])
  const go = (way: number) => { const el = box.current; if (el) el.scrollBy({ left: way * (getComputedStyle(el).direction === 'rtl' ? -1 : 1) * el.clientWidth * .82, behavior: 'smooth' }) }
  const onKey = (e: KeyboardEvent<HTMLDivElement>) => {
    if (!['ArrowRight', 'ArrowLeft', 'Home', 'End'].includes(e.key) || e.ctrlKey || e.metaKey || e.altKey || e.target instanceof HTMLInputElement) return
    const all = [...box.current!.querySelectorAll<HTMLElement>('a.card, button.card')], at = all.indexOf(document.activeElement as HTMLElement)
    if (at < 0) return
    const way = (e.key === 'ArrowRight') === (getComputedStyle(box.current!).direction !== 'rtl') ? 1 : -1
    const to = e.key === 'Home' ? 0 : e.key === 'End' ? all.length - 1 : at + way
    if (!all[to]) return
    e.preventDefault(); e.stopPropagation()
    all[to].focus({ preventScroll: true }); all[to].scrollIntoView({ block: 'nearest', inline: 'nearest', behavior: 'smooth' })
  }
  return (
    <div className="lane" data-start={edge.start} data-end={edge.end} style={{ '--rows': rows } as React.CSSProperties}>
      <div ref={box} className="lane-run" role="group" aria-label={label} onScroll={look} onKeyDown={onKey}>{children}</div>
      <button type="button" className="lane-go lane-back" disabled={edge.start} onClick={() => go(-1)} aria-label={t('Précédent')}><ChevronLeft size={22} className="flip" /></button>
      <button type="button" className="lane-go lane-on" disabled={edge.end} onClick={() => go(1)} aria-label={t('Suivant')}><ChevronRight size={22} className="flip" /></button>
    </div>
  )
}

/** A card on a shelf: covers of one size, and a series stands there with its first volumes. */
export function OnShelf({ c, kind, maker, here }: { c: ShelfCard; kind: LibraryKind; /** Its author is on the plate already. */ maker?: boolean; here?: boolean }) {
  const square = isSquare(kind)
  if (c.series) {
    const s = c.series
    return <SeriesPoster s={s} square={square} kind={kind} hand={c.hand} note={maker || !s.authors ? [t(FORM_NAMES[s.form ?? 'series']), countBooks(s.itemCount, kind)].join(' · ') : undefined} />
  }
  const b = c.book!
  return <ItemPoster i={b.item} square={square} kind={kind} seriesName={b.seriesName} seriesCover={b.seriesCover} alone={b.alone} here={here} even
    under={here ? (b.item.year ? String(b.item.year) : null) : maker ? b.item.year ? String(b.item.year) : null : [b.authors?.split(',')[0], b.item.year].filter(Boolean).join(' · ') || null} />
}

const cardKey = (c: ShelfCard) => (c.series ? `s${c.series.id}` : `i${c.book!.item.id}`)

export function ShelfParts({ parts, kind, rows, maker, here, label, bare, more }: { parts: ShelfPart[]; kind: LibraryKind; rows: number; maker?: boolean; here?: boolean; label: string; /** Around the last place, when there are more than a shelf shows. */ more?: (what: ReactNode) => ReactNode; /** Without the name of the only part. */ bare?: boolean }) {
  const visible = useVisible()
  const shown = parts.map(p => ({ ...p, cards: p.cards.filter(c => (c.series ? visible(seriesInfo(c.series, 'library')) : visible(itemInfo(c.book!.item, 'library', kind, c.book!.seriesName)))) })).filter(p => p.cards.length > 0)
  const n = shown.reduce((sum, p) => sum + p.cards.length, 0)
  if (n === 0) return null
  return (
    <Lane label={label} rows={Math.min(rows, Math.max(1, ...shown.map(p => p.cards.length)))} count={n}>
      {shown.map(p => (
        <section key={p.key} className="lane-part" aria-label={bare ? undefined : partLabel(p.key, kind)}>
          {!bare && <h3><span>{partLabel(p.key, kind)}<small>{p.total}</small></span></h3>}
          <div className={`lane-books ${isSquare(kind) ? 'lane-square' : ''}`}>
            {p.cards.map(c => <div key={cardKey(c)} className="lane-cell"><OnShelf c={c} kind={kind} maker={maker} here={here} /></div>)}
            {p.total > p.cards.length && more && <div className="lane-cell">{more(<span className="card-img"><span>+{p.total - p.cards.length}</span></span>)}</div>}
          </div>
        </section>
      ))}
    </Lane>
  )
}

function Said({ b, kind }: { b: ShelfBlock; kind: LibraryKind }) {
  const forms = b.parts.filter(p => p.key === 'trilogy' || p.key === 'saga' || p.key === 'series').map(p => (p.key === 'trilogy' ? tn('{n} trilogie', '{n} trilogies', p.total) : p.key === 'saga' ? tn('{n} saga', '{n} sagas', p.total) : tn('{n} série', '{n} séries', p.total)))
  return <>{[...(b.type === 'series' ? [] : forms), countBooks(b.books, kind)].map(x => <span key={x}>{x}</span>)}</>
}

/** Where the name on a plate leads. */
export function PlateLink({ b, className, children }: { b: ShelfBlock; className?: string; children: ReactNode }) {
  if (b.id == null) return <span className={className}>{children}</span>
  const id = String(b.id)
  return b.type === 'series' ? <Link to="/series/$id" params={{ id }} className={className}>{children}</Link>
    : b.type === 'collection' ? <Link to="/group/$id" params={{ id }} className={className}>{children}</Link>
      : <Link to="/person/$id" params={{ id }} className={className}>{children}</Link>
}

/** One author, studio, collection or series, with its shelf. `onSeen`: it is the one in the middle of the screen. */
export function ShelfCase({ b, kind, rows, onSeen, onArrange, half }: { /** Shares its line with the next one. */ half?: boolean; b: ShelfBlock; kind: LibraryKind; rows: number; onSeen?: (b: ShelfBlock) => void; onArrange?: (b: ShelfBlock) => void }) {
  const el = useRef<HTMLElement>(null)
  useEffect(() => {
    if (!el.current || !onSeen) return
    const o = new IntersectionObserver(x => { if (x.some(e => e.isIntersecting)) onSeen(b) }, { rootMargin: '-38% 0px -58%' })
    o.observe(el.current)
    return () => o.disconnect()
  }, [b, onSeen])
  const person = b.type === 'author' || b.type === 'artist' || b.type === 'studio'
  const name = b.name ?? (b.type === 'alone' ? partLabel('alone', kind) : t('Auteur inconnu'))
  return (
    <article ref={el} className={`case ${person ? 'case-person' : ''} ${half ? 'case-half' : ''}`} onPointerEnter={onSeen ? () => onSeen(b) : undefined}>
      <header className="plate">
        {person && <PlateLink b={b} className="plate-face"><Portrait name={name} k={b.portrait} hash={b.blurhash} size={132} studio={b.type === 'studio'} /></PlateLink>}
        <div className="min-w-0">
          {b.within && <Link to="/group/$id" params={{ id: String(b.within.id) }} className="plate-within">{b.within.name}</Link>}
          <h2><PlateLink b={b}>{name}</PlateLink></h2>
          <div className="plate-said">
            {b.type === 'series' && <span>{t(FORM_NAMES[b.form ?? 'series'])}</span>}
            <Said b={b} kind={kind} />
            {years(b) && <span>{years(b)}</span>}
          </div>
          {b.type === 'series' && b.authors && !b.within?.personId && <p className="plate-by">{b.authors.split(',').slice(0, 2).join(', ')}</p>}
          {b.finished > 0 && b.books > 1 && <div className="plate-read" title={t('{n} sur {total} terminés', { n: b.finished, total: b.books })}><div className="meter"><span style={{ width: `${100 * b.finished / b.books}%` }} /></div></div>}
          {onArrange && (person || b.type === 'collection') && <button type="button" className="plate-tool" onClick={() => onArrange(b)} title={t('Ses étagères')} aria-label={`${t('Ses étagères')} : ${name}`}><SlidersHorizontal size={15} /></button>}
        </div>
      </header>
      <ShelfParts parts={b.parts} kind={kind} rows={b.rows || rows} maker={person} here={b.type === 'series'} label={name} more={x => <PlateLink b={b} className="card lane-more">{x}</PlateLink>} bare={b.type === 'series' || b.type === 'alone' || (b.parts.length === 1 && b.type !== 'collection')} />
    </article>
  )
}

/** Case after case. Two short ones that follow each other stand side by side where there is room. */
export function Cases({ items, ...rest }: { items: ShelfBlock[]; kind: LibraryKind; rows: number; onSeen?: (b: ShelfBlock) => void; onArrange?: (b: ShelfBlock) => void }) {
  const short = (b?: ShelfBlock) => !!b && b.parts.length === 1 && b.parts[0].cards.length <= 3
  const half = new Set<string>()
  for (let n = 0; n < items.length - 1; n++) if (short(items[n]) && short(items[n + 1])) { half.add(items[n].key); half.add(items[++n].key) }
  return <div className="cases">{items.map(b => <ShelfCase key={b.key} b={b} half={half.has(b.key)} {...rest} />)}</div>
}
