import { useState } from 'react'
import { savePref } from '../userPrefs'

/** How a text is set, over what its publisher wrote. An empty value leaves it as it is in the book. */
export interface Typeset { align: '' | 'justify' | 'start'; hyphens: '' | 'auto' | 'none'; letter: string; word: string; para: string; indent: string; margin: 'narrow' | 'normal' | 'wide'; flow: 'pages' | 'scroll'; bold: '' | '500' | '600' }
export const PLAIN: Typeset = { align: '', hyphens: '', letter: '', word: '', para: '', indent: '', margin: 'normal', flow: 'pages', bold: '' }
const K = 'ath.reader.epub.set'

export function useTypeset() {
  const [v, setV] = useState<Typeset>(() => { try { return { ...PLAIN, ...JSON.parse(localStorage.getItem(K) ?? '{}') as Partial<Typeset> } } catch { return PLAIN } })
  const set = (x: Partial<Typeset>) => setV(old => { const now = { ...old, ...x }; savePref(K, JSON.stringify(now)); return now })
  return [v, set] as const
}

/** The words of a chapter set again. What stands in the middle or at the end of the line (a title, a poem, a signature) stays there. */
export function typeset(doc: Document | undefined, s: Typeset, lang?: string) {
  if (!doc?.head) return
  let el = doc.getElementById('ath-set')
  if (!el) { el = doc.createElement('style'); el.id = 'ath-set'; doc.head.appendChild(el) }
  const text = 'html body p, html body li, html body blockquote, html body dd'
  const rules: string[] = []
  if (s.align) {
    el.textContent = ''
    for (const p of doc.querySelectorAll('p, li, blockquote, dd')) { const a = doc.defaultView?.getComputedStyle(p).textAlign; p.toggleAttribute('data-ath-keep', a === 'center' || a === 'right' || a === 'end') }
    rules.push(`:is(${text}):not([data-ath-keep]) { text-align: ${s.align} !important }`)
  }
  if (s.hyphens) rules.push(`${text} { hyphens: ${s.hyphens} !important; -webkit-hyphens: ${s.hyphens} !important }`)
  // Hyphens need to know the language, which many books only say once for the whole.
  if (s.hyphens === 'auto' && lang && !doc.documentElement.lang) doc.documentElement.lang = lang
  if (s.letter) rules.push(`html body *:not(pre):not(code) { letter-spacing: ${s.letter}em !important }`)
  if (s.word) rules.push(`html body *:not(pre):not(code) { word-spacing: ${s.word}em !important }`)
  if (s.para) rules.push(`html body p { margin-block: 0 ${s.para}em !important }`)
  if (s.indent) rules.push(`html body p:not([data-ath-keep]) { text-indent: ${s.indent}em !important }`)
  if (s.bold) rules.push(`html body :is(p, li, blockquote, dd):not(b, strong, h1, h2, h3) { font-weight: ${s.bold} !important }`)
  el.textContent = rules.join('\n')
}

// ------------------------------------------------------------------ where a finger turns the page

/** "edges": the right side goes on, the left one comes back. "left": the other way round, for whoever holds the book in the left hand. "all": anywhere goes on. */
export type Taps = 'edges' | 'left' | 'all'
export const TAPS: [Taps, string, string][] = [['edges', 'Les bords', 'À droite la suite, à gauche le retour'], ['left', 'Main gauche', 'À gauche la suite, à droite le retour'], ['all', 'Toute la page', 'Partout la suite ; en haut, les réglages']]
export function useTaps() {
  const [v, setV] = useState<Taps>(() => { try { const x = localStorage.getItem('ath.reader.taps'); return x === 'left' || x === 'all' ? x : 'edges' } catch { return 'edges' } })
  return [v, (x: Taps) => { setV(x); savePref('ath.reader.taps', x) }] as const
}
/** What a tap means: a page on, a page back, or the bars. `x`, `y`: from 0 to 1. `side`: how much of each edge turns. */
export function tapped(taps: Taps, x: number, y: number, rtl: boolean, side = .3): 'next' | 'prev' | 'bars' {
  if (taps === 'all') return y < .16 ? 'bars' : 'next'
  if (x > side && x < 1 - side) return 'bars'
  const right = x >= 1 - side
  return right !== rtl !== (taps === 'left') ? 'next' : 'prev'
}
