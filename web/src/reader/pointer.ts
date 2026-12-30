import type { Book, Rendition } from 'epubjs'

/**
 * A place in a book the way KOReader writes it: /body/DocFragment[12]/body/div[2]/p[3]/text().120 is a letter of a paragraph of the twelfth
 * file. The web reader writes its own places as CFIs; these two turn one into the other, so a book goes on from one device to the next.
 */
interface Section { load(request: unknown): Promise<unknown>; unload(): void; document?: Document; cfiFromElement(el: Element): string; cfiFromRange(r: Range): string }

export async function cfiFromPointer(book: Book, pointer: string): Promise<string | null> {
  const m = /^\/body\/DocFragment(?:\[(\d+)\])?(.*)$/.exec(pointer)
  if (!m) return null
  const section = (book.spine as unknown as { get(n: number): Section | null }).get(Number(m[1] ?? 1) - 1)
  if (!section) return null
  try {
    await section.load(book.load.bind(book))
    const doc = section.document
    if (!doc) return null
    const { at, letter } = nodeOf(doc, m[2] ?? '')
    if (at.nodeType === 3) {
      const r = doc.createRange()
      r.setStart(at, Math.min(letter, at.nodeValue?.length ?? 0))
      r.collapse(true)
      return section.cfiFromRange(r)
    }
    return section.cfiFromElement(at === doc.documentElement ? doc.body ?? doc.documentElement : at as Element)
  } catch { return null } finally { section.unload() }
}

/** The paragraph that holds a place, for KOReader. The first of the file when the page cannot tell. */
export function pointerFromCfi(rendition: Rendition, cfi: string): string | undefined {
  const file = /^epubcfi\(\/\d+\/(\d+)/.exec(cfi)
  if (!file) return undefined
  const start = `/body/DocFragment[${Math.max(1, Math.floor(Number(file[1]) / 2))}]/body`
  try {
    const range = rendition.getRange(cfi) as Range | null
    let el = range?.startContainer as Node | null | undefined
    if (el?.nodeType === 3) el = el.parentNode
    const steps: string[] = []
    while (el && el.nodeType === 1 && (el as Element).localName.toLowerCase() !== 'body') {
      const e = el as Element
      let n = 1
      for (let s = e.previousElementSibling; s; s = s.previousElementSibling) if (s.localName === e.localName) n++
      steps.unshift(`${e.localName.toLowerCase()}[${n}]`)
      el = e.parentNode
    }
    return el ? `${start}/${steps.join('/')}${steps.length ? '.0' : ''}`.replace(/\/$/, '') : start
  } catch { return start }
}

/** The node and the letter of a place, or the nearest thing to it. */
function nodeOf(doc: Document, steps: string): { at: Node; letter: number; whole: boolean } {
  let at: Node = doc.documentElement, letter = 0, whole = true
  for (const step of steps.split('/').filter(Boolean)) {
    const s = /^([\w:-]+|text\(\))(?:\[(\d+)\])?(?:\.(\d+))?$/.exec(step)
    if (!s) { whole = false; break }
    const text = s[1] === 'text()'
    const like = [...at.childNodes].filter(c => (text ? c.nodeType === 3 && !!c.nodeValue?.trim() : c.nodeType === 1 && (c as Element).localName.toLowerCase() === s[1].toLowerCase()))
    const next = like[Number(s[2] ?? 1) - 1]
    // The two programs may not build quite the same tree: the nearest thing around the place will do.
    if (!next) { whole = false; break }
    at = next
    if (text) letter = Number(s[3] ?? 0)
  }
  return { at, letter, whole }
}

/** The file of a book (from 0) that a place is in. */
export const partOf = (pointer: string | null | undefined) => { const m = /^\/body\/DocFragment(?:\[(\d+)\])?/.exec(pointer ?? ''); return m ? Number(m[1] ?? 1) - 1 : -1 }
/** The words that a device marked, in the page of their chapter. */
export function rangeOf(doc: Document, from: string, to: string | null | undefined): Range | null {
  const cut = (p: string) => nodeOf(doc, p.replace(/^\/body\/DocFragment(?:\[\d+\])?/, '')), a = cut(from), b = to ? cut(to) : null
  if (!a.whole || a.at.nodeType !== 3 || !b?.whole || b.at.nodeType !== 3) return null
  try { const r = doc.createRange(); r.setStart(a.at, Math.min(a.letter, a.at.nodeValue!.length)); r.setEnd(b.at, Math.min(b.letter, b.at.nodeValue!.length)); return r.collapsed ? null : r } catch { return null }
}
/** The two ends of chosen words, letter for letter: for the devices that will show them too. */
export function pointersOf(range: Range, part: number): { pointer: string; pointerEnd: string } | null {
  const write = (node: Node, offset: number): string | null => {
    // An end that falls between two pieces of the page: the letter that is next to it.
    if (node.nodeType !== 3) { const w = document.createTreeWalker(node.childNodes[offset] ?? node, 4), t = w.root.nodeType === 3 ? w.root : w.nextNode(); if (!t) return null; node = t; offset = 0 }
    const same = [...node.parentNode!.childNodes].filter(c => c.nodeType === 3 && !!c.nodeValue?.trim()), n = same.indexOf(node as ChildNode); if (n < 0) return null
    const steps = [`text()[${n + 1}].${offset}`]
    for (let e = node.parentElement; e && e.localName.toLowerCase() !== 'body'; e = e.parentElement) { let k = 1; for (let s = e.previousElementSibling; s; s = s.previousElementSibling) if (s.localName === e.localName) k++; steps.unshift(`${e.localName.toLowerCase()}[${k}]`) }
    return `/body/DocFragment[${part + 1}]/body/${steps.join('/')}`
  }
  const a = write(range.startContainer, range.startOffset), b = write(range.endContainer, range.endOffset)
  return a && b ? { pointer: a, pointerEnd: b } : null
}
