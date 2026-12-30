import literata from '@fontsource-variable/literata/files/literata-latin-wght-normal.woff2?url'
import literataItalic from '@fontsource-variable/literata/files/literata-latin-wght-italic.woff2?url'
import inter from '@fontsource-variable/inter/files/inter-latin-wght-normal.woff2?url'
import interItalic from '@fontsource-variable/inter/files/inter-latin-wght-italic.woff2?url'
import atkinson from '@fontsource-variable/atkinson-hyperlegible-next/files/atkinson-hyperlegible-next-latin-wght-normal.woff2?url'
import atkinsonItalic from '@fontsource-variable/atkinson-hyperlegible-next/files/atkinson-hyperlegible-next-latin-wght-italic.woff2?url'
import lora from '@fontsource-variable/lora/files/lora-latin-wght-normal.woff2?url'
import loraItalic from '@fontsource-variable/lora/files/lora-latin-wght-italic.woff2?url'
import nunito from '@fontsource-variable/nunito/files/nunito-latin-wght-normal.woff2?url'
import nunitoItalic from '@fontsource-variable/nunito/files/nunito-latin-wght-italic.woff2?url'
import lexend from '@fontsource-variable/lexend/files/lexend-latin-wght-normal.woff2?url'
import dyslexic from '@fontsource/opendyslexic/files/opendyslexic-latin-400-normal.woff2?url'
import dyslexicBold from '@fontsource/opendyslexic/files/opendyslexic-latin-700-normal.woff2?url'
import { useNavigate } from '@tanstack/react-router'
import type { Book, Contents, Location, NavItem, Rendition } from 'epubjs'
import { ArrowLeft, BookOpen, ChevronLeft, ChevronRight, Download, List, Maximize, Minus, MonitorSmartphone, Plus, RectangleVertical, Settings2 } from 'lucide-react'
import { useCallback, useEffect, useMemo, useRef, useState } from 'react'
import { fileUrl, itemLabel, type ItemDetail } from '../api'
import { useProgressSaver } from '../progress'
import { epubSource } from './epubSource'
import { PaperPanel, useLook } from './PaperPanel'
import { paint } from './papers'
import { cfiFromPointer, pointerFromCfi } from './pointer'
import { savePref } from '../userPrefs'
import { isRtl, t } from '../i18n'
import { playPageTurn } from './pageSound'
import { setReader } from '../ext'
import { ListenButton, ReadAlong, type ReaderPort } from './ReadAlong'
import { SoundToggle, typingOrDialog, useLeaveReader, ZoomPill } from './Reader'
import { useZoom } from './zoom'
import type { Mark } from './sync'

type Spread = 'single' | 'double' | 'auto'
type Face = 'publisher' | 'serif' | 'lora' | 'sans' | 'round' | 'lexend' | 'clear' | 'dyslexic'

const FACES: Record<Face, { name: string; family: string | null }> = {
  publisher: { name: 'Du livre', family: null },
  serif: { name: 'Serif', family: '"Ath Literata", Georgia, "Times New Roman", serif' },
  lora: { name: 'Élégante', family: '"Ath Lora", Georgia, serif' },
  sans: { name: 'Sans serif', family: '"Ath Inter", system-ui, "Segoe UI", Roboto, Arial, sans-serif' },
  round: { name: 'Ronde', family: '"Ath Nunito", system-ui, sans-serif' },
  lexend: { name: 'Fluide', family: '"Ath Lexend", system-ui, sans-serif' },
  clear: { name: 'Très lisible', family: '"Ath Atkinson", system-ui, sans-serif' },
  dyslexic: { name: 'Dyslexie', family: '"Ath OpenDyslexic", system-ui, sans-serif' },
}
const FONT_FILES = ([
  ['Ath Literata', '200 900', 'normal', literata], ['Ath Literata', '200 900', 'italic', literataItalic], ['Ath Inter', '100 900', 'normal', inter], ['Ath Inter', '100 900', 'italic', interItalic],
  ['Ath Atkinson', '200 800', 'normal', atkinson], ['Ath Atkinson', '200 800', 'italic', atkinsonItalic], ['Ath Lora', '400 700', 'normal', lora], ['Ath Lora', '400 700', 'italic', loraItalic],
  ['Ath Nunito', '200 1000', 'normal', nunito], ['Ath Nunito', '200 1000', 'italic', nunitoItalic], ['Ath Lexend', '100 900', 'normal', lexend], ['Ath OpenDyslexic', '400', 'normal', dyslexic], ['Ath OpenDyslexic', '700', 'normal', dyslexicBold],
] as const).map(([family, weight, style, url]) => `@font-face{font-family:"${family}";font-weight:${weight};font-style:${style};src:url("${new URL(url, document.baseURI).href}") format("woff2")}`).join('')
/**
 * The font of a chapter. A chapter is a page of its own, with the styles of its publisher, which often give a font to every
 * paragraph: the chosen one has to win over each of them, except for computer code. Resolves once the font is there.
 */
function dress(doc: Document | undefined, face: Face) {
  if (!doc?.head) return Promise.resolve()
  let el = doc.getElementById('ath-face')
  if (!el) { el = doc.createElement('style'); el.id = 'ath-face'; doc.head.appendChild(el) }
  const family = FACES[face].family
  el.textContent = family ? `${FONT_FILES}html body, html body *:not(pre):not(code):not(kbd):not(samp):not(tt) { font-family: ${family} !important }` : ''
  if (!family) return Promise.resolve()
  const wait = Promise.all([doc.fonts.load(`1em ${family}`), doc.fonts.load(`bold 1em ${family}`)]).then(() => {}, () => {})
  return Promise.race([wait, new Promise<void>(f => setTimeout(f, 1500))])
}

const pref = <T extends string>(k: string, d: T): T => { try { return (localStorage.getItem(k) as T) ?? d } catch { return d } }
const K = 'ath.reader.epub'

/** Letters per step when a book is cut to measure percentages (about 40 seconds read aloud). */
const CUT = 600
/** Cutting reads the whole book, which takes a few seconds, so the result is kept (the last 12 books). */
const cuts = {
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
const fileOf = (href: string) => href.split('#')[0]
type Sec = { cfiBase: string; href: string; load: (f: unknown) => Promise<Element>; unload: () => void; document?: Document; cfiFromElement: (e: Element) => string }
/** The file a table-of-contents entry points to. Its path may be relative to another folder than the spine's. */
function sectionOf(b: Book, href: string): Sec | null {
  const file = decodeURIComponent(fileOf(href)).replace(/^(\.\.?\/)+/, '')
  const spine = b.spine as unknown as { get: (h: string) => Sec | null; spineItems: Sec[] }
  return spine.get(file) ?? spine.get(fileOf(href)) ?? spine.spineItems.find(x => decodeURIComponent(x.href).endsWith(`/${file}`) || file.endsWith(`/${decodeURIComponent(x.href)}`)) ?? null
}
const flatten = (items: NavItem[]): NavItem[] => items.flatMap(n => [n, ...flatten(n.subitems ?? [])])

/** EPUB in the browser (epub.js): paginated, one or two pages, themes, font size, chapters, progress synced. */
export default function EpubReader({ item }: { item: ItemDetail }) {
  const navigate = useNavigate()
  const saver = useProgressSaver(item.card.id, item.card.seriesId)
  const host = useRef<HTMLDivElement>(null)
  const book = useRef<Book | null>(null)
  const rendition = useRef<Rendition | null>(null)
  const atEnd = useRef(false)
  /** The place the reader chose. A new font size or window shows other pages around it, but never moves it. */
  const anchor = useRef<string | null>(null)
  /** False while the book opens: what it shows on the way to the saved page is not a place to save. */
  const live = useRef(false)
  /** Page turns, chapters, links: the next page shown is a new place. */
  const turned = useRef(false)
  /** Until then, pages that move do so because the layout changed. */
  const layoutUntil = useRef(0)
  const place = useRef({ percent: 0, moved: false })
  const inside = useRef('')
  const cut = useRef<{ done: Promise<void>; resolve: () => void } | null>(null)

  const [ui, setUi] = useState(true)
  const [panel, setPanel] = useState<'settings' | 'toc' | null>(null)
  const [ready, setReady] = useState(false)
  const [error, setError] = useState<string | null>(null)
  const [tries, setTries] = useState(0)
  const [toc, setToc] = useState<NavItem[]>([])
  const [percent, setPercent] = useState(item.card.progress?.percent ?? 0)
  const [chapter, setChapter] = useState('')
  const [pageInfo, setPageInfo] = useState('')
  const [located, setLocated] = useState(false)

  const paper = useLook()
  const c = paper.page, painted = useRef(c)
  const [face, setFace] = useState<Face>(() => pref(`${K}.face`, 'publisher'))
  const worn = useRef(face)
  const [size, setSize] = useState(() => Number(pref(`${K}.size`, '100')) || 100)
  const [leading, setLeading] = useState<string>(() => pref<string>(`${K}.leading`, '1.6'))
  const [spread, setSpread] = useState<Spread>(() => pref(`${K}.spread`, 'auto'))

  /** Books in Arabic or Hebrew, and some Japanese ones, turn the other way. */
  const [rtlBook, setRtlBook] = useState(false)
  const back = useRef(false)
  const zoom = useZoom('text', false)
  const { look } = zoom

  const close = useLeaveReader(item.card.seriesId)
  const go = useCallback((target: string | undefined) => { turned.current = true; return rendition.current?.display(target) }, [])

  const next = useCallback(() => {
    const r = rendition.current
    if (!r) return
    if (atEnd.current) {
      if (item.nextId) void navigate({ to: '/read/$id', params: { id: String(item.nextId) }, replace: true })
      return
    }
    playPageTurn(back.current ? 1 : -1)
    turned.current = true
    look.turned(back.current ? 'rtl' : 'ltr')
    void r.next()
  }, [item.nextId, navigate, look])
  const prev = useCallback(() => { const r = rendition.current; if (!r) return; playPageTurn(back.current ? -1 : 1); turned.current = true; look.turned(back.current ? 'rtl' : 'ltr'); void r.prev() }, [look])

  // Open the book once.
  useEffect(() => {
    if (!host.current) return
    const source = epubSource(item)
    const b = source.book
    book.current = b
    const r = b.renderTo(host.current, {
      width: '100%', height: '100%', flow: 'paginated', allowScriptedContent: false,
      spread: spread === 'single' ? 'none' : spread === 'double' ? 'always' : 'auto', minSpreadWidth: 900,
    })
    rendition.current = r
    r.themes.register('page', { 'p, li, blockquote': { 'line-height': 'inherit' } })
    r.themes.select('page')

    let gone = false
    // The list grows while the book is being cut, which takes a while on a phone: it counts once it is whole.
    const seen = () => ((b.locations as unknown as { total?: number }).total ?? 0) > 0
    /** Share of the book read. Before the book is cut, an estimate from the chapter files. */
    const percentAt = (cfi: string, loc?: Location) => {
      if (seen()) return b.locations.percentageFromCfi(cfi)
      const files = (b.spine as unknown as { length: number }).length || 1
      return loc ? Math.min(0.99, (loc.start.index + ((loc.start.displayed?.page ?? 1) - 1) / (loc.start.displayed?.total || 1)) / files) : place.current.percent
    }
    const keep = (finished?: boolean) => {
      if (!anchor.current) return
      // Never 0 once pages were turned: a book at 0 % counts as not started ("Read" and not "Resume").
      saver.save({ locator: anchor.current, pointer: pointerFromCfi(r, anchor.current), percent: finished ? 1 : Math.max(0.001, place.current.percent), finished })
    }

    r.on('relocated', (loc: Location) => {
      atEnd.current = loc.atEnd
      setLocated(true)
      const d = loc.start.displayed
      setPageInfo(d ? t('Page {a} sur {b} du chapitre', { a: d.page, b: d.total }) : '')
      const hit = flatten(b.navigation?.toc ?? []).find(n => fileOf(n.href).endsWith(loc.start.href) || loc.start.href.endsWith(fileOf(n.href)))
      if (hit) { setChapter(hit.label.trim()); inside.current = hit.label.trim() }

      const mine = live.current && (turned.current || performance.now() > layoutUntil.current)
      if (mine) {
        turned.current = false
        anchor.current = loc.start.cfi
        place.current = { percent: percentAt(loc.start.cfi, loc), moved: true }
        keep(loc.atEnd ? true : undefined)
      }
      setPercent(place.current.percent)
      setReader({ itemId: item.card.id, seriesId: item.card.seriesId, format: 'epub', page: d?.page ?? 0, count: d?.total ?? 0,
        locator: anchor.current ?? loc.start.cfi, percent: place.current.percent, chapter: inside.current || null })
    })
    r.hooks.content.register((c: Contents) => { paint(c.document, painted.current); return dress(c.document, worn.current) })
    r.hooks.content.register((c: Contents) => look.within(c.document))
    // Links inside the text (notes, table of contents pages) are page turns too.
    r.hooks.content.register((c: Contents) => { (c as unknown as { on: (e: string, f: () => void) => void }).on('linkClicked', () => { turned.current = true }) })
    // Taps in the middle of the page show or hide the bars; swipes turn the page.
    let touchX = 0
    r.on('touchstart', (e: TouchEvent) => { touchX = e.changedTouches[0]?.clientX ?? 0 })
    r.on('touchend', (e: TouchEvent) => {
      // Seen closely, the finger moves the page; the arrows below turn it.
      if (look.busy()) return
      const dx = (e.changedTouches[0]?.clientX ?? 0) - touchX
      if (Math.abs(dx) > 50) { if (dx < 0 !== back.current) next(); else prev() }
    })
    r.on('click', () => { setUi(v => !v); setPanel(null) })
    r.on('keyup', (e: KeyboardEvent) => onKey(e))

    // "?cfi=..." (a bookmark) wins over the saved progress.
    const asked = new URLSearchParams(location.search).get('cfi')
    // The server counts a book as finished from 98.5 %: someone still in the last notes keeps their page.
    const p = item.card.progress
    const saved = p && (!p.finished || ((p.locator || p.pointer) && p.percent < 0.999)) ? p : null
    let start = asked ?? saved?.locator ?? null
    place.current = { percent: saved?.percent ?? 0, moved: false }
    live.current = false
    turned.current = false
    anchor.current = null
    let resolve = () => {}
    cut.current = { done: new Promise<void>(f => { resolve = f }), resolve: () => resolve() }
    // Whatever happens, nobody is left in front of a page that says "opening".
    const late = window.setTimeout(() => { if (!gone && !live.current) setError(t('Le livre met trop de temps à s\'ouvrir.')) }, 60_000)
    source.broken.catch((e: Error) => { if (!gone && !live.current) setError(e.message) })
    source.open()
      .then(() => { back.current = (b as unknown as { package?: { metadata?: { direction?: string } } }).package?.metadata?.direction === 'rtl'; if (!gone) setRtlBook(back.current) })
      .then(() => { const json = cuts.load(item); if (json) { try { b.locations.load(json) } catch { /* cut again below */ } } })
      // The last pages were read in KOReader: its place, in our own terms.
      .then(async () => { if (!start && saved?.pointer) start = await cfiFromPointer(b, saved.pointer) })
      // A place that no longer exists (the file was replaced) opens the book at the same percentage.
      .then(() => {
        const near = () => {
          const files = (b.spine as unknown as { length: number }).length
          const at = !saved ? undefined : seen() ? b.locations.cfiFromPercentage(saved.percent) : files > 1 ? Math.min(files - 1, Math.floor(saved.percent * files)) : undefined
          return (r.display as (t?: string | number) => Promise<unknown>)(at || undefined).then(() => null)
        }
        return start ? r.display(start).then(() => start, near) : near()
      })
      .then(async found => {
        if (gone) return
        // Fonts change where pages break: wait for them, then show the page that holds the saved place again.
        const docs = (r.getContents() as unknown as Contents[]).map(c => c.document?.fonts?.ready)
        await Promise.race([Promise.all(docs), new Promise(f => setTimeout(f, 1500))])
        if (gone) return
        if (found) await r.display(found)
        await new Promise(f => setTimeout(f, 60))
        if (gone) return
        anchor.current = found ?? (r.currentLocation() as unknown as Location | undefined)?.start?.cfi ?? null
        if (asked) place.current = { percent: percentAt(asked, r.location), moved: true }
        live.current = true
        source.shown()
        // Opening a started book puts it first in "Continue"; its place does not change.
        if (saved && found) keep()
        setPercent(place.current.percent)
        setError(null)
        setReady(true)
      })
      .then(() => b.loaded.navigation).then(nav => { if (!gone) setToc(nav.toc) })
      // Exact percentages need the whole book cut in "locations"; done after the first page shows.
      .then(async () => {
        if (gone) return
        if (!seen()) {
          (b.locations as unknown as { pause: number }).pause = 15
          await b.locations.generate(CUT)
          if (gone) return
          // A chapter that did not come would move every percentage.
          if (!source.failed()) cuts.save(item, b.locations.save())
        }
        if (anchor.current && (saved || asked || place.current.moved)) {
          place.current.percent = percentAt(anchor.current)
          setPercent(place.current.percent)
          if (!atEnd.current) keep()
        }
        cut.current?.resolve()
      })
      .catch((e: unknown) => {
        if (gone) return
        // The book is open: only what was being prepared around it failed.
        if (live.current) { console.warn('EPUB', e); cut.current?.resolve() } else setError(e instanceof Error ? e.message : String(e))
      })

    // The page area changes with the window and the audio bar: lay the book out again around the same place.
    let sized = 0
    const box = host.current
    let last = `${box.clientWidth}x${box.clientHeight}`
    const ro = new ResizeObserver(() => {
      const now = `${box.clientWidth}x${box.clientHeight}`
      if (now === last || !live.current) { if (!live.current) last = now; return }
      last = now
      layoutUntil.current = performance.now() + 1500
      window.clearTimeout(sized)
      sized = window.setTimeout(() => relayout(() => r.resize(box.clientWidth, box.clientHeight)), 120)
    })
    ro.observe(box)
    return () => {
      gone = true
      live.current = false
      window.clearTimeout(late)
      ro.disconnect()
      window.clearTimeout(sized)
      setReader(null)
      b.destroy()
      book.current = null
      rendition.current = null
    }
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [item.card.id, tries])

  /** Change the layout, then show the page that holds the reader's place. */
  const relayout = useCallback((change: () => void) => {
    const r = rendition.current
    if (!r) return
    change()
    if (!live.current || !anchor.current) return
    layoutUntil.current = performance.now() + 1500
    window.setTimeout(() => {
      if (rendition.current !== r || !anchor.current || turned.current) return
      void r.display(anchor.current).then(() => { layoutUntil.current = performance.now() + 250 })
    }, 80)
  }, [])

  // Look and layout follow the settings live (the first run, before the first page, only sets them).
  useEffect(() => {
    relayout(() => {
      const r = rendition.current!
      r.themes.fontSize(`${size}%`)
      r.themes.override('line-height', leading, true)
    })
  }, [size, leading, relayout])
  // Another paper moves nothing: the page is only painted again.
  useEffect(() => {
    painted.current = c
    for (const x of (rendition.current?.getContents() as unknown as Contents[] | undefined) ?? []) paint(x.document, c)
  }, [c])
  useEffect(() => {
    worn.current = face
    const r = rendition.current
    if (!r) return
    const open = (r.getContents() as unknown as Contents[] | undefined) ?? []
    void Promise.all(open.map(c => dress(c.document, face))).then(() => { if (rendition.current === r && worn.current === face) relayout(() => {}) })
  }, [face, relayout])
  useEffect(() => {
    const box = host.current
    if (!ready || !box) return
    relayout(() => {
      const r = rendition.current!
      r.spread(spread === 'single' ? 'none' : spread === 'double' ? 'always' : 'auto', 900)
      r.resize(box.clientWidth, box.clientHeight)
    })
  }, [spread, ready, relayout])

  // What "read and listen" needs from this reader.
  const port = useMemo<ReaderPort>(() => ({
    itemId: item.card.id,
    percent: () => place.current.percent,
    moved: () => place.current.moved,
    marks: async () => {
      const b = book.current
      if (!b) return []
      await cut.current?.done
      if (book.current !== b) return []
      return chapterMarks(b)
    },
    goTo: pct => {
      const b = book.current
      if (b && b.locations.length() > 0) void go(b.locations.cfiFromPercentage(Math.min(0.9999, Math.max(0, pct))))
    },
  }), [item.card.id, go])

  const onKey = (e: KeyboardEvent) => {
    if (typingOrDialog(e)) return
    if (e.key === 'Escape') close()
    const on = back.current ? 'ArrowLeft' : 'ArrowRight', off = back.current ? 'ArrowRight' : 'ArrowLeft'
    if (e.key === on || e.key === 'PageDown' || e.key === ' ') { e.preventDefault(); next() }
    if (e.key === off || e.key === 'PageUp') { e.preventDefault(); prev() }
  }
  useEffect(() => {
    const h = (e: KeyboardEvent) => onKey(e)
    window.addEventListener('keydown', h)
    return () => window.removeEventListener('keydown', h)
  })

  const set = <T extends string | number>(key: string, setter: (v: T) => void) => (v: T) => { setter(v); savePref(`${K}.${key}`, v) }
  const seek = (p: number) => {
    const b = book.current, r = rendition.current
    if (!b || !r || b.locations.length() === 0) return
    void go(b.locations.cfiFromPercentage(p))
  }

  return (
    <>
    <div dir="ltr" className="fixed inset-x-0 top-0 z-50 select-none" style={{ background: c.bg, color: c.fg, bottom: 'var(--reader-audio, 0px)', transition: 'background-color .35s ease, color .35s ease' }}>
      {/* One page keeps a readable line length; two pages use the width. */}
      <div ref={zoom.box} className="reader-box absolute inset-x-0 bottom-12 top-12 overflow-auto">
        <div ref={zoom.stage} className="relative h-full w-full origin-top-left">
          <div className={`mx-auto h-full px-2 sm:px-10 ${spread === 'single' ? 'max-w-[880px]' : 'max-w-[1400px]'}`}>
            {/* Measured by the layout, so without padding: it would push the text off to the right. */}
            <div ref={host} className="h-full w-full overflow-hidden" />
          </div>
        </div>
      </div>
      {/* Edge zones turn the page; the middle is left to the text (selection, links). */}
      <button aria-label={t(rtlBook ? 'Page suivante' : 'Page précédente')} className={`absolute bottom-12 left-0 top-12 z-10 w-[12%] cursor-w-resize ${zoom.level > 1 ? 'hidden' : ''}`} onClick={rtlBook ? next : prev} />
      <button aria-label={t(rtlBook ? 'Page précédente' : 'Page suivante')} className={`absolute bottom-12 right-0 top-12 z-10 w-[12%] cursor-e-resize ${zoom.level > 1 ? 'hidden' : ''}`} onClick={rtlBook ? prev : next} />

      <ZoomPill zoom={zoom} />
      {!ready && !error && <div className="absolute inset-0 grid place-items-center text-sm"><span className="flex items-center gap-3 opacity-60"><span className="h-5 w-5 animate-spin rounded-full border-2 border-current border-t-transparent" />{t('Ouverture du livre…')}</span></div>}
      {error && (
        <div className="absolute inset-0 z-10 grid place-items-center p-6 text-center">
          <div>
            <p className="mx-auto mb-5 max-w-md leading-relaxed">{error}</p>
            <div className="flex flex-wrap justify-center gap-3">
              <button className="btn btn-primary" onClick={() => { setError(null); setReady(false); setTries(n => n + 1) }}>{t('Réessayer')}</button>
              <a className="btn hover:bg-black/10" href={fileUrl(item.card.id)} download><Download size={18} />{t('Télécharger')}</a>
              <button className="btn hover:bg-black/10" onClick={close}>{t('Retour')}</button>
            </div>
          </div>
        </div>
      )}

      <div className={`absolute inset-x-0 top-0 z-20 flex h-12 items-center gap-2 px-2 transition-opacity sm:px-4 ${ui ? 'opacity-100' : 'pointer-events-none opacity-0'}`} style={{ background: c.bg }}>
        <button className="btn btn-icon h-9 w-9 hover:bg-black/10" onClick={close} title={t('Retour')}><ArrowLeft size={20} /></button>
        <div className="min-w-0 flex-1">
          <div className="truncate text-sm font-semibold">{itemLabel(item.card, { series: item.seriesName, kind: item.kind, alone: item.alone })}</div>
          <div className="truncate text-xs opacity-60">{chapter || item.authors || item.seriesName}</div>
        </div>
        <ListenButton item={item} port={port} className="btn btn-icon h-9 w-9 hover:bg-black/10" />
        <button className="btn btn-icon h-9 w-9 hover:bg-black/10" onClick={() => setPanel(p => p === 'toc' ? null : 'toc')} title={t('Chapitres')}><List size={19} /></button>
        <button className="btn btn-icon h-9 w-9 hover:bg-black/10" onClick={() => document.fullscreenElement ? void document.exitFullscreen() : void document.documentElement.requestFullscreen()} title={t('Plein écran')}><Maximize size={18} /></button>
        <button className="btn btn-icon h-9 w-9 hover:bg-black/10" onClick={() => setPanel(p => p === 'settings' ? null : 'settings')} title={t('Réglages')}><Settings2 size={19} /></button>
      </div>

      {panel === 'toc' && (
        <div dir={isRtl() ? 'rtl' : 'ltr'} className="glass absolute right-3 top-14 z-30 max-h-[75vh] w-80 overflow-y-auto rounded-xl border border-white/10 p-2 text-sm text-fg shadow-2xl">
          <div className="label px-2 pt-1">{t('Chapitres')}</div>
          {toc.length === 0 && <p className="px-2 py-2 text-dim">{t('Ce livre n\'a pas de table des matières.')}</p>}
          <Toc items={toc} depth={0} current={chapter} onPick={href => { const b = book.current, sec = b && sectionOf(b, href), id = href.split('#')[1]; void go(sec ? sec.href + (id ? `#${id}` : '') : href); setPanel(null) }} />
        </div>
      )}

      {panel === 'settings' && (
        <div dir={isRtl() ? 'rtl' : 'ltr'} className="glass absolute right-3 top-14 z-30 max-h-[calc(100%-7.5rem)] w-[min(22.5rem,calc(100vw-1.5rem))] space-y-5 overflow-y-auto rounded-xl border border-white/10 p-4 text-sm text-fg shadow-2xl">
          <style>{FONT_FILES}</style>
          <PaperPanel look={paper} />
          <div>
            <div className="label">{t('Taille du texte')}</div>
            <div className="flex items-center gap-2">
              <button className="btn btn-ghost btn-icon h-8 w-8" onClick={() => set<number>('size', setSize)(Math.max(70, size - 10))}><Minus size={15} /></button>
              <div className="flex-1 text-center tabular-nums">{size}%</div>
              <button className="btn btn-ghost btn-icon h-8 w-8" onClick={() => set<number>('size', setSize)(Math.min(220, size + 10))}><Plus size={15} /></button>
            </div>
          </div>
          <div>
            <div className="label">{t('Police')}</div>
            <div className="grid grid-cols-4 gap-1.5">
              {(Object.keys(FACES) as Face[]).map(k => (
                <button key={k} onClick={() => set<Face>('face', setFace)(k)} className={`truncate rounded-lg px-1.5 py-1.5 text-xs ${face === k ? 'bg-accent text-black' : 'bg-white/8 hover:bg-white/12'}`}
                  style={{ fontFamily: FACES[k].family ?? undefined }}>{t(FACES[k].name)}</button>
              ))}
            </div>
          </div>
          <div>
            <div className="label">{t('Interligne')}</div>
            <div className="grid grid-cols-4 gap-1.5">
              {['1.3', '1.5', '1.7', '2'].map(v => (
                <button key={v} onClick={() => set<string>('leading', setLeading)(v)} className={`rounded-lg px-2 py-1.5 text-xs ${leading === v ? 'bg-accent text-black' : 'bg-white/8 hover:bg-white/12'}`}>{v}</button>
              ))}
            </div>
          </div>
          <div>
            <div className="label">{t('Double page')}</div>
            <div className="flex flex-col gap-1">
              {([['single', t('Page simple'), <RectangleVertical key="s" size={15} />], ['double', t('Double page'), <BookOpen key="d" size={15} />], ['auto', t('Auto (double en paysage)'), <MonitorSmartphone key="a" size={15} />]] as [Spread, string, React.ReactNode][]).map(([k, label, icon]) => (
                <button key={k} onClick={() => set<Spread>('spread', setSpread)(k)} className={`flex items-center gap-2 rounded-lg px-3 py-2 text-start ${spread === k ? 'bg-accent text-black' : 'hover:bg-white/10'}`}>{icon}{label}</button>
              ))}
            </div>
          </div>
          <SoundToggle />
          <a className="btn btn-ghost h-9 w-full text-xs" href={fileUrl(item.card.id)} download><Download size={15} />{t('Télécharger l\'EPUB')}</a>
        </div>
      )}

      <div className={`absolute inset-x-0 bottom-0 z-20 flex h-12 items-center gap-3 px-3 transition-opacity sm:px-5 ${ui ? 'opacity-100' : 'pointer-events-none opacity-0'}`} style={{ background: c.bg }}>
        <button className="btn btn-icon h-9 w-9 hover:bg-black/10" onClick={prev} title={t('Page précédente')}><ChevronLeft size={20} /></button>
        <span className="hidden w-44 truncate text-xs opacity-60 sm:block">{pageInfo}</span>
        <input type="range" className="slider flex-1" min={0} max={1000} value={Math.round(percent * 1000)} disabled={!located}
          style={{ ['--fill' as string]: `${percent * 100}%` }} onChange={e => seek(Number(e.target.value) / 1000)} />
        <span className="w-12 text-right text-xs tabular-nums opacity-70">{Math.round(percent * 100)}%</span>
        <button className="btn btn-icon h-9 w-9 hover:bg-black/10" onClick={next} title={t('Page suivante')}><ChevronRight size={20} /></button>
      </div>
    </div>
    <ReadAlong item={item} port={port} ready={ready} bg={c.bg} fg={c.fg} />
    </>
  )
}

/** Each chapter of the table of contents with the share of the book before it. */
async function chapterMarks(b: Book): Promise<Mark[]> {
  const list = flatten(b.navigation?.toc ?? [])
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
    marks.push({ label: n.label.trim(), pct: b.locations.percentageFromCfi(cfi) })
  }
  return marks
}

function Toc({ items, depth, current, onPick }: { items: NavItem[]; depth: number; current: string; onPick: (href: string) => void }) {
  return (
    <>
      {items.map(n => (
        <div key={n.id + n.href}>
          <button onClick={() => onPick(n.href)} style={{ paddingLeft: 8 + depth * 14 }}
            className={`block w-full truncate rounded-lg py-1.5 pe-2 text-start ${n.label.trim() === current ? 'bg-accent-soft text-accent' : 'hover:bg-white/8'}`}>{n.label.trim()}</button>
          {n.subitems && n.subitems.length > 0 && <Toc items={n.subitems} depth={depth + 1} current={current} onPick={onPick} />}
        </div>
      ))}
    </>
  )
}
