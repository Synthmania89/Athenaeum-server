import { useQuery, useQueryClient } from '@tanstack/react-query'
import { useCallback, useMemo } from 'react'
import type { Contents } from 'epubjs'
import { api } from '../api'
import { partOf, rangeOf } from './pointer'

export const COLORS = ['yellow', 'green', 'blue', 'pink', 'violet'] as const
export type Color = (typeof COLORS)[number]
export const COLOR_NAMES: Record<Color, string> = { yellow: 'Jaune', green: 'Vert', blue: 'Bleu', pink: 'Rose', violet: 'Violet' }
export const INKS: Record<Color, string> = { yellow: '#f5c518', green: '#43c26b', blue: '#4aa3f0', pink: '#ef6aa5', violet: '#a07cf0' }
export const STYLES = ['fill', 'line', 'wave', 'strike'] as const
export type Style = (typeof STYLES)[number]
export const STYLE_NAMES: Record<Style, string> = { fill: 'Surligné', line: 'Souligné', wave: 'Ondulé', strike: 'Barré' }

/** What somebody marked: words, a page, a moment. With neither words nor a note, it is a bookmark. */
export interface Passage {
  id: number; itemId: number; seriesId: number; book: string; cfi: string | null; pointer: string | null; pointerEnd?: string | null; page: number | null; boxes: string | null; position: number | null; percent: number
  chapter: string | null; text: string | null; note: string | null; color: Color; style: Style; via: string; createdAt: string; updatedAt: string; deletedAt: string | null
}
export type NewPassage = Partial<Pick<Passage, 'cfi' | 'page' | 'boxes' | 'position' | 'percent' | 'chapter' | 'text' | 'note' | 'color' | 'style' | 'pointer' | 'pointerEnd'>>

export const isBookmark = (p: Passage) => !p.text && !p.boxes

/** The passages of a book, and what changes them. Everything shows at once; what the server refuses is put back. */
export function usePassages(itemId: number) {
  const qc = useQueryClient(), key = useMemo(() => ['marks', itemId], [itemId])
  const { data } = useQuery({ queryKey: key, queryFn: () => api.get<Passage[]>(`api/items/${itemId}/marks`), staleTime: 30_000 })
  const show = useCallback((f: (all: Passage[]) => Passage[]) => qc.setQueryData<Passage[]>(key, old => f(old ?? []).sort((a, b) => a.percent - b.percent || a.id - b.id)), [qc, key])
  const again = useCallback(() => void qc.invalidateQueries({ queryKey: ['marks'] }), [qc])
  const add = useCallback(async (p: NewPassage) => { const made = await api.post<Passage>(`api/items/${itemId}/marks`, p); show(all => [...all, made]); return made }, [itemId, show])
  const change = useCallback(async (id: number, p: NewPassage) => { show(all => all.map(x => (x.id === id ? { ...x, ...p } as Passage : x))); try { await api.put(`api/me/marks/${id}`, p) } finally { again() } }, [show, again])
  const remove = useCallback(async (id: number) => { show(all => all.filter(x => x.id !== id)); try { await api.del(`api/me/marks/${id}`) } finally { again() } }, [show, again])
  const restore = useCallback(async (id: number) => { await api.post('api/me/marks/many', { ids: [id], do: 'restore' }); again() }, [again])
  return { all: data ?? NONE, add, change, remove, restore }
}
const NONE: Passage[] = []
export type Passages = ReturnType<typeof usePassages>

// ------------------------------------------------------------------ drawn in the text

// The browser paints ranges of text without touching the page: a place in the book stays the same place, and the publisher's page stays whole.
type Painter = { Highlight: new (...r: Range[]) => object; CSS: { highlights: { set(k: string, h: object): void; delete(k: string): void; clear(): void } } }
const painter = (doc: Document) => { const w = doc.defaultView as unknown as Painter | null; return w && 'Highlight' in w && w.CSS?.highlights ? w : null }
export const canPaint = () => 'Highlight' in window

const RULES = COLORS.flatMap(c => {
  const ink = INKS[c], name = (s: Style) => `::highlight(ath-${c}-${s})`, line = (kind: string) => `text-decoration: ${kind} ${ink}; text-decoration-thickness: .12em; text-underline-offset: .18em`
  return [`${name('fill')} { background-color: color-mix(in srgb, ${ink} 40%, transparent) }`, `${name('line')} { ${line('underline solid')} }`, `${name('wave')} { ${line('underline wavy')} }`, `${name('strike')} { ${line('line-through solid')} }`]
}).join('\n') + `\n::highlight(ath-found) { background-color: color-mix(in srgb, #ff9f1a 34%, transparent) }\n::highlight(ath-here) { background-color: #ff9f1a; color: #1b1200 }\n::highlight(ath-voice) { background-color: color-mix(in srgb, #4aa3f0 32%, transparent) }`

function rules(doc: Document) {
  if (!doc.head || doc.getElementById('ath-marks')) return
  const el = doc.createElement('style'); el.id = 'ath-marks'; el.textContent = RULES; doc.head.appendChild(el)
}

export interface Drawn { passage: Passage; range: Range }
/** Draws the passages of a chapter that is open, and says where they are. */
export function draw(c: Contents, all: Passage[]): Drawn[] {
  const doc = c.document, w = painter(doc), base = (c as unknown as { cfiBase: string }).cfiBase, out: Drawn[] = []
  for (const p of all) {
    // Marked on an e-reader: its own way of saying where.
    if (!p.cfi && p.pointer && partOf(p.pointer) === c.sectionIndex) { const range = rangeOf(doc, p.pointer, p.pointerEnd); if (range) out.push({ passage: p, range }); continue }
    if (!p.cfi?.startsWith(`epubcfi(${base}!`)) continue
    try { const range = c.range(p.cfi) as unknown as Range | null; if (range && !range.collapsed) out.push({ passage: p, range }) } catch { /* the file changed: it stays in the list */ }
  }
  if (!w) return out
  rules(doc)
  for (const color of COLORS) for (const style of STYLES) {
    const some = out.filter(d => d.passage.color === color && d.passage.style === style && d.passage.text).map(d => d.range)
    if (some.length) w.CSS.highlights.set(`ath-${color}-${style}`, new w.Highlight(...some)); else w.CSS.highlights.delete(`ath-${color}-${style}`)
  }
  return out
}
/** For a moment: the words that were looked for, the sentence that is being read aloud. */
export function flag(doc: Document | undefined, name: 'found' | 'here' | 'voice', ranges: Range[]) {
  const w = doc && painter(doc)
  if (!doc || !w) return
  rules(doc)
  if (ranges.length) w.CSS.highlights.set(`ath-${name}`, new w.Highlight(...ranges)); else w.CSS.highlights.delete(`ath-${name}`)
}

/** The letter under the finger, in the page of the chapter. */
function letterAt(doc: Document, x: number, y: number): { node: Node; offset: number } | null {
  const d = doc as unknown as { caretPositionFromPoint?: (x: number, y: number) => { offsetNode: Node; offset: number } | null; caretRangeFromPoint?: (x: number, y: number) => Range | null }
  const p = d.caretPositionFromPoint?.(x, y); if (p) return { node: p.offsetNode, offset: p.offset }
  const r = d.caretRangeFromPoint?.(x, y); return r ? { node: r.startContainer, offset: r.startOffset } : null
}
export function passageAt(doc: Document, drawn: Drawn[], x: number, y: number): Passage | null {
  if (drawn.length === 0) return null
  const at = letterAt(doc, x, y); if (!at) return null
  const hit = drawn.filter(d => { try { return d.range.isPointInRange(at.node, at.offset) } catch { return false } })
    // The letter nearest to an empty margin is not under the finger.
    .find(d => [...d.range.getClientRects()].some(r => x >= r.left - 3 && x <= r.right + 3 && y >= r.top - 3 && y <= r.bottom + 3))
  return hit?.passage ?? null
}
export function wordAt(doc: Document, x: number, y: number): Range | null {
  const at = letterAt(doc, x, y); if (!at || at.node.nodeType !== 3) return null
  const s = at.node.nodeValue ?? '', letter = /[\p{L}\p{N}\p{M}'’-]/u
  let a = at.offset, b = at.offset
  while (a > 0 && letter.test(s[a - 1])) a--
  while (b < s.length && letter.test(s[b])) b++
  if (a === b) return null
  const r = doc.createRange(); r.setStart(at.node, a); r.setEnd(at.node, b); return r
}

/** Where a piece of a chapter is on the screen, in the coordinates of the window. */
export function onScreen(doc: Document, range: Range): DOMRect {
  const frame = doc.defaultView?.frameElement as HTMLElement | null, r = range.getBoundingClientRect()
  if (!frame) return r
  const f = frame.getBoundingClientRect(), k = f.width / (frame.offsetWidth || f.width || 1)
  return new DOMRect(f.left + r.left * k, f.top + r.top * k, r.width * k, r.height * k)
}
