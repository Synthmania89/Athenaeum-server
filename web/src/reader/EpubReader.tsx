import { useNavigate } from '@tanstack/react-router'
import type { Book, Contents, Location, NavItem, Rendition } from 'epubjs'
import { ArrowLeft, Bookmark, ChevronLeft, ChevronRight, Download, List, Maximize, Search, Settings2, Volume2 } from 'lucide-react'
import { useCallback, useEffect, useMemo, useRef, useState } from 'react'
import { fileUrl, itemLabel, type ItemDetail, isDrawn } from '../api'
import { useBookJournal } from '../components/ReadState'
import { setReader, type SelectionInfo } from '../ext'
import { useOwnFonts } from '../fonts'
import { t } from '../i18n'
import { useProgressSaver } from '../progress'
import { savePref } from '../userPrefs'
import { AsideButtons } from '../components/Aside'
import { AloudBar, useAloud, type AloudSource, type Piece } from './Aloud'
import { chapterMarks, CUT, cuts, entries, fileOf, sectionOf, spineOf, titleOf } from './epubParts'
import { epubSource } from './epubSource'
import { Elsewhere } from './Elsewhere'
import { dress, knowOwnFaces, type Face } from './faces'
import { playPageTurn } from './pageSound'
import { Chapters, FindTab, minutes, PassageList, ReaderPanel, TAB_ICONS, type Chapter, type Finder } from './Panel'
import { useLook } from './PaperPanel'
import { paint } from './papers'
import { canPaint, draw, flag, isBookmark, onScreen, passageAt, usePassages, type Drawn, type Passage } from './passages'
import { Peeking } from './Peeking'
import { clipsOf, hushClip, narrated, playClip, type Clip } from './overlay'
import { cfiFromPointer, pointerFromCfi, pointersOf } from './pointer'
import { ListenButton, ReadAlong, type ReaderPort, type VoicePort } from './ReadAlong'
import { typingOrDialog, useLeaveReader, ZoomPill } from './Reader'
import { SelectionBar, type Picked } from './SelectionBar'
import { canSpeak } from './speech'
import type { Mark } from './sync'
import { flatten, plain, sentences, type Flat } from './textOf'
import { TextSettings, type Spread } from './TextSettings'
import { tapped, typeset, useTaps, useTypeset } from './typeset'
import { useZoom } from './zoom'

const pref = <T extends string>(k: string, d: T): T => { try { return (localStorage.getItem(k) as T) ?? d } catch { return d } }
const K = 'ath.reader.epub'
/** What stands at the bottom of the page while the bars are away; a tap goes from one to the next. */
const FEET = ['chapter', 'book', 'page', 'none'] as const
type Foot = (typeof FEET)[number]
type Tab = 'toc' | 'marks' | 'find'
/** Letters read in a second by most people, until the book knows better. */
const PACE = 22
const MARGIN = { narrow: 'px-1 sm:px-4 max-w-[1700px]', normal: 'px-2 sm:px-10 max-w-[1400px]', wide: 'px-6 sm:px-24 max-w-[1200px]' }

/** EPUB in the browser (epub.js): pages or one long text, one or two pages, papers, fonts, chapters, passages, search, a voice; the place follows the person. */
export default function EpubReader({ item }: { item: ItemDetail }) {
  const navigate = useNavigate(), id = item.card.id
  // Leafing through a book: nothing is saved until somebody says so.
  const [peeking, setPeeking] = useState(() => new URLSearchParams(location.search).has('peek'))
  const saver = useProgressSaver(id, item.card.seriesId, peeking)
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
  const [settings, setSettings] = useState(false)
  const [tab, setTab] = useState<Tab | null>(null)
  const [ready, setReady] = useState(false)
  const [error, setError] = useState<string | null>(null)
  const [tries, setTries] = useState(0)
  const [toc, setToc] = useState<NavItem[]>([])
  const [marks, setMarks] = useState<Mark[]>([])
  const [letters, setLetters] = useState(0)
  const [percent, setPercent] = useState(item.card.progress?.percent ?? 0)
  const [chapter, setChapter] = useState('')
  const [pageInfo, setPageInfo] = useState<{ a: number; b: number } | null>(null)
  const [located, setLocated] = useState(false)
  const [lang, setLang] = useState<string | null>(item.language)
  const [foot, setFoot] = useState<Foot>(() => pref<Foot>(`${K}.foot`, 'chapter'))

  const strips = isDrawn(item.kind), paper = useLook(undefined, undefined, strips)
  const c = paper.page, painted = useRef(c)
  const [face, setFace] = useState(() => pref<string>(`${K}.face`, 'publisher'))
  const worn = useRef(face), owns = useOwnFonts()
  const [size, setSize] = useState(() => Number(pref(`${K}.size`, '100')) || 100)
  const [leading, setLeading] = useState<string>(() => pref<string>(`${K}.leading`, '1.6'))
  const [spread, setSpread] = useState<Spread>(() => pref(`${K}.spread`, 'auto'))
  const [set, changeSet] = useTypeset(), setNow = useRef(set)
  const [taps, setTaps] = useTaps(), tapsNow = useRef(taps); tapsNow.current = taps
  const scroll = set.flow === 'scroll'

  const passages = usePassages(id), known = useRef(passages.all), drawn = useRef(new Map<Document, Drawn[]>())
  const [picked, setPicked] = useState<Picked & { cfi: string | null; contents: Contents } | null>(null), pickedNow = useRef(picked); pickedNow.current = picked
  const [asked, setAsked] = useState(''), hunt = useRef<{ words: string; cfi: string | null }>({ words: '', cfi: null })

  /** Books in Arabic or Hebrew, and some Japanese ones, turn the other way. */
  const [rtlBook, setRtlBook] = useState(false)
  const back = useRef(false)
  const zoom = useZoom('text', false)
  const { look } = zoom

  const close = useLeaveReader(item.card.seriesId)
  const carry = useCallback((target: string | undefined) => { turned.current = true; return rendition.current?.display(target) }, [])
  /** Whoever turns the page by hand goes where they like: the voice lights its sentence, and does not pull them back until it is on the page again. */
  const free = useRef(false), picking = useRef<((part: number, letter: number) => void) | null>(null)
  const go = useCallback((target: string | undefined) => { free.current = true; return carry(target) }, [carry])

  const next = useCallback(() => {
    const r = rendition.current
    if (!r) return
    free.current = true
    if (atEnd.current) {
      if (item.nextId && !peeking) void navigate({ to: '/read/$id', params: { id: String(item.nextId) }, replace: true })
      return
    }
    if (!scroll) playPageTurn(back.current ? 1 : -1)
    turned.current = true
    look.turned(back.current ? 'rtl' : 'ltr')
    void r.next()
  }, [item.nextId, navigate, look, scroll, peeking])
  const prev = useCallback(() => { const r = rendition.current; if (!r) return; free.current = true; if (!scroll) playPageTurn(back.current ? -1 : 1); turned.current = true; look.turned(back.current ? 'rtl' : 'ltr'); void r.prev() }, [look, scroll])
  const turn = useRef({ next, prev }); turn.current = { next, prev }

  const open = () => (rendition.current?.getContents() as unknown as Contents[] | undefined) ?? []
  /** Everything that is drawn over a chapter: the passages, and the words that are looked for. */
  const annotate = useCallback((x: Contents) => {
    drawn.current.set(x.document, draw(x, known.current))
    const { words, cfi } = hunt.current, body = x.document.body
    if (!body) return
    if (!words) { flag(x.document, 'found', []); flag(x.document, 'here', []); return }
    const flat = flatten(body), all = plain(flat.text), w = plain(words), out: Range[] = []
    for (let n = all.indexOf(w); n >= 0 && out.length < 400; n = all.indexOf(w, n + w.length)) { const r = flat.range(n, n + w.length); if (r) out.push(r) }
    flag(x.document, 'found', out)
    let here: Range | null = null
    if (cfi?.startsWith(`epubcfi(${x.cfiBase}!`)) { try { here = x.range(cfi) as unknown as Range } catch { /* another file */ } }
    flag(x.document, 'here', here && !here.collapsed ? [here] : [])
  }, [])
  const repaint = useCallback(() => { drawn.current.clear(); open().forEach(annotate) }, [annotate])
  useEffect(() => { known.current = passages.all; repaint() }, [passages.all, repaint])

  const drop = useCallback(() => { setPicked(null); for (const x of open()) x.window?.getSelection()?.removeAllRanges() }, [])
  const infoOf = useCallback((x: Contents, text: string, range: Range | null): SelectionInfo => {
    let sentence: string | null = null
    const block = range && (range.startContainer.nodeType === 1 ? range.startContainer as Element : range.startContainer.parentElement)?.closest('p, li, blockquote, dd, h1, h2, h3, h4, td, div')
    if (block) { const all = (block.textContent ?? '').replace(/\s+/g, ' ').trim(); sentence = sentences(all, lang ?? undefined).map(s => all.slice(s.from, s.to)).find(s => s.includes(text)) ?? null }
    return { itemId: id, seriesId: item.card.seriesId, book: itemLabel(item.card, { series: item.seriesName, kind: item.kind, alone: item.alone }), text, sentence, language: x.document.documentElement.lang || lang, chapter: inside.current || null, close: drop }
  }, [id, item, lang, drop])

  // Open the book: once, and again when pages become one long text.
  useEffect(() => {
    if (!host.current) return
    const source = epubSource(item)
    const b = source.book
    book.current = b
    const r = b.renderTo(host.current, {
      width: '100%', height: '100%', allowScriptedContent: false, minSpreadWidth: 900,
      ...(scroll ? { flow: 'scrolled', manager: 'continuous', spread: 'none' } : { flow: 'paginated', spread: spread === 'single' ? 'none' : spread === 'double' ? 'always' : 'auto' }),
    })
    rendition.current = r
    r.themes.register('page', { 'p, li, blockquote': { 'line-height': 'inherit' } })
    r.themes.select('page')

    let gone = false
    // The list grows while the book is being cut, which takes a while on a phone: it counts once it is whole.
    const total = () => (b.locations as unknown as { total?: number }).total ?? 0, seen = () => total() > 0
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
      setPageInfo(d ? { a: d.page, b: d.total } : null)
      const hit = entries(b.navigation?.toc ?? []).find(n => fileOf(n.href).endsWith(loc.start.href) || loc.start.href.endsWith(fileOf(n.href)))?.label.trim() ?? titleOf(b, loc.start.index)
      if (hit) { setChapter(hit); inside.current = hit }

      const mine = live.current && (turned.current || performance.now() > layoutUntil.current)
      if (mine) {
        if (turned.current) setPicked(null)
        turned.current = false
        anchor.current = loc.start.cfi
        place.current = { percent: percentAt(loc.start.cfi, loc), moved: true }
        keep(loc.atEnd ? true : undefined)
      }
      setPercent(place.current.percent)
      setReader({ itemId: id, seriesId: item.card.seriesId, format: 'epub', page: d?.page ?? 0, count: d?.total ?? 0,
        locator: anchor.current ?? loc.start.cfi, percent: place.current.percent, chapter: inside.current || null })
    })
    r.hooks.content.register((x: Contents) => { paint(x.document, painted.current); typeset(x.document, setNow.current, lang ?? undefined); return dress(x.document, worn.current) })
    r.hooks.content.register((x: Contents) => look.within(x.document))
    r.hooks.content.register((x: Contents) => { annotate(x) })
    // Links inside the text (notes, table of contents pages) are page turns too.
    r.hooks.content.register((x: Contents) => { (x as unknown as { on: (e: string, f: () => void) => void }).on('linkClicked', () => { turned.current = true }) })
    // Swipes turn the page; a tap turns it at the edges, and shows or hides the bars in the middle.
    let touchX = 0, touchY = 0
    r.on('touchstart', (e: TouchEvent) => { touchX = e.changedTouches[0]?.clientX ?? 0; touchY = e.changedTouches[0]?.clientY ?? 0 })
    r.on('touchend', (e: TouchEvent) => {
      // Seen closely, the finger moves the page; the arrows below turn it.
      if (look.busy() || scroll || pickedNow.current) return
      const dx = (e.changedTouches[0]?.clientX ?? 0) - touchX, dy = (e.changedTouches[0]?.clientY ?? 0) - touchY
      const words = open().some(x => !x.window?.getSelection()?.isCollapsed)
      if (Math.abs(dx) > 50 && Math.abs(dx) > Math.abs(dy) * 1.4 && !words) { if (dx < 0 !== back.current) turn.current.next(); else turn.current.prev() }
    })
    r.on('click', (e: MouseEvent, x: Contents) => {
      const doc = x?.document ?? (e.target as Node | null)?.ownerDocument, words = doc?.defaultView?.getSelection()
      if (picking.current && doc?.body) {
        const d = doc as Document & { caretPositionFromPoint?: (x: number, y: number) => { offsetNode: Node; offset: number } | null }, p = d.caretPositionFromPoint?.(e.clientX, e.clientY), c = p ? null : d.caretRangeFromPoint?.(e.clientX, e.clientY)
        const node = p?.offsetNode ?? c?.startContainer, flat = flatten(doc.body), at = node ? flat.place(node, p?.offset ?? c!.startOffset) : -1, one = at < 0 ? null : sentences(flat.text, doc.documentElement.lang || undefined).findLast(q => q.from <= at)
        if (one) { const f = picking.current; picking.current = null; f(x.sectionIndex, one.from) }
        return
      }
      if (words && !words.isCollapsed) return
      if ((e.target as Element | null)?.closest?.('a[href]')) return
      setSettings(false)
      if (pickedNow.current) { setPicked(null); return }
      const hit = doc && passageAt(doc, drawn.current.get(doc) ?? [], e.clientX, e.clientY)
      if (hit && doc) {
        const range = drawn.current.get(doc)!.find(d => d.passage.id === hit.id)!.range
        setPicked({ passage: hit, text: hit.text ?? '', rect: onScreen(doc, range), info: infoOf(x, hit.text ?? '', range), cfi: hit.cfi, contents: x }); return
      }
      const frame = doc?.defaultView?.frameElement?.getBoundingClientRect(), hb = host.current?.parentElement?.getBoundingClientRect()
      if (frame && hb && !look.busy()) {
        const does = tapped(tapsNow.current, (frame.left + e.clientX - hb.left) / hb.width, (frame.top + e.clientY) / window.innerHeight, back.current, .14)
        if (does !== 'bars' && !(scroll && tapsNow.current !== 'all')) { turn.current[does](); return }
      }
      setUi(v => !v)
    })
    // Words that are chosen: once the finger or the mouse has let go of them.
    let settled = 0
    r.on('selected', (cfi: string, x: Contents) => {
      window.clearTimeout(settled)
      settled = window.setTimeout(() => {
        const s = x.window?.getSelection(), text = s?.toString().replace(/\s+/g, ' ').trim()
        if (gone || !s || s.isCollapsed || !text || text.length > 9000) return
        const range = s.getRangeAt(0)
        setPicked({ text, rect: onScreen(x.document, range), info: infoOf(x, text, range), cfi, contents: x })
      }, 180)
    })
    r.on('keyup', (e: KeyboardEvent) => onKeyNow.current(e))

    // "?cfi=..." (a bookmark) wins over the saved progress; the place where one is, over both, when the pages are made again.
    const kept = anchor.current && place.current.moved ? anchor.current : null
    const asks = new URLSearchParams(location.search), askedCfi = kept ?? asks.get('cfi'), askedPointer = askedCfi ? null : asks.get('pointer')
    // The server counts a book as finished from 98.5 %: someone still in the last notes keeps their page.
    const p = item.card.progress
    const saved = p && (!p.finished || ((p.locator || p.pointer) && p.percent < 0.999)) ? p : null
    let start = askedCfi ?? saved?.locator ?? null
    if (!kept) place.current = { percent: saved?.percent ?? 0, moved: false }
    live.current = false
    turned.current = false
    anchor.current = null
    let resolve = () => {}
    cut.current = { done: new Promise<void>(f => { resolve = f }), resolve: () => resolve() }
    // Whatever happens, nobody is left in front of a page that says "opening".
    const late = window.setTimeout(() => { if (!gone && !live.current) setError(t('Le livre met trop de temps à s\'ouvrir.')) }, 60_000)
    source.broken.catch((e: Error) => { if (!gone && !live.current) setError(e.message) })
    source.open()
      .then(() => {
        const meta = (b as unknown as { package?: { metadata?: { direction?: string; language?: string } } }).package?.metadata
        back.current = meta?.direction === 'rtl'
        if (!gone) { setRtlBook(back.current); if (meta?.language) setLang(meta.language) }
      })
      .then(() => { const json = cuts.load(item); if (json) { try { b.locations.load(json) } catch { /* cut again below */ } } })
      // The last pages were read in KOReader: its place, in our own terms.
      .then(async () => { const p = askedPointer ?? (start ? null : saved?.pointer); if (p) start = await cfiFromPointer(b, p) ?? start })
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
        const docs = (r.getContents() as unknown as Contents[]).map(x => x.document?.fonts?.ready)
        await Promise.race([Promise.all(docs), new Promise(f => setTimeout(f, 1500))])
        if (gone) return
        if (found) await r.display(found)
        await new Promise(f => setTimeout(f, 60))
        if (gone) return
        anchor.current = found ?? (r.currentLocation() as unknown as Location | undefined)?.start?.cfi ?? null
        if (askedCfi || askedPointer && start) place.current = { percent: percentAt((askedCfi ?? start)!, r.location), moved: true }
        live.current = true
        source.shown()
        // Opening a started book puts it first in "Continue"; its place does not change.
        if (saved && found && !kept) keep()
        setPercent(place.current.percent)
        setError(null)
        setReady(true)
      })
      .then(() => b.loaded.navigation).then(nav => { if (!gone) { setToc(nav.toc); setNarrator(narrated(b)) } })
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
        if (anchor.current && (saved || askedCfi || place.current.moved)) {
          place.current.percent = percentAt(anchor.current)
          setPercent(place.current.percent)
          if (!atEnd.current) keep()
        }
        setLetters(total() * CUT)
        cut.current?.resolve()
        const m = await chapterMarks(b)
        if (!gone) setMarks(m)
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
      window.clearTimeout(late); window.clearTimeout(settled)
      ro.disconnect()
      window.clearTimeout(sized)
      setReader(null); setReady(false); setPicked(null)
      drawn.current.clear()
      b.destroy()
      book.current = null
      rendition.current = null
    }
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [id, tries, scroll])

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
  const resize = useCallback(() => { const r = rendition.current, box = host.current; if (r && box) r.resize(box.clientWidth, box.clientHeight) }, [])

  // Look and layout follow the settings live (the first run, before the first page, only sets them).
  useEffect(() => {
    relayout(() => {
      const r = rendition.current!
      r.themes.fontSize(`${size}%`)
      r.themes.override('line-height', leading, true)
    })
  }, [size, leading, relayout, tries, scroll])
  useEffect(() => {
    setNow.current = set
    if (!live.current) return
    open().forEach(x => typeset(x.document, set, lang ?? undefined))
    // The width of the text is measured once its new letters are there.
    relayout(resize)
  }, [set, lang, relayout, resize])
  // Another paper moves nothing: the page is only painted again.
  useEffect(() => { painted.current = c; for (const x of open()) paint(x.document, c) }, [c])
  useEffect(() => {
    knowOwnFaces(owns); worn.current = face
    const r = rendition.current
    if (!r) return
    void Promise.all(open().map(x => dress(x.document, face))).then(() => { if (rendition.current === r && worn.current === face) relayout(() => {}) })
  }, [face, relayout, owns])
  useEffect(() => {
    if (!ready || scroll) return
    relayout(() => { rendition.current!.spread(spread === 'single' ? 'none' : spread === 'double' ? 'always' : 'auto', 900); resize() })
  }, [spread, ready, relayout, resize, scroll])

  // What "read and listen" needs from this reader.
  const voiceNow = useRef<VoicePort | null>(null)
  const port = useMemo<ReaderPort>(() => ({
    voice: () => voiceNow.current,
    itemId: id,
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
  }), [id, go])

  // ---------------------------------------------------------------- the voice

  const [narrator, setNarrator] = useState(false), ownVoice = useRef(false)
  const source = useMemo(() => {
    interface Now { doc: Document; index: number; flat: Flat; list: { from: number; to: number; clip?: Clip }[]; contents: Contents; own: boolean }
    let now: Now | null = null
    /** What the book's own narrator says of each file, once it was asked for. */
    const told = new Map<number, Clip[] | null>()
    const at = (index: number) => {
      const x = open().find(o => o.sectionIndex === index)
      if (!x?.document.body) return null
      const clips = ownVoice.current ? told.get(index) : null, own = !!clips
      if (now?.doc !== x.document || now.own !== own) {
        const flat = flatten(x.document.body), said = clips?.flatMap(clip => { const el = x.document.getElementById(clip.id), s = el && flat.span(el); return s ? [{ ...s, clip }] : [] })
        now = { doc: x.document, index, flat, contents: x, own, list: said ?? sentences(flat.text, x.document.documentElement.lang || undefined) }
      }
      return now
    }
    const prepare = async (index: number) => { const b = book.current; if (ownVoice.current && b && !told.has(index)) told.set(index, await clipsOf(b, index)) }
    const piece = (index: number, n: number): Piece | null => { const s = now?.list[n]; return s && now ? { part: index, n, text: now.flat.text.slice(s.from, s.to) } : null }
    const seen = (r: Range | null) => { const h = host.current?.getBoundingClientRect(); if (!h || !r || !now) return true; const q = [...r.getClientRects()][0]; if (!q) return true; const f = now.doc.defaultView!.frameElement!.getBoundingClientRect(), x = f.left + q.left + 2, y = f.top + q.top + 2; return x >= h.left - 2 && x < h.right && y >= h.top - 2 && y < h.bottom - 8 }
    const range = (p: Piece, from = 0, to = p.text.length) => { const s = now?.list[p.n]; return s ? now!.flat.range(s.from + from, s.from + to) : null }
    const other = async (index: number, by: 1 | -1): Promise<Piece | null> => {
      const b = book.current; if (!b) return null
      const all = spineOf(b)
      for (let i = index + by; i >= 0 && i < all.length; i += by) {
        if (all[i].linear === false) continue
        await prepare(i); await carry(all[i].href); await new Promise(f => setTimeout(f, 60))
        const x = at(i); if (x?.list.length) return piece(i, by > 0 ? 0 : x.list.length - 1)
      }
      return null
    }
    const show = async (p: Piece, turn = true) => {
      if (!at(p.part)) { const b = book.current; if (b && turn) await carry(spineOf(b)[p.part]?.href); if (!at(p.part)) return }
      const r = range(p); if (!r || !now) return
      for (const o of open()) flag(o.document, 'voice', o.document === now.doc ? [r] : [])
      const there = seen(range(p, 0, 1)); if (there) free.current = false; else if (turn) await carry(now.contents.cfiFromRange(r))
    }
    const clear = () => { for (const o of open()) flag(o.document, 'voice', []) }
    // ---- a recording beside the book: where it is, in shares of the book, is lit in the text
    let starts: Promise<number[]> | null = null, lit = '', busy = false
    const partStarts = () => (starts ??= (async () => { await cut.current?.done; const b = book.current; return b ? spineOf(b).map(s => b.locations.percentageFromCfi(`epubcfi(${s.cfiBase}!/4/2/1:0)`)) : [] })())
    const lengths = new Map<number, number>()
    const lengthOf = async (part: number) => {
      const known = lengths.get(part) ?? at(part)?.flat.text.length; if (known != null) { lengths.set(part, known); return known }
      const b = book.current, sec = b && spineOf(b)[part]; if (!b || !sec) return 0
      const kept = !!sec.document
      try { const root = await sec.load(b.load.bind(b)), n = flatten((root.querySelector('body') ?? root) as Element).text.length; lengths.set(part, n); return n } catch { return 0 } finally { if (!kept) sec.unload() }
    }
    const voice: VoicePort = {
      share: async (part, letter) => { const s = await partStarts(), end = s.find((v, i) => i > part && v > s[part]) ?? 1, all = await lengthOf(part); return s[part] + (all ? Math.min(1, letter / all) : 0) * (end - s[part]) },
      show: async pct => {
        if (busy) return
        busy = true
        try {
          const b = book.current, s = await partStarts(); if (!b || !s.length) return
          const part = s.findLastIndex((v, i) => v <= pct + 1e-9 && spineOf(b)[i].linear !== false); if (part < 0) return
          if (!at(part)) { if (free.current) return; await carry(spineOf(b)[part].href); await new Promise(f => setTimeout(f, 60)); if (!at(part)) return }
          const end = s.find((v, i) => i > part && v > s[part]) ?? 1, letter = (pct - s[part]) / Math.max(1e-9, end - s[part]) * now!.flat.text.length, n = Math.max(0, now!.list.findLastIndex(x => x.from <= letter)), key = `${part}.${n}.${free.current}`
          if (key === lit || !now!.list[n]) return
          lit = key; const p = piece(part, n)!; await show(p, !free.current)
        } finally { busy = false }
      },
      clear: () => { lit = ''; clear() }, follow: () => { free.current = false; lit = '' }, away: () => free.current,
      pick: done => { picking.current = done; return () => { if (picking.current === done) picking.current = null } },
    }
    return {
      voice,
      first: async () => {
        const loc = rendition.current?.currentLocation() as unknown as Location | undefined, index = loc?.start?.index ?? 0
        await prepare(index); const x = at(index)
        if (!x) return null
        let from = 0
        try {
          const start = x.contents.range(loc!.start.cfi) as unknown as Range
          const n = x.list.findIndex(s => { const r = x.flat.range(s.from, s.to); return r && r.compareBoundaryPoints(Range.START_TO_END, start) > 0 })
          from = n < 0 ? 0 : n
          while (from < x.list.length - 1 && !seen(x.flat.range(x.list[from].from, x.list[from].from + 1))) from++
        } catch { /* from the top of the chapter */ }
        return x.list.length ? piece(index, from) : other(index, 1)
      },
      next: async (p: Piece) => (at(p.part) && now!.list.length > p.n + 1 ? piece(p.part, p.n + 1) : other(p.part, 1)),
      prev: async (p: Piece) => (at(p.part) && p.n > 0 ? piece(p.part, p.n - 1) : other(p.part, -1)),
      /** The sentence that holds this letter. */
      from: async (part: number, letter: number) => { await prepare(part); const x = at(part); return x?.list.length ? piece(part, Math.max(0, x.list.findLastIndex(q => q.from <= letter))) : null },
      show: (p: Piece) => show(p),
      word: (p: Piece, n: number) => { if (!at(p.part)) return; const r = range(p, n, n + 1); if (r && !seen(r) && !turned.current) void carry(now!.contents.cfiFromRange(r)) },
      clear,
      own: { has: narrator, use: ownVoice, hush: hushClip, play: (p: Piece, rate: number, done: (ok: boolean) => void) => { const clip = at(p.part)?.list[p.n]?.clip, b = book.current; if (!clip || !b) return false; void playClip(b, clip, rate, done); return true } },
    } satisfies AloudSource & { voice: VoicePort; from: (part: number, letter: number) => Promise<Piece | null> }
  }, [carry, narrator])
  voiceNow.current = source.voice
  const aloud = useAloud(source, lang)
  const aloudFrom = async () => {
    const p = picked; if (!p) return
    const range = p.contents.window?.getSelection()?.rangeCount ? p.contents.window.getSelection()!.getRangeAt(0) : p.cfi ? p.contents.range(p.cfi) as unknown as Range : null
    const letter = range ? flatten(p.contents.document.body).place(range.startContainer, range.startOffset) : -1, part = p.contents.sectionIndex
    drop(); aloud.start(letter < 0 ? null : await source.from(part, letter))
  }

  // ---------------------------------------------------------------- passages and search

  const mark = async (color: Passage['color'], style: Passage['style'], note?: string) => {
    if (!picked) return
    if (picked.passage) { await passages.change(picked.passage.id, { color, style, ...(note != null ? { note } : {}) }); if (note != null) drop(); else setPicked({ ...picked, passage: { ...picked.passage, color, style } }); return }
    if (!picked.cfi) return
    const b = book.current
    const ends = () => { try { return pointersOf(picked.contents.range(picked.cfi!) as unknown as Range, picked.contents.sectionIndex) ?? {} } catch { return {} } }
    const p = { cfi: picked.cfi, text: picked.text, color, style, chapter: inside.current || undefined, percent: b && b.locations.length() > 0 ? b.locations.percentageFromCfi(picked.cfi) : place.current.percent, pointer: rendition.current ? pointerFromCfi(rendition.current, picked.cfi) : undefined, ...ends(), ...(note ? { note } : {}) }
    drop(); await passages.add(p)
  }
  /** The bookmark of the page that is on the screen. */
  const [span, setSpan] = useState<{ from: number; to: number } | null>(null)
  useEffect(() => { const loc = rendition.current?.location, b = book.current; setSpan(loc && b && letters ? { from: b.locations.percentageFromCfi(loc.start.cfi), to: b.locations.percentageFromCfi(loc.end.cfi) } : null) }, [percent, pageInfo, letters])
  const here = passages.all.find(p => isBookmark(p) && !p.note && (p.cfi === anchor.current || span != null && p.percent >= span.from - 1e-6 && p.percent < Math.max(span.to, span.from + 1e-6)))
  const bookmark = (note?: string) => {
    if (here && !note) { void passages.remove(here.id); return }
    const loc = rendition.current?.location; if (!loc) return
    void passages.add({ cfi: loc.start.cfi, percent: place.current.moved || span == null ? place.current.percent : span.from, chapter: inside.current || undefined, ...(note ? { note } : {}) })
  }
  const bookmarkNow = useRef(bookmark); bookmarkNow.current = bookmark
  useEffect(() => { const on = () => bookmarkNow.current(); window.addEventListener('ath:bookmark', on); return () => window.removeEventListener('ath:bookmark', on) }, [])

  const find = useCallback<Finder>(async (words, found, stop) => {
    const b = book.current; if (!b) return
    hunt.current = { words, cfi: null }; repaint()
    const all = spineOf(b), w = plain(words)
    for (let i = 0; i < all.length; i++) {
      if (stop()) return
      const sec = all[i], shown = !!sec.document
      try {
        const root = await sec.load(b.load.bind(b)), body = root.ownerDocument?.body ?? root.querySelector('body')
        if (body && !stop()) {
          const flat = flatten(body), text = plain(flat.text), where = titleOf(b, i), hits = [], line = (x: string) => x.replace(/\n/g, ' ')
          for (let n = text.indexOf(w); n >= 0 && hits.length < 200; n = text.indexOf(w, n + w.length)) {
            const r = flat.range(n, n + w.length); if (!r) continue
            const cfi = sec.cfiFromRange(r)
            hits.push({ key: cfi + n, where, before: `${n > 46 ? '…' : ''}${line(flat.text.slice(Math.max(0, n - 46), n))}`, match: flat.text.slice(n, n + w.length), after: `${line(flat.text.slice(n + w.length, n + w.length + 70))}…`,
              go: () => { hunt.current = { words, cfi }; void go(cfi)?.then(() => repaint()) } })
          }
          found(hits, (i + 1) / all.length)
        }
      } catch { /* a chapter that does not come: the others are searched */ } finally { if (!shown) try { sec.unload() } catch { /* already gone */ } }
      if (i % 8 === 7) await new Promise(f => setTimeout(f))
    }
  }, [go, repaint])
  const forget = useCallback(() => { hunt.current = { words: '', cfi: null }; repaint() }, [repaint])

  // ---------------------------------------------------------------- how long

  const { data: diary } = useBookJournal(id)
  const seconds = diary?.pace ?? (letters ? letters / PACE : null)
  const chapters = useMemo<Chapter[]>(() => {
    const depth = new Map<string, number>(), walk = (l: NavItem[], d: number) => l.forEach(n => { depth.set(n.href, d); walk(n.subitems ?? [], d + 1) })
    walk(toc, 0)
    const at = new Map(marks.map(m => [m.href, m.pct])), list = entries(toc)
    return list.map((n, i) => {
      const from = at.get(n.href) ?? null
      // It goes on until the next one of its own depth, or of a higher one.
      const after = list.slice(i + 1).find(x => (depth.get(x.href) ?? 0) <= (depth.get(n.href) ?? 0) && at.get(x.href) != null && (from == null || at.get(x.href)! > from))
      return { key: n.href, title: n.label.trim(), depth: depth.get(n.href) ?? 0, from, to: from == null ? null : after ? at.get(after.href)! : 1 }
    })
  }, [toc, marks])
  const current = useMemo(() => chapters.filter(x => x.from != null && x.from <= percent + 1e-4 && (x.to ?? 1) > percent + 1e-4).sort((a, b) => b.depth - a.depth)[0] ?? null, [chapters, percent])
  useEffect(() => { if (current) { setChapter(current.title); inside.current = current.title } }, [current])
  const left = seconds == null ? null : { chapter: current?.to != null ? Math.max(0, current.to - percent) * seconds : null, book: Math.max(0, 1 - percent) * seconds }

  // ---------------------------------------------------------------- keys

  const onKey = (e: KeyboardEvent) => {
    if (typingOrDialog(e)) return
    if (e.key === 'Escape') { if (picked) drop(); else if (settings) setSettings(false); else if (tab) setTab(null); else close(); return }
    if ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === 'f') { e.preventDefault(); setTab('find'); return }
    if (e.ctrlKey || e.metaKey || e.altKey) return
    const on = back.current ? 'ArrowLeft' : 'ArrowRight', off = back.current ? 'ArrowRight' : 'ArrowLeft'
    if (e.key === on || e.key === 'PageDown' || e.key === ' ' && !e.shiftKey) { e.preventDefault(); next() }
    if (e.key === off || e.key === 'PageUp' || e.key === ' ' && e.shiftKey) { e.preventDefault(); prev() }
  }
  const onKeyNow = useRef(onKey); onKeyNow.current = onKey
  useEffect(() => {
    const h = (e: KeyboardEvent) => onKeyNow.current(e)
    window.addEventListener('keydown', h)
    return () => window.removeEventListener('keydown', h)
  }, [])

  const seek = (p: number) => {
    const b = book.current, r = rendition.current
    if (!b || !r || b.locations.length() === 0) return
    void go(b.locations.cfiFromPercentage(p))
  }
  const toChapter = (href: string) => { const b = book.current, sec = b && sectionOf(b, href), part = href.split('#')[1]; void go(sec ? sec.href + (part ? `#${part}` : '') : href); setTab(null) }
  const footText = foot === 'none' ? null : [
    foot === 'chapter' ? left?.chapter != null ? t('{time} dans le chapitre', { time: minutes(left.chapter) }) : chapter : foot === 'book' ? left ? t('{time} dans le livre', { time: minutes(left.book) }) : chapter : pageInfo && !scroll ? t('Page {a} sur {b} du chapitre', { a: pageInfo.a, b: pageInfo.b }) : chapter,
    `${Math.round(percent * 100)} %`]
  const nextFoot = () => { const n = FEET[(FEET.indexOf(foot) + 1) % FEET.length]; setFoot(n); savePref(`${K}.foot`, n) }
  const icon = 'btn btn-icon h-9 w-9 hover:bg-black/10'
  const edges = zoom.level <= 1 && !scroll && taps !== 'all'
  const [toRight, toLeft] = rtlBook !== (taps === 'left') ? [prev, next] : [next, prev]

  return (
    <>
    <div dir="ltr" className="reader-frame fixed left-0 top-0 z-50 select-none" style={{ background: c.bg, color: c.fg, transition: 'background-color .35s ease, color .35s ease' }}>
      {/* One page keeps a readable line length; two pages use the width. */}
      <div ref={zoom.box} className="reader-box absolute inset-x-0 bottom-12 top-12 overflow-auto">
        <div ref={zoom.stage} className="relative h-full w-full origin-top-left">
          <div className={`mx-auto h-full ${MARGIN[set.margin]} ${spread === 'single' || scroll ? set.margin === 'narrow' ? '!max-w-[1100px]' : set.margin === 'wide' ? '!max-w-[760px]' : '!max-w-[880px]' : ''}`}>
            {/* Measured by the layout, so without padding: it would push the text off to the right. */}
            <div key={String(scroll)} ref={host} className="h-full w-full overflow-hidden" />
          </div>
        </div>
      </div>
      {/* Edge zones turn the page; the middle is left to the text (selection, links). */}
      {edges && <>
        <button aria-label={t(toLeft === next ? 'Page suivante' : 'Page précédente')} className="absolute bottom-12 left-0 top-12 z-10 w-[max(.6rem,calc(50%_-_41rem))] cursor-w-resize sm:w-[max(2.4rem,calc(50%_-_41rem))]" onClick={toLeft} />
        <button aria-label={t(toRight === next ? 'Page suivante' : 'Page précédente')} className="absolute bottom-12 right-0 top-12 z-10 w-[max(.6rem,calc(50%_-_41rem))] cursor-e-resize sm:w-[max(2.4rem,calc(50%_-_41rem))]" onClick={toRight} />
      </>}

      <ZoomPill zoom={zoom} />
      {!ready && !error && <div className="absolute inset-0 grid place-items-center text-sm" style={{ background: c.bg }}><span className="flex items-center gap-3 opacity-60"><span className="h-5 w-5 animate-spin rounded-full border-2 border-current border-t-transparent" />{t('Ouverture du livre…')}</span></div>}
      {error && (
        <div className="absolute inset-0 z-10 grid place-items-center p-6 text-center">
          <div>
            <p className="mx-auto mb-5 max-w-md leading-relaxed">{error}</p>
            <div className="flex flex-wrap justify-center gap-3">
              <button className="btn btn-primary" onClick={() => { setError(null); setReady(false); setTries(n => n + 1) }}>{t('Réessayer')}</button>
              <a className="btn hover:bg-black/10" href={fileUrl(id)} download><Download size={18} />{t('Télécharger')}</a>
              <button className="btn hover:bg-black/10" onClick={close}>{t('Retour')}</button>
            </div>
          </div>
        </div>
      )}

      <div className={`absolute inset-x-0 top-0 z-20 flex h-12 items-center gap-1 px-2 transition-opacity sm:gap-2 sm:px-4 ${ui ? 'opacity-100' : 'pointer-events-none opacity-0'}`} style={{ background: c.bg }}>
        <button className={icon} onClick={close} title={t('Retour')} aria-label={t('Retour')}><ArrowLeft size={20} /></button>
        <div className="min-w-0 flex-1">
          <div className="truncate text-sm font-semibold">{itemLabel(item.card, { series: item.seriesName, kind: item.kind, alone: item.alone })}</div>
          <div className="truncate text-xs opacity-60">{chapter || item.authors || item.seriesName}</div>
        </div>
        <ListenButton item={item} port={port} className={icon} />
        <AsideButtons at={{ where: 'reader', itemId: id, seriesId: item.card.seriesId, kind: item.kind }} className={icon} />
        {(canSpeak() || narrator) && <button className={`${icon} ${aloud.state !== 'off' ? 'text-accent' : ''}`} onClick={() => (aloud.state === 'off' ? aloud.start() : aloud.stop())} title={narrator ? t('Écouter le narrateur du livre') : t('Lire à voix haute')} aria-label={t('Lire à voix haute')}><Volume2 size={19} /></button>}
        <button className={icon} aria-pressed={!!here} onClick={() => bookmark()} title={here ? t('Enlever le signet') : t('Signet ici')} aria-label={here ? t('Enlever le signet') : t('Signet ici')}><Bookmark size={18} className={here ? 'fill-current text-accent' : ''} /></button>
        <button className={`${icon} hidden sm:inline-flex`} onClick={() => setTab('find')} title={t('Chercher dans le livre')} aria-label={t('Chercher dans le livre')}><Search size={18} /></button>
        <button className={icon} onClick={() => { setSettings(false); setTab(x => (x ? null : 'toc')) }} title={t('Chapitres et passages')} aria-label={t('Chapitres et passages')}><List size={19} /></button>
        <button className={`${icon} hidden sm:inline-flex`} onClick={() => document.fullscreenElement ? void document.exitFullscreen() : void document.documentElement.requestFullscreen()} title={t('Plein écran')} aria-label={t('Plein écran')}><Maximize size={18} /></button>
        <button className={icon} onClick={() => { setTab(null); setSettings(v => !v) }} title={t('Réglages')} aria-label={t('Réglages')}><Settings2 size={19} /></button>
      </div>

      {tab && <ReaderPanel<Tab> tab={tab} onTab={setTab} onClose={() => setTab(null)} tabs={[
        { id: 'toc', name: 'Chapitres', icon: TAB_ICONS.list, body: <Chapters all={chapters} at={percent} current={current?.key ?? entries(toc).find(n => n.label.trim() === chapter)?.href ?? null} seconds={seconds} onPick={x => toChapter(x.key)} none={t('Ce livre n\'a pas de table des matières.')} /> },
        { id: 'marks', name: 'Passages', icon: TAB_ICONS.marks, count: passages.all.length, body: <PassageList all={passages.all} onAdd={() => bookmark()} added={!!here} onPick={p => { if (p.cfi) void go(p.cfi); else if (p.pointer && book.current) void cfiFromPointer(book.current, p.pointer).then(c => { if (c) void go(c); else seek(p.percent) }); else seek(p.percent); setTab(null) }} onDelete={p => void passages.remove(p.id)} onNote={(p, note) => { if (p) void passages.change(p.id, { note }); else if (here) void passages.change(here.id, { note }); else bookmark(note) }}
          empty={canPaint() ? t('Choisissez des mots dans le texte pour les surligner ou écrire une note.') : t('Choisissez des mots dans le texte pour les garder ici, avec une note. Ce navigateur ne sait pas les colorer.')} /> },
        { id: 'find', name: 'Chercher', icon: TAB_ICONS.find, body: <FindTab run={find} start={asked} onStart={setAsked} onClear={forget} onPick={() => { if (window.innerWidth < 640) setTab(null) }}
          paper={{ item: item.card.id, language: lang ?? item.language, go: p => { if (p.pointer && book.current) void cfiFromPointer(book.current, p.pointer).then(c => { if (c) void go(c); else seek(p.percent) }); else seek(p.percent) } }} /> },
      ]} />}

      {settings && <ReaderPanel<'set'> tab="set" onTab={() => {}} onClose={() => setSettings(false)} title={t('Réglages')} tabs={[{ id: 'set', name: 'Réglages', icon: Settings2, body: (
        <TextSettings paper={strips ? null : paper} size={size} setSize={v => { setSize(v); savePref(`${K}.size`, String(v)) }} face={face} setFace={v => { setFace(v); savePref(`${K}.face`, v) }} owns={owns} leading={leading} setLeading={v => { setLeading(v); savePref(`${K}.leading`, v) }}
          spread={spread} setSpread={v => { setSpread(v); savePref(`${K}.spread`, v) }} set={set} change={changeSet} taps={taps} setTaps={setTaps} file={fileUrl(id)} />
      ) }]} />}

      {picked && <SelectionBar key={picked.passage?.id ?? picked.cfi} picked={picked} onClose={drop} onMark={(a, b) => void mark(a, b)} onNote={note => void mark(picked.passage?.color ?? 'yellow', picked.passage?.style ?? 'fill', note)}
        onDelete={picked.passage ? () => { void passages.remove(picked.passage!.id); drop() } : undefined} onFind={() => { setAsked(picked.text.slice(0, 80)); drop(); setTab('find') }} onAloud={canSpeak() ? () => void aloudFrom() : undefined} />}
      <AloudBar aloud={aloud} lang={lang} />
      {peeking ? <Peeking onRead={() => { setPeeking(false); place.current.moved = true; window.setTimeout(() => { if (anchor.current) saver.save({ locator: anchor.current, pointer: rendition.current ? pointerFromCfi(rendition.current, anchor.current) : undefined, percent: Math.max(.001, place.current.percent) }) }, 50) }} />
        : <Elsewhere itemId={id} mine={() => place.current.percent} onGo={p => { if (p.locator) void go(p.locator); else seek(p.percent) }} />}

      {!ui && footText && <button className="read-foot" onClick={nextFoot} title={t('Autre chose ici')}><span className="truncate">{footText[0]}</span><span>{footText[1]}</span></button>}
      <div className={`absolute inset-x-0 bottom-0 z-20 flex h-12 items-center gap-2 px-3 transition-opacity sm:gap-3 sm:px-5 ${ui ? 'opacity-100' : 'pointer-events-none opacity-0'}`} style={{ background: c.bg }}>
        <button className={icon} onClick={rtlBook ? next : prev} title={t(rtlBook ? 'Page suivante' : 'Page précédente')} aria-label={t(rtlBook ? 'Page suivante' : 'Page précédente')}><ChevronLeft size={20} /></button>
        <span className="hidden w-48 truncate text-xs opacity-60 sm:block">{left?.chapter != null ? t('{time} dans le chapitre', { time: minutes(left.chapter) }) : pageInfo && !scroll ? t('Page {a} sur {b} du chapitre', { a: pageInfo.a, b: pageInfo.b }) : ''}</span>
        <input type="range" className="slider flex-1" min={0} max={1000} value={Math.round(percent * 1000)} disabled={!located} aria-label={t('Place dans le livre')} dir={rtlBook ? 'rtl' : 'ltr'}
          style={{ ['--fill' as string]: `${percent * 100}%` }} onChange={e => seek(Number(e.target.value) / 1000)} />
        <span className="min-w-12 whitespace-nowrap text-right text-xs tabular-nums opacity-70">{left && <span className="me-3 hidden md:inline">{t('{time} dans le livre', { time: minutes(left.book) })}</span>}{Math.round(percent * 100)} %</span>
        <button className={icon} onClick={rtlBook ? prev : next} title={t(rtlBook ? 'Page précédente' : 'Page suivante')} aria-label={t(rtlBook ? 'Page précédente' : 'Page suivante')}><ChevronRight size={20} /></button>
      </div>
    </div>
    <ReadAlong item={item} port={port} ready={ready} bg={c.bg} fg={c.fg} />
    </>
  )
}

export type { Face }
