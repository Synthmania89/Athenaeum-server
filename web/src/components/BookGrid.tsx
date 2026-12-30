import { useWindowVirtualizer } from '@tanstack/react-virtual'
import { useEffect, useLayoutEffect, useMemo, useRef, useState } from 'react'
import type { LibraryKind, PagedSeries } from '../api'
import { useLook } from '../cardSize'
import { t } from '../i18n'
import { fitCards } from './CardGrid'
import { SeriesPoster } from './Cards'
import { catchPick, usePicks } from '../picks'
import { Owl } from './Logo'

/** Covers side by side, as many as there are: only those that are on the screen exist. */
export function BookGrid({ items, square, kind }: { items: PagedSeries['items']; square: boolean; kind?: LibraryKind }) {
  const box = useRef<HTMLDivElement>(null), p = usePicks()
  const [width, setWidth] = useState(1200)
  const [offset, setOffset] = useState(0)
  useLayoutEffect(() => {
    const el = box.current
    if (!el) return
    const ro = new ResizeObserver(() => { setWidth(el.clientWidth); setOffset(el.getBoundingClientRect().top + window.scrollY) })
    ro.observe(el)
    return () => ro.disconnect()
  }, [])
  const { scale, density, captions } = useLook()
  const { cols, gap, real, rowGap } = fitCards(width, square, scale)
  const dense = density === 'compact'
  const rowH = (square ? real : real * 1.5) + (captions === 'none' ? 6 : captions === 'title' ? 36 : dense ? 46 : 56)
  const rows = useMemo(() => Math.ceil(items.length / cols), [items.length, cols])
  // The name of a trilogy, the volume and the title take three lines.
  const tall = (r: number) => !dense && captions !== 'none' && items.slice(r * cols, r * cols + cols).some(s => s.only)
  const v = useWindowVirtualizer({ count: rows, estimateSize: r => rowH + rowGap + (tall(r) ? 42 : 0), overscan: 4, scrollMargin: offset })
  useEffect(() => { v.measure() }, [rowH, rowGap, v, items, cols])

  if (items.length === 0) return <div className="py-14 text-center text-dim"><Owl pose={square ? 'listening' : 'searching'} size={220} className="mb-3" />{t('Aucune série.')}</div>
  return (
    <div ref={box} className="relative pb-10" data-picking={p.on()} onClickCapture={catchPick(items)} style={{ height: v.getTotalSize() }}>
      {v.getVirtualItems().map(r => (
        <div key={r.key} className="absolute inset-x-0 grid" style={{ transform: `translateY(${r.start - offset}px)`, gridTemplateColumns: `repeat(${cols}, minmax(0, ${real}px))`, columnGap: gap }}>
          {items.slice(r.index * cols, r.index * cols + cols).map(s => (
            <div key={s.id} className="ath-cell" data-pick={s.id} data-picked={p.has(s.id)}><SeriesPoster s={s} square={square} kind={kind} /></div>
          ))}
        </div>
      ))}
    </div>
  )
}
