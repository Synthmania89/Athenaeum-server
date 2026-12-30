/** The text of a chapter as one string, and the way back from a place in it to a place in the page. */
export interface Flat {
  text: string; range: (from: number, to: number) => Range | null
  /** The letter of a place in the page, or -1. */
  place: (node: Node, offset: number) => number
  /** The letters of an element. */
  span: (el: Element) => { from: number; to: number } | null
}

const BLOCK = /^(p|div|h[1-6]|li|blockquote|pre|td|th|dt|dd|figcaption|section|article|aside|header|footer|tr|table|ul|ol|dl|figure|br|hr|body)$/i
const SKIP = /^(script|style|noscript|template|rt|rp)$/i

/** `blocks`: a new line between two paragraphs, so that a sentence never goes over from one to the next. */
export function flatten(root: Element, blocks = true): Flat {
  const doc = root.ownerDocument, nodes: { node: Text; at: number }[] = []
  let text = ''
  const walk = (el: Element) => {
    for (const n of el.childNodes) {
      if (n.nodeType === 3) { const s = n.nodeValue ?? ''; if (s) { nodes.push({ node: n as Text, at: text.length }); text += s.replace(/[\s\u00a0]/g, ' ') } }
      else if (n.nodeType === 1 && !SKIP.test((n as Element).localName)) {
        const block = blocks && BLOCK.test((n as Element).localName)
        if (block && text && !text.endsWith('\n')) text += '\n'
        walk(n as Element)
        if (block && text && !text.endsWith('\n')) text += '\n'
      }
    }
  }
  walk(root)
  const find = (pos: number, end: boolean): [Text, number] | null => {
    let a = 0, b = nodes.length - 1
    if (b < 0) return null
    while (a < b) { const m = (a + b + 1) >> 1; if (nodes[m].at < pos || !end && nodes[m].at === pos) a = m; else b = m - 1 }
    const { node, at } = nodes[a]
    return [node, Math.min(Math.max(0, pos - at), node.length)]
  }
  return {
    text,
    place: (node, offset) => {
      const one = nodes.find(x => x.node === node); if (one) return one.at + Math.min(offset, one.node.length)
      const child = node.childNodes[offset] ?? node, after = nodes.find(x => child === x.node || child.contains(x.node) || !!(child.compareDocumentPosition(x.node) & 4)); return after ? after.at : -1
    },
    span: el => { const mine = nodes.filter(x => el.contains(x.node)); return mine.length ? { from: mine[0].at, to: mine[mine.length - 1].at + mine[mine.length - 1].node.length } : null },
    range: (from, to) => {
      const a = find(from, false), b = find(to, true)
      if (!a || !b) return null
      try { const r = doc.createRange(); r.setStart(...a); r.setEnd(...b); return r } catch { return null }
    },
  }
}

/** Without accents nor capitals, letter for letter: the places stay the same. */
export function plain(s: string): string {
  let out = ''
  for (let i = 0; i < s.length; i++) { const c = s[i]; if (c < '\u0080') { out += c.toLowerCase(); continue } const d = c.normalize('NFD').replace(/\p{M}/gu, '').toLowerCase(); out += d.length === 1 ? d : c === '’' ? "'" : c }
  return out.replace(/’/g, "'")
}

export function sentences(text: string, lang?: string): { from: number; to: number }[] {
  const out: { from: number; to: number }[] = []
  const push = (from: number, to: number) => {
    while (from < to && /\s/.test(text[from])) from++
    while (to > from && /\s/.test(text[to - 1])) to--
    // A voice that comes from the network stops after a few seconds: a long sentence is cut where one breathes.
    while (to - from > 260) { const part = text.slice(from, from + 240), cut = Math.max(part.lastIndexOf(', '), part.lastIndexOf('; '), part.lastIndexOf(': '), part.lastIndexOf('、')), at = cut > 60 ? cut + 1 : Math.max(part.lastIndexOf(' '), 120); out.push({ from, to: from + at }); from += at; while (from < to && /\s/.test(text[from])) from++ }
    if (to > from && /[\p{L}\p{N}]/u.test(text.slice(from, to))) out.push({ from, to })
  }
  let at = 0
  for (const line of text.split('\n')) {
    if (line.trim()) {
      if ('Segmenter' in Intl) { let seg: Intl.Segmenter; try { seg = new Intl.Segmenter(lang || undefined, { granularity: 'sentence' }) } catch { seg = new Intl.Segmenter(undefined, { granularity: 'sentence' }) } for (const s of seg.segment(line)) push(at + s.index, at + s.index + s.segment.length) }
      else push(at, at + line.length)
    }
    at += line.length + 1
  }
  return out
}
