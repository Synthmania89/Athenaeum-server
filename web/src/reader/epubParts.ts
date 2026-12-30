import type { Book, NavItem } from 'epubjs'
import type { ItemDetail } from '../api'
import type { Mark } from './sync'

/** Letters per step when a book is cut to measure percentages (about 40 seconds read aloud). */
export const CUT = 600
/** Cutting reads the whole book, which takes a few seconds, so the result is kept (the last 12 books). */
export const cuts = {
  key: (item: ItemDetail) => `ath.epubcuts.${item.card.id}.${item.version}.${CUT}`,
  load(item: ItemDetail) { try { return localStorage.getItem(this.key(item)) } catch { return null } },
  save(item: ItemDetail, json: string) {
    try {
      const list = (JSON.parse(localStorage.getItem('ath.epubcuts') ?? '[]') as string[]).filter(k => k !== this.key(item))
      for (const old of list.splice(11)) localStorage.removeItem(old)
      for (;;) {
        try { localStorage.setItem(this.key(item), json); break } catch (e) {
          // Storage full: drop the oldest books first.
          const old = list.pop()
          if (!old) throw e
          localStorage.removeItem(old)
        }
      }
      localStorage.setItem('ath.epubcuts', JSON.stringify([this.key(item), ...list]))
    } catch { /* storage off: cut again next time */ }
  },
}
export const fileOf = (href: string) => href.split('#')[0]
export type Sec = { cfiBase: string; href: string; load: (f: unknown) => Promise<Element>; unload: () => void; document?: Document; cfiFromElement: (e: Element) => string; cfiFromRange: (r: Range) => string; index: number; linear?: boolean }
/** The file a table-of-contents entry points to. Its path may be relative to another folder than the spine's. */
export function sectionOf(b: Book, href: string): Sec | null {
  const file = decodeURIComponent(fileOf(href)).replace(/^(\.\.?\/)+/, '')
  const spine = b.spine as unknown as { get: (h: string) => Sec | null; spineItems: Sec[] }
  return spine.get(file) ?? spine.get(fileOf(href)) ?? spine.spineItems.find(x => decodeURIComponent(x.href).endsWith(`/${file}`) || file.endsWith(`/${decodeURIComponent(x.href)}`)) ?? null
}
export const entries = (items: NavItem[]): NavItem[] => items.flatMap(n => [n, ...entries(n.subitems ?? [])])

/** Each chapter of the table of contents with the share of the book before it. */
export async function chapterMarks(b: Book): Promise<Mark[]> {
  const list = entries(b.navigation?.toc ?? [])
  const perFile = new Map<string, number>()
  for (const n of list) perFile.set(fileOf(n.href), (perFile.get(fileOf(n.href)) ?? 0) + 1)
  const marks: Mark[] = []
  for (const n of list) {
    const sec = sectionOf(b, n.href)
    if (!sec) continue
    let cfi = `epubcfi(${sec.cfiBase}!/4/2/1:0)`
    const id = n.href.split('#')[1]
    // Several chapters in one file: look for the heading each one points to.
    if (id && (perFile.get(fileOf(n.href)) ?? 0) > 1) {
      const shown = !!sec.document
      try {
        const root = await sec.load(b.load.bind(b))
        const el = root.ownerDocument?.getElementById(decodeURIComponent(id))
        if (el) cfi = sec.cfiFromElement(el)
      } catch { /* the start of the file is close enough */ }
      if (!shown && list[list.indexOf(n) + 1] && fileOf(list[list.indexOf(n) + 1].href) !== fileOf(n.href)) sec.unload()
    }
    marks.push({ label: n.label.trim(), pct: b.locations.percentageFromCfi(cfi), href: n.href })
  }
  return marks
}

/** Where the text is, chapter by chapter, for the voice, the search and the notes. */
export const spineOf = (b: Book) => (b.spine as unknown as { spineItems: Sec[] }).spineItems
/** The entry of the table of contents a file belongs to: its own, or the last one before it. */
export function titleOf(b: Book, index: number): string {
  const all = entries(b.navigation?.toc ?? []).map(n => ({ n, at: sectionOf(b, n.href)?.index ?? -1 })).filter(x => x.at >= 0 && x.at <= index)
  return all.sort((a, c) => c.at - a.at)[0]?.n.label.trim() ?? ''
}
