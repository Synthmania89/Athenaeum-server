import { Link } from '@tanstack/react-router'
import { useWindowVirtualizer } from '@tanstack/react-virtual'
import { ArrowDown, ArrowUp, Check } from 'lucide-react'
import { useLayoutEffect, useRef, useState } from 'react'
import type { LibraryKind, SeriesCard } from '../api'
import { useLook } from '../cardSize'
import { getLang, t, tn } from '../i18n'
import { seriesLabel } from '../titles'
import { catchPick, usePicks } from '../picks'
import { Img } from './Img'

/** What a column is called, and which order of the library it stands for. */
const COLUMNS = [['name', 'Titre', 'bl-name'], ['author', 'Auteur', 'bl-by'], ['count', 'Tomes', 'bl-n'], ['year', 'Année', 'bl-year'], [null, 'Format', 'bl-format'], ['rating', 'Note', 'bl-stars'], ['added', 'Ajouté', 'bl-day'], [null, 'Avancement', 'bl-read']] as const

/** A library as lines: one for each series or book, twenty of them on a screen. Its columns put it in order. */
export function BookList({ items, square, sort, dir, onSort }: { items: SeriesCard[]; square: boolean; kind?: LibraryKind; sort: string; dir: 'asc' | 'desc'; onSort: (key: string) => void }) {
  const p = usePicks(), box = useRef<HTMLDivElement>(null), [offset, setOffset] = useState(0)
  const { density } = useLook(), height = density === 'compact' ? 38 : 54
  useLayoutEffect(() => {
    const el = box.current
    if (!el) return
    const look = () => setOffset(el.getBoundingClientRect().top + window.scrollY); look()
    const o = new ResizeObserver(look); o.observe(document.body)
    return () => o.disconnect()
  }, [])
  const v = useWindowVirtualizer({ count: items.length, estimateSize: () => height, overscan: 12, scrollMargin: offset })
  useLayoutEffect(() => { v.measure() }, [height, v])
  return (
    <div className="booklist" role="table" aria-rowcount={items.length} data-square={square}>
      <div className="bl-line bl-head" role="row">
        <span aria-hidden />
        {COLUMNS.map(([key, name, cell]) => {
          const on = key != null && key === sort
          return <span key={name} role="columnheader" className={cell} aria-sort={on ? (dir === 'asc' ? 'ascending' : 'descending') : undefined}>
            {key ? <button onClick={() => onSort(key)}>{t(name)}{on && (dir === 'asc' ? <ArrowUp size={13} /> : <ArrowDown size={13} />)}</button> : t(name)}
          </span>
        })}
      </div>
      <div ref={box} className="relative" data-picking={p.on()} onClickCapture={catchPick(items)} style={{ height: v.getTotalSize() }}>
        {v.getVirtualItems().map(r => {
          const s = items[r.index], pct = Math.round(s.readPercent * 100), name = seriesLabel(s)
          const to = s.itemId ? { to: '/item/$id', params: { id: String(s.itemId) } } as const : { to: '/series/$id', params: { id: String(s.id) } } as const
          return (
            <Link key={s.id} {...to} role="row" className="bl-line" data-pick={s.id} data-picked={p.has(s.id)} style={{ height, transform: `translateY(${r.start - offset}px)` }}>
              <span className="bl-cover"><Img k={s.cover} hash={s.blurhash} width={200} alt="" title={name} className="h-full w-full" /></span>
              <span role="cell" className="bl-name"><b title={name}>{name}</b><small>{s.authors?.split(',').slice(0, 2).join(', ')}</small></span>
              <span role="cell" className="bl-by" title={s.authors ?? undefined}>{s.authors?.split(',').slice(0, 2).join(', ')}</span>
              <span role="cell" className="bl-n">{s.itemCount > 1 ? tn('{n} tome', '{n} tomes', s.itemCount) : ''}</span>
              <span role="cell" className="bl-year">{s.year}</span>
              <span role="cell" className="bl-format">{(s.formats ?? []).slice(0, 2).map(f => <i key={f} data-format={f.toLowerCase()}>{f}</i>)}</span>
              <span role="cell" className="bl-stars">{s.rating ? s.rating.toFixed(1) : ''}</span>
              <span role="cell" className="bl-day">{s.addedAt ? new Date(s.addedAt).toLocaleDateString(getLang(), { day: 'numeric', month: 'short', year: '2-digit' }) : ''}</span>
              <span role="cell" className="bl-read">{pct >= 100 ? <em><Check size={14} strokeWidth={3} />{t('Lu')}</em> : pct > 0 ? <><u><i style={{ width: `${pct}%` }} /></u>{pct} %</> : null}</span>
            </Link>
          )
        })}
      </div>
    </div>
  )
}
