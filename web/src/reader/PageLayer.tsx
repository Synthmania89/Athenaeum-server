import { useQuery } from '@tanstack/react-query'
import { MessageSquareText } from 'lucide-react'
import { memo, useLayoutEffect, useRef, useState, type RefObject } from 'react'
import { api } from '../api'
import { INKS, isBookmark, type Passage } from './passages'

export type Box = [number, number, number, number]
export const boxesOf = (s: string | null): Box[] => (s ?? '').split(';').map(b => b.split(',').map(Number) as Box).filter(b => b.length === 4 && b.every(Number.isFinite))
export const boxesTo = (all: Box[]) => all.slice(0, 200).map(b => b.map(v => Number(v.toFixed(5))).join(',')).join(';')
const at = ([x, y, w, h]: Box) => ({ left: `${x * 100}%`, top: `${y * 100}%`, width: `${w * 100}%`, height: `${h * 100}%` })

type Line = [string, number, number, number, number]
let pen: CanvasRenderingContext2D | null = null
/** How wide a text is, in letters one pixel high. */
const wide = (s: string) => { pen ??= document.createElement('canvas').getContext('2d'); if (!pen) return s.length * .5; pen.font = '100px sans-serif'; return pen.measureText(s).width / 100 || 1 }

/** The words of a PDF page, seen through, right over the picture of them: they can be chosen, copied and marked like any text. */
const Words = memo(function Words({ id, page, version, w, h }: { id: number; page: number; version: string; w: number; h: number }) {
  const { data } = useQuery({ queryKey: ['pagetext', id, version, page], queryFn: () => api.get<Line[]>(`api/items/${id}/text/${page}`), staleTime: Infinity, gcTime: 120_000 })
  return <div className="page-words" data-page-words={page}>{data?.map(([text, x, y, lw, lh], n) => {
    const size = Math.max(4, lh * h), scale = lw * w / (wide(text) * size)
    return <span key={n} data-word style={{ left: x * w, top: y * h, fontSize: size, lineHeight: 1.15, transform: `scaleX(${scale})` }}>{text}{'\n'}</span>
  })}</div>
})

export interface LayerProps { id: number; page: number; version: string; words: boolean; marks: Passage[]; found: Box[] | undefined; here: Box[] | undefined; onNote: (p: Passage) => void }
/** What is drawn over a page: its words, what is marked, what was found. It follows the picture, whatever its size. */
export function PageLayer({ image, ...p }: LayerProps & { image: RefObject<HTMLImageElement | null> | (() => HTMLImageElement | null) }) {
  const [box, setBox] = useState<{ x: number; y: number; w: number; h: number } | null>(null), self = useRef<HTMLDivElement>(null)
  useLayoutEffect(() => {
    const im = typeof image === 'function' ? image() : image.current
    if (!im) return
    const look = () => { const b = { x: im.offsetLeft, y: im.offsetTop, w: im.offsetWidth, h: im.offsetHeight }; setBox(o => (o && o.x === b.x && o.y === b.y && o.w === b.w && o.h === b.h ? o : b)) }
    look()
    const ro = new ResizeObserver(look); ro.observe(im); if (im.parentElement) ro.observe(im.parentElement); if (im.offsetParent) ro.observe(im.offsetParent)
    im.addEventListener('load', look)
    return () => { ro.disconnect(); im.removeEventListener('load', look) }
  })
  if (!box || box.w < 20) return null
  const notes = p.marks.filter(m => !m.boxes && (m.note || !isBookmark(m)))
  return (
    <div ref={self} className="page-layer" data-layer={p.page} style={{ left: box.x, top: box.y, width: box.w, height: box.h }}>
      {p.marks.flatMap(m => boxesOf(m.boxes).map((b, n) => <i key={`${m.id}.${n}`} className={`page-mark page-${m.style}`} style={{ ...at(b), '--ink': INKS[m.color] } as React.CSSProperties} />))}
      {p.found?.map((b, n) => <i key={`f${n}`} className="page-found" style={at(b)} />)}
      {p.here?.map((b, n) => <i key={`h${n}`} className="page-found page-here" style={at(b)} />)}
      {p.words && <Words id={p.id} page={p.page} version={p.version} w={box.w} h={box.h} />}
      {notes.length > 0 && <button className="page-note" onClick={e => { e.stopPropagation(); p.onNote(notes[0]) }} title={notes.map(n => n.note).filter(Boolean).join('\n')} aria-label={notes[0].note ?? ''}><MessageSquareText size={16} /></button>}
    </div>
  )
}

/** The words that are chosen on a page, with the rectangles they fill, from 0 to 1. */
export function chosenWords(): { page: number; text: string; boxes: Box[]; rect: DOMRect; sentence: string | null } | null {
  const s = window.getSelection()
  if (!s || s.isCollapsed || !s.rangeCount) return null
  const range = s.getRangeAt(0), start = range.startContainer, el = (start.nodeType === 1 ? start as Element : start.parentElement)?.closest<HTMLElement>('[data-page-words]')
  const text = s.toString().replace(/-\n(?=\p{Ll})/gu, '').replace(/\s+/g, ' ').trim()
  if (!el || !text) return null
  const l = el.getBoundingClientRect(), boxes: Box[] = []
  for (const r of range.getClientRects()) {
    if (r.width < 1 || r.height < 1 || r.left > l.right || r.top > l.bottom || r.right < l.left || r.bottom < l.top) continue
    const b: Box = [(r.left - l.left) / l.width, (r.top - l.top) / l.height, r.width / l.width, r.height / l.height], last = boxes[boxes.length - 1]
    if (last && Math.abs(last[1] - b[1]) < b[3] * .5 && b[0] <= last[0] + last[2] + .02) { const right = Math.max(last[0] + last[2], b[0] + b[2]); last[0] = Math.min(last[0], b[0]); last[2] = right - last[0] } else boxes.push(b)
  }
  const all = (el.textContent ?? '').replace(/\s+/g, ' '), n = all.indexOf(text), from = n < 0 ? -1 : Math.max(all.lastIndexOf('. ', n), all.lastIndexOf('! ', n), all.lastIndexOf('? ', n)), to = n < 0 ? -1 : all.slice(n + text.length).search(/[.!?]\s/)
  return { page: Number(el.dataset.pageWords), text, boxes, rect: range.getBoundingClientRect(), sentence: n < 0 ? null : all.slice(from < 0 ? 0 : from + 2, to < 0 ? undefined : n + text.length + to + 1).trim().slice(0, 600) }
}
/** The marked words under a point of the window. */
export function markUnder(x: number, y: number, all: Passage[]): { passage: Passage; rect: DOMRect } | null {
  for (const layer of document.querySelectorAll<HTMLElement>('[data-layer]')) {
    const l = layer.getBoundingClientRect(); if (x < l.left || x > l.right || y < l.top || y > l.bottom) continue
    const px = (x - l.left) / l.width, py = (y - l.top) / l.height, page = Number(layer.dataset.layer)
    for (const m of all) if (m.page === page) for (const [a, b, w, h] of boxesOf(m.boxes)) if (px >= a && px <= a + w && py >= b && py <= b + h) return { passage: m, rect: new DOMRect(l.left + a * l.width, l.top + b * l.height, w * l.width, h * l.height) }
  }
  return null
}

/** The pages in small, to go straight to one that is known by its look. */
export function Thumbs({ count, url, at: now, marked, onPick, square }: { count: number; url: (n: number) => string; at: number[]; marked: Set<number>; onPick: (n: number) => void; square?: boolean }) {
  const box = useRef<HTMLDivElement>(null)
  useLayoutEffect(() => { box.current?.querySelector('[aria-current]')?.scrollIntoView({ block: 'center' }) }, [])
  return <div ref={box} className="thumbs">{Array.from({ length: count }, (_, n) => (
    <button key={n} aria-current={now.includes(n) || undefined} onClick={() => onPick(n)} style={square ? { aspectRatio: 1 } : undefined}><img src={url(n)} alt="" loading="lazy" draggable={false} /><small>{n + 1}</small>{marked.has(n) && <i />}</button>))}</div>
}
