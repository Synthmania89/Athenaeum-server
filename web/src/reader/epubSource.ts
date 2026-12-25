import ePub, { type Book } from 'epubjs'
import Navigation from 'epubjs/src/navigation'
import Resources from 'epubjs/src/resources'
import { api, fileUrl, type ItemDetail } from '../api'
import { keptOf, offlineState } from '../offline'
import { t } from '../i18n'

/**
 * Where epub.js takes a book from. The server hands out the files of a book one at a time, so a chapter is there at once whatever the size
 * of the book; a book kept on the device is the whole file. Books are often not quite right (a table of contents that is not there, a chapter
 * missing, HTML that is not XML): epub.js then waits for ever or shows an error in place of the text. Here, what can be shown is shown.
 */

// In a book kept on the device, one missing picture gave each of the next ones the place of its neighbour.
const proto = (Resources as unknown as { prototype: { urls: string[]; settings: { resolver(u: string): string }; createUrl(u: string): Promise<string>; replacementUrls: string[]; replacements(): Promise<string[]> } }).prototype
proto.replacements = async function () {
  this.replacementUrls = await Promise.all(this.urls.map(u => this.createUrl(this.settings.resolver(u)).then(x => x || u, () => u)))
  return this.replacementUrls
}

/** Said to the reader as it is. */
export class BookProblem extends Error {}
const PROBLEMS: Record<string, string> = {
  missing: 'Le fichier de ce livre n\'est plus à sa place sur le serveur.',
  locked: 'Le serveur n\'arrive pas à lire le fichier de ce livre : il n\'en a pas le droit, ou un autre programme s\'en sert.',
  damaged: 'Le fichier de ce livre est abîmé ou n\'est pas un EPUB.',
  protected: 'Ce livre est protégé par un verrou (DRM) : il ne s\'ouvre que dans l\'application de la librairie qui l\'a vendu.',
}
const LOST = 'Le serveur ne répond pas.'

class Missing extends Error {}

async function get(url: string): Promise<ArrayBuffer> {
  for (let go = 0; ; go++) {
    const stop = new AbortController()
    const timer = window.setTimeout(() => stop.abort(), 30_000)
    try {
      const res = await fetch(url, { credentials: 'same-origin', signal: stop.signal })
      if (res.ok) return await res.arrayBuffer()
      if (res.status === 404) throw new Missing(url)
      if (res.status === 401) window.dispatchEvent(new Event('ath:unauthorized'))
      if (go >= 2 || res.status < 500) throw new BookProblem(t(LOST))
    } catch (e) {
      if (e instanceof Missing || e instanceof BookProblem) throw e
      if (go >= 2) { window.dispatchEvent(new Event('ath:lost')); throw new BookProblem(t(LOST)) }
    } finally { window.clearTimeout(timer) }
    await new Promise(f => setTimeout(f, 400 * (go + 1)))
  }
}

/** The text of a file in the alphabet it says it is in: not every book is in UTF-8. */
function decode(data: ArrayBuffer) {
  const b = new Uint8Array(data)
  let name = b[0] === 0xff && b[1] === 0xfe ? 'utf-16le' : b[0] === 0xfe && b[1] === 0xff ? 'utf-16be' : ''
  if (!name) name = /^\s*<\?xml[^>]*encoding\s*=\s*["']([\w-]+)["']/i.exec(new TextDecoder('latin1').decode(b.subarray(0, 200)).replace(/^ï»¿/, ''))?.[1] ?? 'utf-8'
  // Written as "utf-16" but read as bytes one by one: it is not.
  if (/^utf-?16$/i.test(name)) name = 'utf-8'
  try { return new TextDecoder(name).decode(b) } catch { return new TextDecoder().decode(b) }
}

const wrong = (d: Document) => d.getElementsByTagName('parsererror').length > 0
/** &nbsp; and the others exist in HTML, not in XML. */
function plain(text: string) {
  const box = document.createElement('textarea')
  return text.replace(/&([a-z][a-z0-9]*);/gi, (all, name: string) => {
    if (/^(amp|lt|gt|quot|apos)$/.test(name)) return all
    box.innerHTML = all
    return box.value === all ? `&amp;${name};` : [...box.value].map(c => `&#${c.codePointAt(0)};`).join('')
  }).replace(/&(?!#?\w+;)/g, '&amp;')
}
function parse(text: string, kind: 'xml' | 'page'): Document {
  text = text.replace(/^\ufeff/, '').trimStart()
  const type = kind === 'page' ? 'application/xhtml+xml' : 'application/xml'
  const read = (s: string, as: DOMParserSupportedType) => new DOMParser().parseFromString(s, as)
  let doc = read(text, type)
  if (wrong(doc)) doc = read(plain(text), type)
  // Tags that cross or are never closed: any browser shows such a page, as HTML.
  if (wrong(doc) && kind === 'page') doc = read(text.replace(/^<\?xml[^>]*\?>/, ''), 'text/html')
  if (kind === 'page' && doc.documentElement) {
    const make = (tag: string) => doc.createElementNS('http://www.w3.org/1999/xhtml', tag)
    // Pages without a head: the styles of the reader go there.
    let head = doc.querySelector('head')
    if (!head) { head = make('head') as HTMLHeadElement; doc.documentElement.prepend(head) }
    // A book asks nothing of other sites: they would know what is read, and a chapter would wait for one that does not answer.
    const rule = make('meta')
    rule.setAttribute('http-equiv', 'Content-Security-Policy')
    rule.setAttribute('content', "default-src 'self' blob: data:; style-src 'self' 'unsafe-inline' blob: data:; script-src 'none'; object-src 'none'")
    head.prepend(rule)
  }
  return doc
}
const escape = (s: string) => s.replace(/[&<>"']/g, c => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' })[c]!)
const NO_CONTENTS = '<ncx xmlns="http://www.daisy.org/z3986/2005/ncx/"/>'
/** In the place of a chapter that cannot be shown, so that the others can. */
const note = (text: string) => parse(`<html xmlns="http://www.w3.org/1999/xhtml"><head><title></title></head><body><p style="text-align:center;margin:30% 8% 0;opacity:.7">${escape(text)}</p></body></html>`, 'page')

export interface Source {
  book: Book
  open: () => Promise<void>
  /** The first page is there: from now on a chapter that does not come leaves a word in its place, instead of closing the book. */
  shown: () => void
  /** Fails when the server stops answering before that. */
  broken: Promise<never>
  /** True when a chapter could not be fetched: what was counted meanwhile is not to be kept. */
  failed: () => boolean
}

type Inner = Omit<Book, 'navigation' | 'loadNavigation'> & { navigation: object; loadNavigation(p: unknown): Promise<object>; open(input: string | ArrayBuffer, as: string): Promise<unknown>; load(path: string): Promise<object>; resolve(path: string): string; archived: boolean; archive: { getText(u: string): Promise<string> | undefined }; locations: { request: unknown } }

export function epubSource(item: ItemDetail): Source {
  const whole = offlineState().offline || keptOf(item.card.id)?.state === 'done'
  const at = (path: string) => new URL(path, document.baseURI).href
  const root = `api/items/${item.card.id}/epub`
  let opened = false, shown = false, failures = 0
  let give = (_: unknown) => {}
  const broken = new Promise<never>((_, no) => { give = no })
  broken.catch(() => {})
  const book = ePub({}) as unknown as Inner
  const load = async (path: string): Promise<object> => {
    const url = book.resolve(path)
    const ext = /\.(\w+)$/.exec(url.split(/[?#]/)[0])?.[1].toLowerCase() ?? ''
    // A picture in the place of a chapter.
    if (/^(svg|jpe?g|png|gif|webp)$/.test(ext)) return parse(`<html xmlns="http://www.w3.org/1999/xhtml"><head><title></title></head><body style="margin:0;text-align:center"><img alt="" src="${escape(url.split('/').pop()!)}" style="max-width:100%;max-height:95vh"/></body></html>`, 'page')
    const kind = /^(x?html?|xht)$/.test(ext) || (!ext && opened) ? 'page' : 'xml'
    try {
      let text: string
      if (book.archived) {
        const entry = book.archive.getText(url)
        if (!entry) throw new Missing(url)
        text = await entry
      } else text = decode(await get(url))
      const doc = parse(text, kind)
      if (ext === 'ncx') {
        if (!doc.getElementsByTagName('ncx').length) return parse(NO_CONTENTS, 'xml')
        // An entry that leads nowhere or has no name would take all the others with it.
        for (const p of [...doc.getElementsByTagName('navPoint')]) if (![...p.children].some(c => c.localName === 'content' && c.getAttribute('src')) || ![...p.children].some(c => c.localName === 'navLabel')) p.remove()
      }
      return doc
    } catch (e) {
      // The table of contents, then the chapters: the book opens without them.
      if (e instanceof Missing && ext === 'ncx') return parse(NO_CONTENTS, 'xml')
      if (e instanceof Missing && kind === 'page') return note(t('Ce chapitre manque dans le fichier du livre.'))
      if (kind === 'page' && shown) { failures++; return note(t('Ce chapitre n\'est pas arrivé : le serveur ne répond pas. Tournez la page puis revenez.')) }
      // epub.js would wait for a table of contents that will never come. A file that is not in the book is not a failure: some are optional.
      if (!(e instanceof Missing)) give(e)
      throw e
    }
  }
  book.load = load
  const contents = book.loadNavigation.bind(book)
  book.loadNavigation = p => contents(p).catch(() => { book.navigation = new (Navigation as new () => object)(); return book.navigation })
  book.locations.request = load
  return {
    book: book as unknown as Book,
    failed: () => failures > 0,
    shown: () => { shown = true },
    broken,
    open: () => Promise.race([broken, start()]).catch(e => {
      if (e instanceof BookProblem) throw e
      console.warn('EPUB', e)
      throw new BookProblem(t(PROBLEMS.damaged))
    }),
  }
  async function start() {
    if (whole) await book.open(await get(at(fileUrl(item.card.id))), 'binary')
    else {
      const { problem } = await api.get<{ problem: string | null }>(root)
      if (problem) throw new BookProblem(t(PROBLEMS[problem] ?? PROBLEMS.damaged))
      await book.open(at(`${root}/${item.version}/`), 'directory')
    }
    await (book as unknown as { opened: Promise<unknown> }).opened
    await book.ready
    if (!(book.spine as unknown as { length: number }).length) throw new BookProblem(t(PROBLEMS.damaged))
    opened = true
  }
}
