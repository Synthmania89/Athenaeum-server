import { useQuery, useQueryClient } from '@tanstack/react-query'
import { useNavigate, useParams, useRouter } from '@tanstack/react-router'
import { ArrowDown, ArrowLeft, ArrowRight, Bookmark, BookOpen, ChevronLeft, ChevronRight, Focus, ImagePlus, KeyRound, LayoutGrid, List, Maximize, Minus, MonitorSmartphone, MoveHorizontal, Plus, RectangleVertical, Search, Settings2, X } from 'lucide-react'
import { lazy, Suspense, useCallback, useEffect, useLayoutEffect, useMemo, useRef, useState } from 'react'
import { api, ApiError, itemLabel, pageUrl, type ItemDetail, isDrawn } from '../api'
import { AsideButtons, AsideHost } from '../components/Aside'
import { ExtOutlet } from '../components/ExtUi'
import { useBookJournal } from '../components/ReadState'
import { useMe } from '../auth'
import { PageAsPicture } from '../components/BookPictures'
import { Modal, Toast } from '../components/Modal'
import { freshItem, useProgressSaver } from '../progress'
import { savePref } from '../userPrefs'
import { t } from '../i18n'
import { pageSoundOn, playPageTurn } from './pageSound'
import { holdThemeSong } from '../themeSong'
import { setReader } from '../ext'
import { Owl } from '../components/Logo'
import { offlineState } from '../offline'
import { ListenButton, ReadAlong, type ReaderPort } from './ReadAlong'
import { PaperPanel, useLook } from './PaperPanel'
import { inkTables } from './papers'
import { useZoom, type Zoom } from './zoom'
import { FrameView } from './FrameView'
import { type Frame } from './frames'
import { Elsewhere } from './Elsewhere'
import { boxesTo, chosenWords, markUnder, PageLayer, Thumbs, type Box } from './PageLayer'
import { Chapters, FindTab, minutes, PassageList, ReaderPanel, TAB_ICONS, type Chapter, type Finder, type Tab as PanelTab } from './Panel'
import { isBookmark, usePassages, type Passage } from './passages'
import { Peeking } from './Peeking'
import { SelectionBar, type Picked } from './SelectionBar'
import { TapChoice } from './TextSettings'
import { tapped, useTaps } from './typeset'

const EpubReader = lazy(() => import('./EpubReader'))

/** From right to left (manga), from left to right (comics), or one long strip downwards (manhwa, webtoons). */
type Reading = 'rtl' | 'ltr' | 'vertical'
type Fit = 'height' | 'width' | 'original'
/** Single page, two pages side by side, two pages only when the screen is landscape, or one frame after the other. */
type Spread = 'single' | 'double' | 'auto' | 'frames'

const pref = <T extends string>(k: string, d: T): T => { try { return (localStorage.getItem(k) as T) ?? d } catch { return d } }
const setPref = (k: string, v: string) => savePref(k, v)

/** Manga, manhwa and manhua are read differently: each has its own settings, a series without a type those of its library. */
const typeOf = (item: ItemDetail) => item.origin ?? item.kind
const isReading = (v: string): v is Reading => v === 'rtl' || v === 'ltr' || v === 'vertical'

/** What this person chose: for the series, else for all those of its type. Null: never chose. */
function chosen(item: ItemDetail): { way: Reading; of: 'series' | 'type' } | null {
  const one = pref<string>(`ath.reader.series.${item.card.seriesId}`, '')
  if (isReading(one)) return { way: one, of: 'series' }
  const all = pref<string>(`ath.reader.${typeOf(item)}.reading`, '')
  if (isReading(all)) return { way: all, of: 'type' }
  // Before 2.1 there was one choice for the whole library; it still holds for the series whose type is not known.
  if (item.origin) return null
  if (pref<string>(`ath.reader.${item.kind}.mode`, '') === 'webtoon') return { way: 'vertical', of: 'type' }
  const dir = pref<string>(`ath.reader.${item.kind}.dir`, '')
  return isReading(dir) ? { way: dir, of: 'type' } : null
}
/** Names of the types, as in "for all manhwa". */
const ALL_OF: Record<string, string> = { manga: 'Pour tous les mangas', manhwa: 'Pour tous les manhwas', manhua: 'Pour tous les manhuas', comic: 'Pour toutes les BD' }

/** Page width to ask for: what the screen shows, rounded up; the page as it is in the file only when asked for. `strip`: the width of the strip, in CSS pixels. */
function pageWidth(fit: Fit, double: boolean, strip: number | null) {
  const dpr = Math.min(window.devicePixelRatio || 1, 2)
  const need = strip != null ? Math.min(window.innerWidth, strip) * dpr : fit === 'height' ? window.innerHeight * 0.72 * dpr : (window.innerWidth / (double ? 2 : 1)) * dpr
  if (strip == null && fit === 'original') return undefined
  // Beyond 2400 a page takes much longer to come and looks the same: the server sends it as it is when it is not much larger.
  return Math.min(2400, Math.max(600, Math.ceil(need / 200) * 200))
}

/** Back to the page the reader was opened from (book, audiobook, series, home), or the series when there is none. */
export function useLeaveReader(seriesId: number) {
  const navigate = useNavigate()
  const router = useRouter()
  return useCallback(() => {
    if (router.history.canGoBack()) router.history.back()
    else void navigate({ to: '/series/$id', params: { id: String(seriesId) } })
  }, [navigate, router, seriesId])
}

/** Keys belong to a field or a dialog when one is in use, not to the pages behind it. */
export const typingOrDialog = (e: KeyboardEvent) =>
  !!document.querySelector('[data-modal]') || (e.target instanceof Element && !!e.target.closest('input:not([type=range]), textarea, select'))

/** The reader of a book, with room beside it for what a plugin opens there, and for its windows. */
export function ReaderPage() {
  const { id } = useParams({ strict: false }) as { id: string }
  return <><Opened itemId={Number(id)} /><AsideHost where="reader" itemId={Number(id)} /><ExtOutlet /></>
}
function Opened({ itemId }: { itemId: number }) {
  // Reading is quiet: the music of the page stops with the first look at the book, and none starts while it is open.
  useEffect(() => { holdThemeSong('reader', true); return () => holdThemeSong('reader', false) }, [])
  // Always asked again when the reader opens: a copy kept in memory would open the book at an older place,
  // and the reader would then save that older place over the real one.
  const { data: item, error } = useQuery({ queryKey: ['read', itemId], queryFn: () => freshItem(itemId), gcTime: 0, staleTime: Infinity })
  const loading = <div className="fixed inset-0 grid place-items-center bg-black text-dim">{t('Chargement…')}</div>
  if (!item && error) return (
    <div className="fixed inset-0 grid place-items-center bg-black p-6 text-center">
      <div><Owl pose="asleep" size={200} className="mb-5" /><p className="mb-5 text-dim">{offlineState().offline ? t('Ce livre n\'est pas sur l\'appareil, et le serveur est hors de portée.') : t('Ce livre ne s\'ouvre pas : {msg}', { msg: error.message })}</p>
        <button className="btn btn-primary" onClick={() => history.length > 1 ? history.back() : location.assign(document.baseURI)}>{t('Retour')}</button></div>
    </div>
  )
  if (!item) return loading
  // EPUB is read in the browser too, like comics: no app to open.
  if (item.card.format === 'epub') return <Suspense fallback={loading}><EpubReader key={item.card.id} item={item} /></Suspense>
  return <ImageReader key={item.card.id} item={item} itemId={itemId} />
}

/** Page to open: "?page=12" (a bookmark) wins over the saved progress. */
function firstPage(item: ItemDetail) {
  const last = Math.max(0, item.card.pageCount - 1)
  const asked = Number(new URLSearchParams(location.search).get('page'))
  const p = item.card.progress
  return Math.min(last, asked > 0 ? asked - 1 : p && !p.finished ? p.page : 0)
}

function ImageReader({ item, itemId }: { item: ItemDetail; itemId: number }) {
  const navigate = useNavigate()
  const [peeking, setPeeking] = useState(() => new URLSearchParams(location.search).has('peek'))
  const saver = useProgressSaver(item.card.id, item.card.seriesId, peeking)
  const back = useLeaveReader(item.card.seriesId)

  const kindKey = `ath.reader.${typeOf(item)}`
  const [choice, setChoice] = useState(() => chosen(item))
  // Pages several times taller than wide are pieces of a strip, whatever the series is said to be.
  const [strip, setStrip] = useState(false)
  const auto: Reading = strip ? 'vertical' : item.reading ?? (item.kind === 'manga' ? 'rtl' : 'ltr')
  const reading = choice?.way ?? auto
  const mode = reading === 'vertical' ? 'strip' : 'paged'
  const dir = reading === 'rtl' ? 'rtl' : 'ltr'
  const [fit, setFit] = useState<Fit>('height')
  const [stripWidth, setStripWidth] = useState(() => Math.min(100, Math.max(30, Number(pref<string>('ath.reader.strip.width', '100')) || 100)))
  const [spreadMode, setSpreadMode] = useState<Spread>('single')
  const framed = mode === 'paged' && spreadMode === 'frames', zoom = useZoom(framed ? 'frames' : mode)
  const [frames, setFrames] = useState<Frame[]>([]), [frame, setFrame] = useState(-1), cameFrom = useRef<'before' | 'after'>('before'), [wholeFirst, setWholeFirst] = useState(() => pref<string>('ath.reader.frames.whole', 'false') === 'true')
  const [coverAlone, setCoverAlone] = useState(true)
  const [wide, setWide] = useState<Set<number>>(() => new Set())
  const [landscape, setLandscape] = useState(() => window.innerWidth > window.innerHeight)
  const [page, setPage] = useState(() => firstPage(item))
  const [jump, setJump] = useState<{ page: number } | null>(null)
  const [ui, setUi] = useState(true)
  const [settings, setSettings] = useState(false)
  const [tab, setTab] = useState<'pages' | 'toc' | 'marks' | 'find' | null>(null)
  const [taps, setTaps] = useTaps()
  const [gap, setGap] = useState(() => Number(pref<string>('ath.reader.gap', '0')) || 0)
  // Two pages that do not belong together: from this one on, they are put together the other way.
  const [apart, setApart] = useState<Set<number>>(() => new Set(pref<string>(`ath.reader.apart.${item.card.id}`, '').split(',').filter(Boolean).map(Number)))
  const pdf = item.card.format === 'pdf'
  const passages = usePassages(item.card.id), [picked, setPicked] = useState<Picked & { page: number; boxes: Box[] } | null>(null)
  const [asked, setAsked] = useState(''), [found, setFound] = useState<Map<number, Box[]>>(() => new Map()), [hit, setHit] = useState<{ page: number; boxes: Box[] } | null>(null)
  const { data: outline } = useQuery({ queryKey: ['outline', item.card.id, item.version], queryFn: () => api.get<{ title: string; page: number; depth: number }[]>(`api/items/${item.card.id}/outline`), staleTime: Infinity, enabled: pdf || item.card.format === 'archive' })
  const { data: diary } = useBookJournal(item.card.id)
  // A book of text in a PDF can be read on another paper too. Never what is drawn: another paper would change the colours of the strips.
  const drawn = isDrawn(item.kind), paper = useLook('ath.reader.pdf', 'none', drawn), tint = item.card.format === 'pdf' && !paper.plain ? paper.page : null
  useEffect(() => { zoom.look.moved = () => setUi(false); return () => { zoom.look.moved = () => {} } }, [zoom.look])
  // An administrator can make a cover or a backdrop of the page on screen.
  const me = useMe()
  const qc = useQueryClient()
  const [taken, setTaken] = useState<number | null>(null)
  const [said, setSaid] = useState<string | null>(null)
  const opened = useRef<number | null>(null)

  // Each type keeps its own settings; those of the library, from before, until they are changed.
  useEffect(() => {
    const own = <T extends string>(key: string, d: T) => pref<T>(`${kindKey}.${key}`, pref<T>(`ath.reader.${item.kind}.${key}`, d))
    setFit(own('fit', 'height'))
    setSpreadMode(own('spread', 'single'))
    setCoverAlone(own<string>('coverAlone', 'true') !== 'false')
  }, [item, kindKey])

  const choose = (way: Reading) => { savePref(`ath.reader.series.${item.card.seriesId}`, way); setChoice({ way, of: 'series' }) }
  const chooseForAll = () => { savePref(`ath.reader.${typeOf(item)}.reading`, reading); savePref(`ath.reader.series.${item.card.seriesId}`, ''); setChoice({ way: reading, of: 'type' }) }
  const automatic = () => {
    savePref(`ath.reader.series.${item.card.seriesId}`, '')
    for (const k of [`${kindKey}.reading`, ...(item.origin ? [] : [`ath.reader.${item.kind}.mode`, `ath.reader.${item.kind}.dir`])]) if (pref<string>(k, '')) savePref(k, '')
    setChoice(null)
  }
  const tall = useRef(new Map<number, boolean>())
  const measured = useCallback((n: number, w: number, h: number) => {
    tall.current.set(n, h > w * 2.3)
    if (tall.current.size >= 2 && [...tall.current.values()].filter(Boolean).length >= 2 && [...tall.current.values()].filter(Boolean).length > tall.current.size / 2) setStrip(true)
  }, [])

  // window.Athenaeum.reader for plugins (page bookmarks).
  useEffect(() => {
    const count = item.card.pageCount
    setReader({ itemId: item.card.id, seriesId: item.card.seriesId, format: item.card.format, page, count, locator: null, percent: count > 1 ? page / (count - 1) : 1 })
  }, [item, page])
  useEffect(() => () => setReader(null), [])

  useEffect(() => {
    const on = () => setLandscape(window.innerWidth > window.innerHeight)
    window.addEventListener('resize', on)
    return () => window.removeEventListener('resize', on)
  }, [])
  useEffect(() => setWide(new Set()), [itemId])

  const count = item?.card.pageCount ?? 0
  const double = mode === 'paged' && (spreadMode === 'double' || (spreadMode === 'auto' && landscape))
  // Pages grouped two by two; the cover and pages already wide (a spread in the file) stay alone.
  const spreads = useMemo(() => {
    const list: number[][] = []
    for (let i = 0; i < count;) {
      if (!double || (coverAlone && i === 0) || wide.has(i) || wide.has(i + 1) || i === count - 1 || apart.has(i)) { list.push([i]); i += 1 }
      else { list.push([i, i + 1]); i += 2 }
    }
    return list
  }, [count, double, coverAlone, wide, apart])
  const spreadIndex = Math.max(0, spreads.findIndex(sp => sp.includes(page)))
  const shown = spreads[spreadIndex] ?? [page]
  const lastShown = shown[shown.length - 1]
  // The next page keeps the zoom, and starts at its first corner.
  useLayoutEffect(() => { if (mode === 'paged') zoom.look.turned(dir) }, [shown[0], mode, dir, fit, double, zoom.look])
  // A frame fills the screen: the page is asked for larger.
  const width = useMemo(() => (framed ? 2000 : pageWidth(fit, double, mode === 'strip' ? 9 * stripWidth : null)), [fit, double, mode, stripWidth, framed])
  const url = useCallback((n: number) => (item ? pageUrl(item.card.id, n, item.version, width) : ''), [item, width])

  // Save the place. A finished book opened again stays finished until a page is turned.
  useEffect(() => {
    if (count === 0 || mode !== 'paged') return
    if (opened.current == null) { opened.current = page; if (item.card.progress?.finished) return }
    else if (item.card.progress?.finished && page === opened.current) return
    saver.save({ page: lastShown, percent: (lastShown + 1) / count, finished: lastShown >= count - 1 ? true : undefined })
  }, [lastShown, page, item, count, saver, mode])
  // In a strip a page can be ten screens long: the place inside it counts as well.
  const scrolled = useCallback((n: number, inside: number, end: boolean) => {
    setPage(n)
    if (item.card.progress?.finished && !end && opened.current == null) { opened.current = n; return }
    if (item.card.progress?.finished && n === opened.current && !end) return
    opened.current = -1
    saver.save({ page: n, percent: end ? 1 : Math.min(0.999, Math.max(0.001, (n + inside) / count)), finished: end ? true : undefined })
  }, [item, count, saver])

  // The next pages are fetched in advance so that turning is instant, but only once the page to read is there, and one at a time:
  // five together on a slow line, and the one being waited for comes last.
  const [come, setCome] = useState<string[]>([])
  const there = shown.every(n => come.includes(url(n)))
  const ahead = useRef<HTMLImageElement[]>([])
  useEffect(() => {
    if (mode !== 'paged' || !there) return
    let gone = false
    const fetchNext = (n: number) => {
      if (gone || n > Math.min(count - 1, lastShown + 4)) return
      const im = new Image()
      im.onload = () => { measured(n, im.naturalWidth, im.naturalHeight); fetchNext(n + 1) }
      im.onerror = () => fetchNext(n + 1)
      im.fetchPriority = 'low'
      im.src = url(n)
      ahead.current = [...ahead.current.slice(-5), im]
    }
    fetchNext(lastShown + 1)
    return () => { gone = true }
  }, [lastShown, there, count, mode, url, measured])

  // One frame after the other, then the next page; back, the last frame of the page before.
  const cutPage = useCallback((all: Frame[]) => { setFrames(all); setFrame(!all.length ? -1 : cameFrom.current === 'after' ? all.length - 1 : wholeFirst ? -1 : 0) }, [wholeFirst])
  const pictured = useCallback((im: HTMLImageElement) => { const n = page; measured(n, im.naturalWidth, im.naturalHeight); setCome(h => [...h.slice(-7), url(n)]) }, [page, measured, url])
  useEffect(() => { setFrames([]); setFrame(-1) }, [page, framed])

  const go = useCallback((delta: number) => {
    if (framed) {
      const to = frame + delta
      if (frames.length && to < frames.length && to >= (wholeFirst ? -1 : 0)) { setFrame(to); return }
      cameFrom.current = delta < 0 ? 'after' : 'before'
    }
    const next = spreadIndex + delta
    if (next >= spreads.length) {
      if (item.nextId) void navigate({ to: '/read/$id', params: { id: String(item.nextId) }, replace: true })
      return
    }
    const target = spreads[Math.max(0, next)][0]
    if (target !== spreads[spreadIndex]?.[0]) playPageTurn((delta > 0) === (dir === 'ltr') ? -1 : 1)
    setPage(target)
  }, [spreadIndex, spreads, item, navigate, dir, framed, frame, frames, wholeFirst])

  /** Slider, "go to the audio": the long strip has to scroll there too. */
  const jumpTo = useCallback((n: number) => { cameFrom.current = 'before'; setPage(n); setJump({ page: n }) }, [])
  const at = useRef({ page, count, opened: page })
  at.current.page = page; at.current.count = count
  const port = useMemo<ReaderPort>(() => ({
    itemId: item.card.id,
    percent: () => at.current.page / Math.max(1, at.current.count),
    moved: () => at.current.page !== at.current.opened,
    marks: () => Promise.resolve([]),
    goTo: pct => jumpTo(Math.min(at.current.count - 1, Math.max(0, Math.floor(pct * at.current.count)))),
  }), [item.card.id, jumpTo])

  useEffect(() => {
    const onKey = (e: KeyboardEvent) => {
      if (typingOrDialog(e)) return
      if (e.key === 'Escape') back()
      if (mode !== 'paged') return
      const fwd = dir === 'ltr' ? 'ArrowRight' : 'ArrowLeft', bwd = dir === 'ltr' ? 'ArrowLeft' : 'ArrowRight'
      if (e.key === fwd || e.key === ' ' || e.key === 'PageDown') { e.preventDefault(); go(1) }
      if (e.key === bwd || e.key === 'PageUp') { e.preventDefault(); go(-1) }
      if (e.key === 'ArrowDown' || e.key === 'ArrowUp') { const b = zoom.box.current; b?.scrollBy({ top: b.clientHeight * (e.key === 'ArrowDown' ? 0.35 : -0.35), behavior: 'smooth' }) }
    }
    window.addEventListener('keydown', onKey)
    return () => window.removeEventListener('keydown', onKey)
  })

  // ---------------------------------------------------------------- passages, search, chapters
  const chapters = useMemo<Chapter[]>(() => (outline ?? []).map((c, i, all) => { const after = all.slice(i + 1).find(x => x.depth <= c.depth && x.page > c.page); return { key: `${i}`, title: c.title, depth: c.depth, from: c.page / Math.max(1, count), to: (after?.page ?? count) / Math.max(1, count), note: `${c.page + 1}` } }), [outline, count])
  const share = (page + .5) / Math.max(1, count), chapter = chapters.filter(c => c.from! <= share && c.to! > share).sort((a, b) => b.depth - a.depth)[0] ?? null
  const drop = useCallback(() => { setPicked(null); window.getSelection()?.removeAllRanges() }, [])
  useEffect(() => {
    if (!pdf) return
    let wait = 0
    const look = () => {
      window.clearTimeout(wait)
      wait = window.setTimeout(() => {
        const w = chosenWords(); if (!w) return
        setPicked({ text: w.text, rect: w.rect, page: w.page, boxes: w.boxes, info: { itemId: item.card.id, seriesId: item.card.seriesId, book: itemLabel(item.card, { series: item.seriesName, kind: item.kind, alone: item.alone }), text: w.text, sentence: w.sentence, language: item.language, chapter: null, close: drop } })
      }, 260)
    }
    document.addEventListener('selectionchange', look)
    return () => { window.clearTimeout(wait); document.removeEventListener('selectionchange', look) }
  }, [pdf, item, drop])
  useEffect(() => { setPicked(null) }, [page])
  const mark = (color: Passage['color'], style: Passage['style'], note?: string) => {
    if (!picked) return
    if (picked.passage) { void passages.change(picked.passage.id, { color, style, ...(note != null ? { note } : {}) }); if (note != null) drop(); else setPicked({ ...picked, passage: { ...picked.passage, color, style } }); return }
    void passages.add({ page: picked.page, boxes: boxesTo(picked.boxes), text: picked.text, color, style, percent: (picked.page + .5) / count, chapter: chapter?.title, ...(note ? { note } : {}) }); drop()
  }
  const here = passages.all.find(p => isBookmark(p) && p.page != null && shown.includes(p.page))
  const bookmark = (note?: string) => { if (here && !note) void passages.remove(here.id); else if (here) void passages.change(here.id, { note }); else void passages.add({ page, percent: (page + .5) / count, chapter: chapter?.title, ...(note ? { note } : {}) }) }
  const bookmarkNow = useRef(bookmark); bookmarkNow.current = bookmark
  useEffect(() => { const on = () => bookmarkNow.current(); window.addEventListener('ath:bookmark', on); return () => window.removeEventListener('ath:bookmark', on) }, [])
  const find = useCallback<Finder>(async (words, tell, stop) => {
    setFound(new Map()); setHit(null)
    for (let from: number | null = 0; from != null && !stop();) {
      const got: { hits: { page: number; before: string; match: string; after: string; boxes: Box[] }[]; next: number | null } = await api.get(`api/items/${item.card.id}/find?q=${encodeURIComponent(words)}&from=${from}&count=40`)
      if (stop()) return
      setFound(m => { const n = new Map(m); got.hits.forEach(h => n.set(h.page, [...(n.get(h.page) ?? []), ...h.boxes])); return n })
      tell(got.hits.map((h, i) => ({ key: `${h.page}.${i}`, before: h.before, match: h.match, after: h.after, where: t('Page {n}', { n: h.page + 1 }), go: () => { setHit({ page: h.page, boxes: h.boxes }); jumpTo(h.page) } })), (got.next ?? count) / count)
      from = got.next
    }
  }, [item.card.id, count, jumpTo])
  const layer = (n: number, image: () => HTMLImageElement | null) => <PageLayer key={`l${n}`} image={image} id={item.card.id} page={n} version={item.version} words={pdf} marks={passages.all.filter(p => p.page === n)} found={found.get(n)} here={hit?.page === n ? hit.boxes : undefined} onNote={() => { setSettings(false); setTab('marks') }} />
  const left = diary?.pace ? Math.max(0, 1 - (lastShown + 1) / Math.max(1, count)) * diary.pace : null

  const tap = (e: React.MouseEvent) => {
    if (!window.getSelection()?.isCollapsed) return
    if (picked) { setPicked(null); return }
    const under = markUnder(e.clientX, e.clientY, passages.all)
    if (under) { const p = under.passage; setPicked({ passage: p, text: p.text ?? '', rect: under.rect, page: p.page!, boxes: [], info: { itemId: item.card.id, seriesId: item.card.seriesId, book: itemLabel(item.card, { series: item.seriesName, kind: item.kind, alone: item.alone }), text: p.text ?? '', sentence: null, language: item.language, chapter: p.chapter, close: drop } }); return }
    if (mode === 'strip') { setUi(v => !v); return }
    const does = tapped(taps, e.clientX / window.innerWidth, e.clientY / window.innerHeight, dir === 'rtl')
    if (does === 'bars') setUi(v => !v); else go(does === 'next' ? 1 : -1)
  }

  /** Only what has something to show gets a layer: a comic without a note stays as light as before. */
  const written = (n: number) => pdf || passages.all.some(p => p.page === n && (p.note || p.boxes))
  const change = <T extends string>(key: string, set: (v: T) => void) => (v: T) => { set(v); setPref(`${kindKey}.${key}`, v) }

  return (
    <>
    <div dir="ltr" className={`reader-frame fixed left-0 top-0 z-50 select-none bg-black text-white ${tint ? 'tinted' : ''}`} style={{ ...(tint && { background: tint.bg, color: tint.fg, '--page-bg': tint.bg }) } as React.CSSProperties}>
      {tint && <svg aria-hidden className="absolute h-0 w-0"><filter id="ath-ink" colorInterpolationFilters="sRGB"><feColorMatrix type="matrix" values=".2126 .7152 .0722 0 0 .2126 .7152 .0722 0 0 .2126 .7152 .0722 0 0 0 0 0 1 0" />
        <feComponentTransfer><feFuncR type="table" tableValues={inkTables(tint)[0]} /><feFuncG type="table" tableValues={inkTables(tint)[1]} /><feFuncB type="table" tableValues={inkTables(tint)[2]} /></feComponentTransfer></filter></svg>}
      {framed ? <div className="absolute inset-0" onClick={tap}><FrameView key={url(page)} src={url(page)} alt={t('Page {n}', { n: page + 1 })} rtl={dir === 'rtl'} at={frame} frames={frames} onFrames={cutPage} onImage={pictured} /></div> : mode === 'paged' ? (
        <div ref={zoom.box} className="reader-box absolute inset-0 overflow-auto" onClick={tap}>
          {/* It grows with a page larger than the window: a page centred in the window itself would lose its top and its left side. */}
          <div ref={zoom.stage} className={`relative flex origin-top-left items-center justify-center ${fit === 'height' ? 'h-full w-full' : fit === 'width' ? 'min-h-full w-full' : 'min-h-full w-max min-w-full'} ${dir === 'rtl' ? 'flex-row-reverse' : ''}`} style={shown.length > 1 && gap ? { gap } : undefined}>
            {shown.map(n => (
              <Page key={url(n)} n={n} src={url(n)} alt={t('Page {n}', { n: n + 1 })}
                onLoad={im => { zoom.look.arrived(); measured(n, im.naturalWidth, im.naturalHeight); setCome(h => [...h.slice(-7), url(n)]); if (im.naturalWidth > im.naturalHeight * 1.1 && !wide.has(n)) setWide(w => new Set(w).add(n)) }}
                className={fit === 'height' ? `max-h-full object-contain ${shown.length > 1 ? 'max-w-[50%]' : 'max-w-full'}`
                  : fit === 'width' ? (shown.length > 1 ? 'w-1/2' : 'w-full') : 'max-w-none shrink-0'} />
            ))}
            {shown.map(n => written(n) && layer(n, () => zoom.stage.current?.querySelector<HTMLImageElement>(`[data-n="${n}"]`) ?? null))}
          </div>
        </div>
      ) : (
        <Strip zoom={zoom} count={count} url={url} width={stripWidth} start={page} inside={insideOf(item, page)} jump={jump} onPlace={scrolled} onTap={tap}
          over={n => (Math.abs(n - page) <= 2 && written(n) ? layer(n, () => zoom.stage.current?.querySelector<HTMLImageElement>(`[data-page="${n}"]`) ?? null) : null)}
          next={item.nextId ? () => void navigate({ to: '/read/$id', params: { id: String(item.nextId) }, replace: true }) : undefined} back={back} name={itemLabel(item.card, { series: item.seriesName, kind: item.kind, alone: item.alone })} />
      )}

      <div className={`reader-bar absolute inset-x-0 top-0 flex items-center gap-3 bg-gradient-to-b from-black/85 to-transparent px-4 pb-8 pt-3 pointer-events-none transition-opacity ${ui ? 'opacity-100 [&>button]:pointer-events-auto' : 'opacity-0'}`}>
        <button className="btn btn-icon hover:bg-white/10" onClick={back} title={t('Retour')}><ArrowLeft /></button>
        <div className="min-w-0 flex-1">
          <div className="truncate text-sm font-semibold">{item.seriesName}</div>
          <div className="truncate text-xs opacity-70">{[itemLabel(item.card, { series: item.seriesName, kind: item.kind, alone: item.alone, here: true }), chapter?.title].filter(Boolean).join(', ')}</div>
        </div>
        <ListenButton item={item} port={port} className="btn btn-icon hover:bg-white/10" />
        <AsideButtons at={{ where: 'reader', itemId: item.card.id, seriesId: item.card.seriesId, kind: item.kind }} className="btn btn-icon hover:bg-white/10" size={20} />
        <button className="btn btn-icon hover:bg-white/10" aria-pressed={!!here} onClick={() => bookmark()} title={here ? t('Enlever le signet') : t('Signet ici')} aria-label={here ? t('Enlever le signet') : t('Signet ici')}><Bookmark size={19} className={here ? 'fill-current text-accent' : ''} /></button>
        {pdf && <button className="btn btn-icon hidden hover:bg-white/10 sm:inline-flex" onClick={() => setTab('find')} title={t('Chercher dans le livre')} aria-label={t('Chercher dans le livre')}><Search size={19} /></button>}
        <button className="btn btn-icon hover:bg-white/10" onClick={() => { setSettings(false); setTab(x => (x ? null : chapters.length ? 'toc' : 'pages')) }} title={t('Pages, chapitres et passages')} aria-label={t('Pages, chapitres et passages')}><List size={20} /></button>
        <button className="btn btn-icon hidden hover:bg-white/10 sm:inline-flex" onClick={() => document.fullscreenElement ? void document.exitFullscreen() : void document.documentElement.requestFullscreen()} title={t('Plein écran')}><Maximize size={20} /></button>
        <button className="btn btn-icon hover:bg-white/10" onClick={() => { setTab(null); setSettings(v => !v) }} title={t('Réglages')} aria-label={t('Réglages')}><Settings2 size={20} /></button>
      </div>

      <ZoomPill zoom={zoom} />
      {settings && ui && <ReaderPanel<'set'> tab="set" onTab={() => {}} onClose={() => setSettings(false)} title={t('Réglages')} tabs={[{ id: 'set', name: 'Réglages', icon: Settings2, body: (
        <div className="space-y-4 p-2 text-sm">
          <div>
            <Choice label={t('Sens de lecture')} value={reading} onChange={choose} options={[
              ['rtl', <Way key="r" name={t('Droite → gauche')} what={t('Mangas')} />, <ArrowLeft size={16} />],
              ['ltr', <Way key="l" name={t('Gauche → droite')} what={t('BD et comics')} />, <ArrowRight size={16} />],
              ['vertical', <Way key="v" name={t('Vers le bas, en continu')} what={t('Manhwas et webtoons')} />, <ArrowDown size={16} />]]} />
            <div className="mt-2 px-1 text-xs leading-relaxed text-dim">
              {!choice ? t(item.origin === 'manhwa' ? 'Automatique : c\'est un manhwa.' : item.origin === 'manhua' ? 'Automatique : c\'est un manhua.' : item.origin === 'manga' ? 'Automatique : c\'est un manga.' : strip ? 'Automatique : les pages sont des bandes.' : 'Automatique.')
                : choice.of === 'series' ? t('Votre choix pour cette série.') : t('Votre choix pour toutes celles de ce type.')}
              {choice && <span className="mt-1.5 flex flex-wrap gap-x-4 gap-y-1.5">
                {choice.of === 'series' && ALL_OF[typeOf(item)] && <button className="font-semibold text-accent hover:underline" onClick={chooseForAll}>{t(ALL_OF[typeOf(item)])}</button>}
                <button className="font-semibold text-accent hover:underline" onClick={automatic}>{t('Revenir à l\'automatique')}</button>
              </span>}
            </div>
          </div>
          {mode === 'strip' && (
            <label className="block">
              <span className="label flex justify-between">{t('Largeur de la bande')}<span className="tabular-nums">{stripWidth} %</span></span>
              <input type="range" className="slider w-full" min={30} max={100} step={5} value={stripWidth} style={{ ['--fill' as string]: `${(stripWidth - 30) / 0.7}%` }}
                onChange={e => { const n = Number(e.target.value); setStripWidth(n); savePref('ath.reader.strip.width', String(n)) }} />
            </label>
          )}
          {mode === 'paged' && (
            <>
              <Choice label={t('Affichage')} value={spreadMode} onChange={change<Spread>('spread', setSpreadMode)}
                options={[['single', t('Page simple'), <RectangleVertical size={15} />], ['double', t('Double page'), <BookOpen size={15} />], ['auto', t('Auto (double en paysage)'), <MonitorSmartphone size={15} />],
                  ...(item.kind === 'comic' || item.kind === 'manga' ? [['frames', <Way key="f" name={t('Case par case')} what={t('Pour les petits écrans')} />, <Focus size={15} />] as [Spread, React.ReactNode, React.ReactNode]] : [])]} />
              {framed && <label className="flex cursor-pointer items-center gap-2 px-1"><input type="checkbox" className="accent-[var(--accent)]" checked={wholeFirst} onChange={e => { setWholeFirst(e.target.checked); setPref('ath.reader.frames.whole', String(e.target.checked)) }} />{t('La page entière d\'abord')}</label>}
              {(spreadMode === 'double' || spreadMode === 'auto') && (
                <label className="flex cursor-pointer items-center gap-2 px-1">
                  <input type="checkbox" className="accent-[var(--accent)]" checked={coverAlone}
                    onChange={e => { setCoverAlone(e.target.checked); setPref(`${kindKey}.coverAlone`, String(e.target.checked)) }} />
                  {t('Couverture seule')}
                </label>
              )}
              {double && <>
                <button className="mt-1 flex w-full items-center gap-2 rounded-lg px-3 py-2 text-start hover:bg-white/10" aria-pressed={apart.has(shown[0])} onClick={() => { const n = new Set(apart); if (n.has(shown[0])) n.delete(shown[0]); else n.add(shown[0]); setApart(n); setPref(`ath.reader.apart.${item.card.id}`, [...n].join(',')) }}><MoveHorizontal size={16} className={apart.has(shown[0]) ? 'text-accent' : ''} />{apart.has(shown[0]) ? t('Remettre les pages comme avant') : t('Décaler d’une page à partir d’ici')}</button>
                <label className="mt-2 block px-1"><span className="label flex justify-between">{t('Espace entre les deux pages')}<span className="tabular-nums">{gap} px</span></span>
                  <input type="range" className="slider w-full" min={0} max={60} step={2} value={gap} style={{ ['--fill' as string]: `${gap / .6}%` }} onChange={e => { const n = Number(e.target.value); setGap(n); setPref('ath.reader.gap', String(n)) }} /></label>
              </>}
            </>
          )}
          {mode === 'paged' && !framed && <Choice label={t('Ajuster')} value={fit} onChange={change<Fit>('fit', setFit)} options={[['height', t('Hauteur')], ['width', t('Largeur')], ['original', t('Original')]]} />}
          {!framed && <ZoomChoice zoom={zoom} />}
          {item.card.format === 'pdf' && !drawn && <PaperPanel look={paper} printed />}
          {mode === 'paged' && <TapChoice taps={taps} setTaps={setTaps} />}
          {mode === 'paged' && <SoundToggle />}
          {me.isAdmin && (mode === 'paged' ? shown : [page]).map((n, _, all) => (
            <button key={n} className="flex w-full items-center gap-2 rounded-lg px-3 py-2 text-start hover:bg-white/10" onClick={() => { setSettings(false); setTaken(n) }}><ImagePlus size={16} className="shrink-0" />{all.length > 1 ? t('Prendre la page {n} comme image', { n: n + 1 }) : t('Prendre cette page comme image')}</button>
          ))}
        </div>
      ) }]} />}
      {tab && <ReaderPanel tab={tab} onTab={setTab} onClose={() => setTab(null)} tabs={([
        chapters.length > 0 && { id: 'toc', name: 'Chapitres', icon: TAB_ICONS.list, body: <Chapters all={chapters} at={share} current={chapter?.key ?? null} seconds={diary?.pace ?? null} onPick={c => { jumpTo(Math.round(c.from! * count)); setTab(null) }} none="" /> },
        { id: 'pages', name: 'Pages', icon: LayoutGrid, body: <Thumbs count={count} url={n => pageUrl(item.card.id, n, item.version, 200)} at={shown} marked={new Set(passages.all.flatMap(p => (p.page != null ? [p.page] : [])))} onPick={n => { jumpTo(n); setTab(null) }} /> },
        { id: 'marks', name: 'Passages', icon: TAB_ICONS.marks, count: passages.all.length, body: <PassageList all={passages.all} onAdd={() => bookmark()} added={!!here} onPick={p => { if (p.page != null) jumpTo(p.page); setTab(null) }} onDelete={p => void passages.remove(p.id)} onNote={(p, note) => { if (p) void passages.change(p.id, { note }); else bookmark(note) }}
          empty={pdf ? t('Choisissez des mots dans la page pour les surligner ou écrire une note.') : t('Mettez un signet à une page, ou une note : vous les retrouverez ici.')} /> },
        pdf && { id: 'find', name: 'Chercher', icon: TAB_ICONS.find, body: <FindTab run={find} start={asked} onStart={setAsked} onClear={() => { setFound(new Map()); setHit(null) }} onPick={() => { if (window.innerWidth < 640) setTab(null) }}
          paper={{ item: item.card.id, language: item.language, go: p => { if (p.page != null) jumpTo(p.page) } }} /> },
      ] as (PanelTab<'pages' | 'toc' | 'marks' | 'find'> | false)[]).filter(x => !!x)} />}
      {picked && <SelectionBar key={picked.passage?.id ?? picked.text} picked={picked} onClose={drop} onMark={(a, b) => mark(a, b)} onNote={note => mark(picked.passage?.color ?? 'yellow', picked.passage?.style ?? 'fill', note)}
        onDelete={picked.passage ? () => { void passages.remove(picked.passage!.id); drop() } : undefined} onFind={() => { setAsked(picked.text.slice(0, 80)); drop(); setTab('find') }} />}
      {peeking ? <Peeking onRead={() => { setPeeking(false); window.setTimeout(() => saver.save({ page: lastShown, percent: (lastShown + 1) / count }), 50) }} />
        : <Elsewhere itemId={item.card.id} mine={() => at.current.page / Math.max(1, at.current.count)} say={p => t('page {n}', { n: p.page + 1 })} onGo={p => jumpTo(p.page)} />}
      {pdf && count === 0 && <LockedPdf id={item.card.id} />}
      {taken != null && (
        <Modal title={t('Page {n}', { n: taken + 1 })} onClose={() => setTaken(null)} wide>
          <PageAsPicture itemId={item.card.id} seriesId={item.card.seriesId} kind={item.kind} single={!item.prevId && !item.nextId} src={pageUrl(item.card.id, taken, item.version, 1200)} page={taken}
            onDone={text => { setTaken(null); if (text) { setSaid(text); window.setTimeout(() => setSaid(null), 3000) }; void qc.invalidateQueries({ queryKey: ['item'] }); void qc.invalidateQueries({ queryKey: ['series'] }); void qc.invalidateQueries({ queryKey: ['home'] }); void qc.invalidateQueries({ queryKey: ['series-list'] }) }} />
        </Modal>
      )}
      {said && <Toast text={said} />}

      <div className={`reader-bar absolute inset-x-0 bottom-0 flex items-center gap-3 bg-gradient-to-t from-black/85 to-transparent px-4 pb-4 pt-10 pointer-events-none transition-opacity ${ui ? 'opacity-100 [&>button]:pointer-events-auto [&>input]:pointer-events-auto' : 'opacity-0'}`}>
        <button className="btn btn-icon hover:bg-white/10" disabled={dir === 'ltr' ? !item.prevId : !item.nextId}
          onClick={() => { const t = dir === 'ltr' ? item.prevId : item.nextId; if (t) void navigate({ to: '/read/$id', params: { id: String(t) }, replace: true }) }}
          title={dir === 'ltr' ? t('Tome précédent') : t('Tome suivant')}><ChevronLeft /></button>
        <span className="min-w-16 whitespace-nowrap text-center text-xs tabular-nums">{shown.length > 1 ? `${shown[0] + 1}-${lastShown + 1}` : page + 1} / {count}{left != null && left > 45 && <span className="ms-2 hidden opacity-70 sm:inline">{minutes(left)}</span>}</span>
        <input type="range" className="slider flex-1" min={0} max={Math.max(0, count - 1)} value={page} dir={dir}
          style={{ ['--fill' as string]: `${count > 1 ? (page / (count - 1)) * 100 : 100}%` }} onChange={e => jumpTo(parseInt(e.target.value))} />
        <button className="btn btn-icon hover:bg-white/10" disabled={dir === 'ltr' ? !item.nextId : !item.prevId}
          onClick={() => { const t = dir === 'ltr' ? item.nextId : item.prevId; if (t) void navigate({ to: '/read/$id', params: { id: String(t) }, replace: true }) }}
          title={dir === 'ltr' ? t('Tome suivant') : t('Tome précédent')}><ChevronRight /></button>
      </div>
    </div>
    <ReadAlong item={item} port={port} ready bg={tint?.bg ?? '#0b0b0c'} fg={tint?.fg ?? '#f2f2f2'} />
    </>
  )
}

/** A PDF without a page: it is locked, and says so; the password is asked once for everybody. */
function LockedPdf({ id }: { id: number }) {
  const qc = useQueryClient(), [word, setWord] = useState(''), [said, setSaid] = useState<string | null>(null), [busy, setBusy] = useState(false)
  const { data } = useQuery({ queryKey: ['pdf', id], queryFn: () => api.get<{ problem: string | null; pages: number }>(`api/items/${id}/pdf`), staleTime: 0 })
  const again = () => { void qc.invalidateQueries({ queryKey: ['read', id] }); void qc.invalidateQueries({ queryKey: ['item', id] }); location.reload() }
  useEffect(() => { if (data && !data.problem && data.pages > 0) again() }, [data]) // eslint-disable-line react-hooks/exhaustive-deps
  if (!data?.problem) return null
  const open = async (e: React.FormEvent) => { e.preventDefault(); setBusy(true); setSaid(null); try { await api.post(`api/items/${id}/pdf/key`, { password: word }); again() } catch (x) { setSaid(x instanceof ApiError ? x.message : t('Erreur')) } finally { setBusy(false) } }
  return (
    <div className="absolute inset-0 z-20 grid place-items-center bg-black/80 p-6 text-center">
      {data.problem === 'locked' ? (
        <form onSubmit={e => void open(e)} className="w-full max-w-sm"><KeyRound size={34} className="mx-auto mb-4 text-accent" /><h2 className="mb-2 text-lg font-bold">{t('Ce PDF a un mot de passe')}</h2><p className="mb-5 text-sm leading-relaxed text-white/70">{t('Il est demandé une seule fois, puis le livre s’ouvre comme les autres.')}</p>
          <input type="password" autoFocus className="input mb-3" value={word} onChange={e => setWord(e.target.value)} placeholder={t('Mot de passe du livre')} aria-label={t('Mot de passe du livre')} autoComplete="off" />{said && <p className="mb-3 text-sm text-red-300" role="alert">{said}</p>}
          <button className="btn btn-primary w-full" disabled={busy || !word}>{t('Ouvrir')}</button></form>
      ) : <p className="max-w-sm leading-relaxed">{t(data.problem === 'missing' ? 'Le fichier de ce livre n\'est plus à sa place sur le serveur.' : 'Le fichier de ce livre est abîmé : il ne s\'ouvre pas.')}</p>}
    </div>
  )
}

/** A page of the book: something turns while it comes, and it can be asked for again when it does not. */
function Page({ n, src, alt, className, onLoad }: { n: number; src: string; alt: string; className: string; onLoad: (im: HTMLImageElement) => void }) {
  const [state, setState] = useState<'coming' | 'here' | 'lost'>('coming')
  const [tries, setTries] = useState(0)
  // A connection that drops for a moment: two more goes before asking the reader.
  useEffect(() => { if (state !== 'lost' || tries > 1) return; const h = window.setTimeout(() => { setTries(n => n + 1); setState('coming') }, 700 * (tries + 1)); return () => window.clearTimeout(h) }, [state, tries])
  return (
    <>
      {(state !== 'lost' || tries < 2) && <img data-n={n} src={tries ? `${src}&again=${tries}` : src} alt={alt} draggable={false} fetchPriority="high" className={className}
        onLoad={e => { setState('here'); onLoad(e.currentTarget) }} onError={() => setState('lost')} style={state === 'here' ? undefined : { color: 'transparent' }} />}
      {state === 'coming' && <span className="reader-wait pointer-events-none absolute inset-0 grid place-items-center"><span className="h-8 w-8 animate-spin rounded-full border-[3px] border-white/70 border-t-transparent" /></span>}
      {state === 'lost' && tries >= 2 && (
        <div className="max-w-xs p-6 text-center" onClick={e => e.stopPropagation()}>
          <p className="mb-4 text-white/75">{t('Cette page n\'est pas arrivée.')}</p>
          <button className="btn btn-primary" onClick={() => { setTries(n => n + 1); setState('coming') }}>{t('Réessayer')}</button>
        </div>
      )}
    </>
  )
}

function Choice<T extends string>({ label, value, onChange, options }: { label: string; value: T; onChange: (v: T) => void; options: [T, React.ReactNode, React.ReactNode?][] }) {
  return (
    <div>
      <div className="label">{label}</div>
      <div className="flex flex-col gap-1">
        {options.map(([v, text, icon]) => (
          <button key={v} onClick={() => onChange(v)} className={`flex items-center gap-2 rounded-lg px-3 py-2 text-start ${value === v ? 'bg-accent text-black' : 'hover:bg-white/10'}`}>{icon}{text}</button>
        ))}
      </div>
    </div>
  )
}

/** One way of reading: its name, and below it what is read that way. */
const Way = ({ name, what }: { name: string; what: string }) => <span className="min-w-0 leading-tight">{name}<span className="block text-xs font-normal opacity-70">{what}</span></span>

/** How far inside a page the strip was left: the percentage says it, between this page and the next. */
function insideOf(item: ItemDetail, page: number) {
  const p = item.card.progress
  if (!p || p.finished || p.page !== page || !item.card.pageCount) return 0
  const inside = p.percent * item.card.pageCount - page
  return inside > 0 && inside < 0.995 ? inside : 0
}

/**
 * One long strip for manhwa and webtoons: the pictures follow each other without a gap, and load as they come near the screen.
 * The place is the picture in the middle of the screen, and how far into it: one picture can be ten screens tall.
 */
function Strip({ zoom, count, url, width, start, inside, jump, onPlace, onTap, over, next, back, name }: {
  zoom: Zoom; count: number; url: (n: number) => string; width: number; start: number; inside: number; jump: { page: number } | null
  onPlace: (page: number, inside: number, end: boolean) => void; onTap: (e: React.MouseEvent) => void; over: (n: number) => React.ReactNode; next?: () => void; back: () => void; name: string
}) {
  const { box, stage } = zoom
  const z = () => zoom.look.z
  // Where to go once the picture is there: before that, its height is not known.
  const goal = useRef<{ page: number; inside: number } | null>({ page: start, inside })
  const hold = useRef(true)
  const pages = () => box.current ? [...box.current.querySelectorAll<HTMLImageElement>('[data-page]')] : []

  const settle = useCallback(() => {
    const root = box.current, g = goal.current
    if (!root || !g) return
    const el = root.querySelector<HTMLImageElement>(`[data-page="${g.page}"]`)
    if (!el) return
    root.scrollTop = Math.max(0, z() * (el.offsetTop + (g.inside > 0 ? el.offsetHeight * g.inside : 0)) - (g.inside > 0 ? root.clientHeight / 2 : 0))
    if (el.complete && el.naturalHeight > 0) requestAnimationFrame(() => { goal.current = null; hold.current = false })
  }, [])
  useEffect(() => { box.current?.focus({ preventScroll: true }); settle() }, [settle])
  useEffect(() => { if (jump) { goal.current = { page: jump.page, inside: 0 }; settle() } }, [jump, settle])

  const waiting = useRef(false)
  const look = () => {
    if (waiting.current) return
    waiting.current = true
    requestAnimationFrame(() => {
      waiting.current = false
      const root = box.current
      if (!root || goal.current || hold.current) return
      const middle = (root.scrollTop + root.clientHeight / 2) / z()
      const list = pages()
      // The first picture that ends below the middle of the screen.
      let a = 0, b = list.length - 1
      while (a < b) { const m = (a + b) >> 1; if (list[m].offsetTop + list[m].offsetHeight > middle) b = m; else a = m + 1 }
      const el = list[a]
      if (!el) return
      const last = list[list.length - 1]
      const end = last.complete && last.naturalHeight > 0 && (root.scrollTop + root.clientHeight) / z() >= last.offsetTop + last.offsetHeight - 8
      onPlace(a, Math.min(0.99, Math.max(0, (middle - el.offsetTop) / Math.max(1, el.offsetHeight))), end)
    })
  }
  useEffect(() => {
    const onKey = (e: KeyboardEvent) => {
      if (typingOrDialog(e) || !box.current) return
      const h = box.current.clientHeight
      const by = e.key === 'ArrowDown' || e.key === 'ArrowRight' ? h * 0.35 : e.key === 'ArrowUp' || e.key === 'ArrowLeft' ? -h * 0.35 : e.key === 'PageDown' || (e.key === ' ' && !e.shiftKey) ? h * 0.9 : e.key === 'PageUp' || e.key === ' ' ? -h * 0.9 : 0
      if (!by) return
      e.preventDefault(); goal.current = null; hold.current = false
      box.current.scrollBy({ top: by, behavior: 'smooth' })
    }
    window.addEventListener('keydown', onKey)
    return () => window.removeEventListener('keydown', onKey)
  }, [])
  const free = () => { goal.current = null; hold.current = false }

  return (
    <div ref={box} tabIndex={-1} className="reader-box absolute inset-0 overflow-auto outline-none" onClick={onTap} onScroll={look} onWheel={free} onTouchMove={free} onPointerDown={free}>
      <div ref={stage} className="relative origin-top-left">
      <div className="mx-auto" style={{ maxWidth: `${9 * width}px` }}>
        {Array.from({ length: count }, (_, n) => (
          <img key={n} data-page={n} src={url(n)} loading={n === start ? 'eager' : 'lazy'} fetchPriority={n === start ? 'high' : 'auto'} alt="" className="strip-wait block min-h-[70vh] w-full" draggable={false}
            onLoad={e => { e.currentTarget.style.minHeight = '0'; e.currentTarget.classList.remove('strip-wait'); if (goal.current) settle(); else look() }}
            onError={e => { const im = e.currentTarget, n = Number(im.dataset.again ?? 0); if (n < 3) window.setTimeout(() => { im.dataset.again = String(n + 1); im.src = `${im.src.replace(/&again=\d+$/, '')}&again=${n + 1}` }, 800 * (n + 1)) }} />
        ))}
        {Array.from({ length: count }, (_, n) => over(n))}
        <div className="flex flex-col items-center gap-4 px-6 py-16 text-center" onClick={e => e.stopPropagation()}>
          <p className="text-white/70">{t('Fin de « {name} »', { name })}</p>
          {next ? <button className="btn btn-primary" onClick={next}>{t('Continuer avec la suite')}<ArrowRight size={17} className="rtl:rotate-180" /></button> : <button className="btn btn-ghost" onClick={back}>{t('Retour')}</button>}
        </div>
      </div>
      </div>
    </div>
  )
}

/** How close the page is: closer, farther, and how to do it without the buttons. */
function ZoomChoice({ zoom: { level, look } }: { zoom: Zoom }) {
  return (
    <div>
      <div className="label">{t('Zoom')}</div>
      <div className="flex items-center gap-2">
        <button className="btn btn-ghost btn-icon h-8 w-8" disabled={level <= 1} onClick={() => look.by(0.8)} aria-label={t('Voir de plus loin')}><Minus size={15} /></button>
        <button className="flex-1 text-center tabular-nums" onClick={look.reset} title={t('Revenir à la page entière')}>{Math.round(level * 100)} %</button>
        <button className="btn btn-ghost btn-icon h-8 w-8" onClick={() => look.by(1.25)} aria-label={t('Voir de plus près')}><Plus size={15} /></button>
      </div>
      <p className="mt-2 px-1 text-xs leading-relaxed text-dim">{t('Avec deux doigts, ou Ctrl et la molette. Glissez ensuite la page dans tous les sens.')}</p>
    </div>
  )
}

/** While the page is seen closely: how much, and the way back. */
export function ZoomPill({ zoom: { level, look } }: { zoom: Zoom }) {
  if (level <= 1) return null
  return (
    <button className="absolute bottom-16 left-1/2 z-30 flex -translate-x-1/2 items-center gap-1.5 rounded-full border border-white/15 bg-black/70 px-3 py-1.5 text-xs font-semibold tabular-nums text-white shadow-lg backdrop-blur"
      onClick={look.reset} title={t('Revenir à la page entière')}>{Math.round(level * 100)} %<X size={14} /></button>
  )
}

/** Page-turn sound on or off, shared by every reader and saved with the account. */
export function SoundToggle() {
  const [on, setOn] = useState(pageSoundOn)
  return (
    <label className="flex cursor-pointer items-center gap-2 px-1">
      <input type="checkbox" className="accent-[var(--accent)]" checked={on}
        onChange={e => { setOn(e.target.checked); savePref('ath.reader.sound', e.target.checked ? 'on' : 'off'); if (e.target.checked) playPageTurn() }} />
      {t('Son de page qui tourne')}
    </label>
  )
}
