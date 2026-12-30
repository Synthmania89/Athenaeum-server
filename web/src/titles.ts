import type { ItemCard, LibraryKind, SeriesCard } from './api'
import { locale, t } from './i18n'

// How a book is called: "The Farseer Trilogy Volume.1 Assassin's Apprentice". The series of books it belongs to, its place there and its own
// title, in the order an administrator chose. The server does the same thing for other apps (Data/Titles.cs).

export type TitlePart = 'saga' | 'volume' | 'title'
export const TITLE_ORDER: TitlePart[] = ['saga', 'volume', 'title']

let order = TITLE_ORDER
/** The choice of the administrators, which comes with the state of the server. */
export function setTitleOrder(parts: string[] | undefined) {
  order = parts?.length === 3 && TITLE_ORDER.every(p => parts.includes(p)) ? parts as TitlePart[] : TITLE_ORDER
}
export const titleOrder = () => order

export type Titled = Pick<ItemCard, 'number' | 'numberKind' | 'numberLabel' | 'title' | 'fileName' | 'isSpecial'> & { saga?: string | null; sagaNumber?: number | null; issued?: string | null }
/** "2024-06" is June 2024, "2024-06-15" the fifteenth. */
export const issueDate = (d: string) => new Date(`${d.length === 7 ? `${d}-01` : d}T12:00:00`).toLocaleDateString(locale(), d.length === 7 ? { month: 'long', year: 'numeric' } : { day: 'numeric', month: 'long', year: 'numeric' })
export interface Around {
  /** The name of its series on the shelves; `alone`: there is no other book in it. */
  series?: string | null; alone?: boolean; kind?: LibraryKind
  /** On the page of that series, where its name is written already: a comic is then "Volume.3". Books always say theirs. */
  here?: boolean
  /** Another order than the one in force: the preview of the settings. */
  order?: TitlePart[]
}

const plain = (s: string) => s.normalize('NFD').replace(/\p{Mn}/gu, '').toLowerCase().replace(/[^\p{L}\p{N}]+/gu, ' ').trim()
const SMALL = new Set('the series serie saga cycle chronicles trilogy trilogie novels le la les de du des of a'.split(' '))
/** "The Farseer Trilogy" and "Farseer" are one. */
export const sagaKey = (s: string | null | undefined) => plain(s ?? '').split(' ').filter(w => !SMALL.has(w)).join(' ')

const AROUND = new Set([...SMALL, ...'in an novel book books volume vol tome livre part no one two three four five six seven first second third fourth fifth'.split(' ')])
/** Nothing but the name of the series, and which one it is. */
const only = (text: string, key: string) => {
  const words = ` ${plain(text)} `
  return words.includes(` ${key} `) && words.replace(` ${key} `, ' ').split(' ').every(w => w === '' || AROUND.has(w) || /^\d+$/.test(w))
}

const NUMBERED = /^(?:vol(?:ume|umen|\.)?|tome|t|book|livre|libro|band|part|#|n°)[\s.]*0*(\d+(?:\.\d+)?)(?![\d\p{L}])/iu
const CUT = /\s*(?::|\s[-–—]\s|,(?=\s*(?:book|vol|tome|t\.|#|part|livre|band)))\s*/giu

/** "Tawny Man Trilogy 01" or "Dune Chronicles [07]", before its " - ". */
const COUNTED = /[\s,\-–—]+[[(]?#?0*(\d{1,3}(?:\.\d+)?)[\])]?\s*$/

/** The title without what stands before it already: "The Farseer Trilogy: Assassin's Apprentice", "Berserk, Vol. 1", "Royal Assassin (The Farseer Trilogy, Book 2)". */
function own(title: string | null, saga: string | null, number: string | null) {
  let text = title?.trim() ?? ''
  if (!text) return null
  const key = sagaKey(saga)
  if (saga && key.length > 1) {
    const same = (name: string) => sagaKey(name) === key || plain(name) === plain(saga)
    const end = /\s*[([]([^)\]]+)[)\]]\s*$/.exec(text)
    if (end && ` ${plain(end[1])} `.includes(` ${key} `)) text = text.slice(0, end.index).trimEnd()
    for (const cut of text.matchAll(CUT)) if (cut.index > 0 && (same(text.slice(0, cut.index)) || same(text.slice(0, cut.index).replace(COUNTED, '')))) { text = text.slice(cut.index + cut[0].length).trim(); break }
    // "Royal Assassin: Book Two of the Farseer Trilogy"
    const at = text.indexOf(': ')
    // ("Chapterhouse: Dune" is a whole title: one word, and nothing that says it is a series.)
    if (at > 1 && only(text.slice(at + 2), key) && (key.includes(' ') || plain(text.slice(at + 2)) !== key) && !/^\d+$/.test(text.slice(0, at))) text = text.slice(0, at).trimEnd()
    if (plain(text) === plain(saga)) return null
    // "Farseer 2", when it is the second.
    const last = number ? COUNTED.exec(text) : null
    if (last && last.index > 0 && last[1].replace(/^0+/, '') === number!.replace(/^0+/, '') && plain(text.slice(0, last.index)) === plain(saga)) return null
    if (number && text.length > saga.length && text.toLowerCase().startsWith(saga.toLowerCase())) {
      const rest = text.slice(saga.length).replace(/^[\s,:\-–—]+/, '')
      if (NUMBERED.test(rest)) text = rest
    }
  }
  const n = number ? NUMBERED.exec(text) : null
  if (n && n[1].replace(/^0+/, '') === number!.replace(/^0+/, '')) text = text.slice(n[0].length).replace(/^[\s:,.\-–—·]+/, '')
  return text.trim() || null
}

/** The name of a folder of books, without what stands in brackets at its end: "The Farseer Trilogy (Robin Hobb)". */
export const shelfName = (name: string, kind?: LibraryKind) => (kind === 'comic' || kind === 'manga' || kind === 'podcast' ? name : name.replace(/\s*[([][^)\]]*[)\]]\s*$/, '').trim() || name)

export interface Part { part: TitlePart; text: string; before: string }

export function titleParts(i: Titled, a: Around = {}): Part[] {
  const label = i.numberLabel ?? (i.number != null ? String(i.number) : null)
  if (i.numberKind === 'episode' || a.kind === 'podcast') {
    // "#1169 - Elon Musk" has its number already.
    const told = i.title && label && new RegExp(`(^|\\D)0*${label.replace(/[.*+?^${}()|[\]\\]/g, '\\$&')}(\\D|$)`).test(i.title)
    return [{ part: 'title', text: label && !told ? [t('Épisode {n}', { n: label }), i.title].filter(Boolean).join(' · ') : i.title ?? i.fileName, before: '' }]
  }
  // An issue of a magazine is called by its date.
  if (i.issued) return [...(a.here || !a.series ? [] : [{ part: 'saga' as const, text: a.series, before: '' }]), { part: 'volume' as const, text: [label && t('N° {n}', { n: label }), issueDate(i.issued)].filter(Boolean).join(', '), before: a.here || !a.series ? '' : ' ' }, ...(i.title ? [{ part: 'title' as const, text: i.title, before: ' · ' }] : [])]
  const drawn = a.kind === 'comic' || a.kind === 'manga'
  let saga = i.saga?.trim() || null
  const placed = saga != null && i.sagaNumber != null
  const number = placed ? String(i.sagaNumber) : label
  // A series of comics is its own saga; a folder of books is one when its books are numbered.
  if (!saga && a.series && (drawn || (number && !a.alone))) saga = shelfName(a.series, a.kind)
  // A comic that is alone in its folder is called after it: its file is "Vol. 1", or the title of a chapter.
  let title = own(drawn && a.alone && saga && a.series ? a.series : i.title, saga, number)
  if (!title && !saga && a.alone) title = a.series ?? null
  // Without a title nor a number, the name of the file tells it from the others.
  if (!title && !number && !(saga && a.alone)) title = i.fileName
  if (drawn && a.here && saga === a.series) saga = null

  const text: Record<TitlePart, string | null> = {
    saga, title,
    volume: !number ? null : placed || i.numberKind === 'volume' || i.numberKind === 'none' ? t('Tome.{n}', { n: number }) : i.numberKind === 'issue' ? `#${number}` : t('Chapitre.{n}', { n: number }),
  }
  const parts: Part[] = []
  for (const part of a.order ?? order) {
    const value = text[part], last = parts.at(-1)?.part
    // "Farseer Volume.1 Assassin's Apprentice" reads by itself; two names side by side do not, nor does anything after a title.
    if (value) parts.push({ part, text: value, before: !last ? '' : last === 'title' || (last === 'saga' && part === 'title') ? ' · ' : ' ' })
  }
  return parts
}

export const itemLabel = (i: Titled, a?: Around) => titleParts(i, a).map(p => p.before + p.text).join('')

/** A series on a shelf. A book that is alone in its folder is called as on its own page. */
export const seriesParts = (s: Pick<SeriesCard, 'name' | 'only' | 'kind'>): Part[] =>
  s.only ? titleParts({ ...s.only, title: s.only.title ?? s.name }, { series: s.name, alone: true, kind: s.kind ?? undefined }) : [{ part: 'title', text: s.name, before: '' }]
export const seriesLabel = (s: Pick<SeriesCard, 'name' | 'only' | 'kind'>) => seriesParts(s).map(p => p.before + p.text).join('')
