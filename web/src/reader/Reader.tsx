import { useQuery, useQueryClient } from '@tanstack/react-query'
import { useNavigate, useParams, useRouter } from '@tanstack/react-router'
import { ArrowDown, ArrowLeft, ArrowRight, BookOpen, ChevronLeft, ChevronRight, ImagePlus, Maximize, Minus, MonitorSmartphone, Plus, RectangleVertical, Settings2, X } from 'lucide-react'
import { lazy, Suspense, useCallback, useEffect, useLayoutEffect, useMemo, useRef, useState } from 'react'
import { itemLabel, pageUrl, type ItemDetail } from '../api'
import { useMe } from '../auth'
import { PageAsPicture } from '../components/BookPictures'
import { Modal, Toast } from '../components/Modal'
import { freshItem, useProgressSaver } from '../progress'
import { savePref } from '../userPrefs'
import { isRtl, t } from '../i18n'
import { pageSoundOn, playPageTurn } from './pageSound'
import { holdThemeSong } from '../themeSong'
import { setReader } from '../ext'
import { Owl } from '../components/Logo'
import { offlineState } from '../offline'
import { ListenButton, ReadAlong, type ReaderPort } from './ReadAlong'
import { PaperPanel, useLook } from './PaperPanel'
import { inkTables } from './papers'
import { useZoom, type Zoom } from './zoom'

const EpubReader = lazy(() => import('./EpubReader'))

/** From right to left (manga), from left to right (comics), or one long strip downwards (manhwa, webtoons). */
type Reading = 'rtl' | 'ltr' | 'vertical'
type Fit = 'height' | 'width' | 'original'
/** Single page, two pages side by side, or two pages only when the screen is landscape. */
type Spread = 'single' | 'double' | 'auto'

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

export function ReaderPage() {
  const { id } = useParams({ strict: false }) as { id: string }
  const itemId = Number(id)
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
  const saver = useProgressSaver(item.card.id, item.card.seriesId)
  const back = useLeaveReader(item.card.seriesId)

  const kindKey = `ath.reader.${typeOf(item)}`
  const [choice, setChoice] = useState(() => chosen(item))
  // Pages several times taller than wide are pieces of a strip, whatever the series is said to be.
  const [strip, setStrip] = useState(false)
  const auto: Reading = strip ? 'vertical' : item.reading ?? (item.kind === 'manga' ? 'rtl' : 'ltr')
  const reading = choice?.way ?? auto
  const mode = reading === 'vertical' ? 'strip' : 'paged'
  const dir = reading === 'rtl' ? 'rtl' : 'ltr'
  const zoom = useZoom(mode)
  const [fit, setFit] = useState<Fit>('height')
  const [stripWidth, setStripWidth] = useState(() => Math.min(100, Math.max(30, Number(pref<string>('ath.reader.strip.width', '100')) || 100)))
  const [spreadMode, setSpreadMode] = useState<Spread>('single')
  const [coverAlone, setCoverAlone] = useState(true)
  const [wide, setWide] = useState<Set<number>>(() => new Set())
  const [landscape, setLandscape] = useState(() => window.innerWidth > window.innerHeight)
  const [page, setPage] = useState(() => firstPage(item))
  const [jump, setJump] = useState<{ page: number } | null>(null)
  const [ui, setUi] = useState(true)
  const [settings, setSettings] = useState(false)
  // A book of text in a PDF can be read on another paper too.
  const paper = useLook('ath.reader.pdf', 'none'), tint = item.card.format === 'pdf' && !paper.plain ? paper.page : null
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
      if (!double || (coverAlone && i === 0) || wide.has(i) || wide.has(i + 1) || i === count - 1) { list.push([i]); i += 1 }
      else { list.push([i, i + 1]); i += 2 }
    }
    return list
  }, [count, double, coverAlone, wide])
  const spreadIndex = Math.max(0, spreads.findIndex(sp => sp.includes(page)))
  const shown = spreads[spreadIndex] ?? [page]
  const lastShown = shown[shown.length - 1]
  // The next page keeps the zoom, and starts at its first corner.
  useLayoutEffect(() => { if (mode === 'paged') zoom.look.turned(dir) }, [shown[0], mode, dir, fit, double, zoom.look])
  const width = useMemo(() => pageWidth(fit, double, mode === 'strip' ? 9 * stripWidth : null), [fit, double, mode, stripWidth])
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
  const [here, setHere] = useState<string[]>([])
  const there = shown.every(n => here.includes(url(n)))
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

  const go = useCallback((delta: number) => {
    const next = spreadIndex + delta
    if (next >= spreads.length) {
      if (item.nextId) void navigate({ to: '/read/$id', params: { id: String(item.nextId) }, replace: true })
      return
    }
    const target = spreads[Math.max(0, next)][0]
    if (target !== spreads[spreadIndex]?.[0]) playPageTurn((delta > 0) === (dir === 'ltr') ? -1 : 1)
    setPage(target)
  }, [spreadIndex, spreads, item, navigate, dir])

  /** Slider, "go to the audio": the long strip has to scroll there too. */
  const jumpTo = useCallback((n: number) => { setPage(n); setJump({ page: n }) }, [])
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

  const tap = (e: React.MouseEvent) => {
    const x = e.clientX / window.innerWidth
    if (x > 0.3 && x < 0.7) { setUi(v => !v); return }
    const forward = (x >= 0.7) === (dir === 'ltr')
    go(forward ? 1 : -1)
  }

  const change = <T extends string>(key: string, set: (v: T) => void) => (v: T) => { set(v); setPref(`${kindKey}.${key}`, v) }

  return (
    <>
    <div dir="ltr" className={`fixed inset-x-0 top-0 z-50 select-none bg-black text-white ${tint ? 'tinted' : ''}`} style={{ bottom: 'var(--reader-audio, 0px)', ...(tint && { background: tint.bg, color: tint.fg, '--page-bg': tint.bg }) } as React.CSSProperties}>
      {tint && <svg aria-hidden className="absolute h-0 w-0"><filter id="ath-ink" colorInterpolationFilters="sRGB"><feColorMatrix type="matrix" values=".2126 .7152 .0722 0 0 .2126 .7152 .0722 0 0 .2126 .7152 .0722 0 0 0 0 0 1 0" />
        <feComponentTransfer><feFuncR type="table" tableValues={inkTables(tint)[0]} /><feFuncG type="table" tableValues={inkTables(tint)[1]} /><feFuncB type="table" tableValues={inkTables(tint)[2]} /></feComponentTransfer></filter></svg>}
      {mode === 'paged' ? (
        <div ref={zoom.box} className="reader-box absolute inset-0 overflow-auto" onClick={tap}>
          {/* It grows with a page larger than the window: a page centred in the window itself would lose its top and its left side. */}
          <div ref={zoom.stage} className={`relative flex origin-top-left items-center justify-center ${fit === 'height' ? 'h-full w-full' : fit === 'width' ? 'min-h-full w-full' : 'min-h-full w-max min-w-full'} ${dir === 'rtl' ? 'flex-row-reverse' : ''}`}>
            {shown.map(n => (
              <Page key={url(n)} src={url(n)} alt={t('Page {n}', { n: n + 1 })}
                onLoad={im => { zoom.look.arrived(); measured(n, im.naturalWidth, im.naturalHeight); setHere(h => [...h.slice(-7), url(n)]); if (im.naturalWidth > im.naturalHeight * 1.1 && !wide.has(n)) setWide(w => new Set(w).add(n)) }}
                className={fit === 'height' ? `max-h-full object-contain ${shown.length > 1 ? 'max-w-[50%]' : 'max-w-full'}`
                  : fit === 'width' ? (shown.length > 1 ? 'w-1/2' : 'w-full') : 'max-w-none shrink-0'} />
            ))}
          </div>
        </div>
      ) : (
        <Strip zoom={zoom} count={count} url={url} width={stripWidth} start={page} inside={insideOf(item, page)} jump={jump} onPlace={scrolled} onTap={() => setUi(v => !v)}
          next={item.nextId ? () => void navigate({ to: '/read/$id', params: { id: String(item.nextId) }, replace: true }) : undefined} back={back} name={itemLabel(item.card, { series: item.seriesName, kind: item.kind, alone: item.alone })} />
      )}

      <div className={`reader-bar absolute inset-x-0 top-0 flex items-center gap-3 bg-gradient-to-b from-black/85 to-transparent px-4 pb-8 pt-3 pointer-events-none transition-opacity ${ui ? 'opacity-100 [&>button]:pointer-events-auto' : 'opacity-0'}`}>
        <button className="btn btn-icon hover:bg-white/10" onClick={back} title={t('Retour')}><ArrowLeft /></button>
        <div className="min-w-0 flex-1">
          <div className="truncate text-sm font-semibold">{item.seriesName}</div>
          <div className="truncate text-xs opacity-70">{itemLabel(item.card, { series: item.seriesName, kind: item.kind, alone: item.alone, here: true })}</div>
        </div>
        <ListenButton item={item} port={port} className="btn btn-icon hover:bg-white/10" />
        <button className="btn btn-icon hover:bg-white/10" onClick={() => document.fullscreenElement ? void document.exitFullscreen() : void document.documentElement.requestFullscreen()} title={t('Plein écran')}><Maximize size={20} /></button>
        <button className="btn btn-icon hover:bg-white/10" onClick={() => setSettings(v => !v)} title={t('Réglages')}><Settings2 size={20} /></button>
      </div>

      <ZoomPill zoom={zoom} />
      {settings && ui && (
        <div dir={isRtl() ? 'rtl' : 'ltr'} className="glass absolute right-4 top-16 max-h-[80vh] w-72 space-y-4 overflow-y-auto rounded-xl border border-white/10 p-4 text-sm text-fg shadow-2xl">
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
              <Choice label={t('Double page')} value={spreadMode} onChange={change<Spread>('spread', setSpreadMode)}
                options={[['single', t('Page simple'), <RectangleVertical size={15} />], ['double', t('Double page'), <BookOpen size={15} />], ['auto', t('Auto (double en paysage)'), <MonitorSmartphone size={15} />]]} />
              {spreadMode !== 'single' && (
                <label className="flex cursor-pointer items-center gap-2 px-1">
                  <input type="checkbox" className="accent-[var(--accent)]" checked={coverAlone}
                    onChange={e => { setCoverAlone(e.target.checked); setPref(`${kindKey}.coverAlone`, String(e.target.checked)) }} />
                  {t('Couverture seule')}
                </label>
              )}
            </>
          )}
          {mode === 'paged' && <Choice label={t('Ajuster')} value={fit} onChange={change<Fit>('fit', setFit)} options={[['height', t('Hauteur')], ['width', t('Largeur')], ['original', t('Original')]]} />}
          <ZoomChoice zoom={zoom} />
          {item.card.format === 'pdf' && <PaperPanel look={paper} printed />}
          {mode === 'paged' && <SoundToggle />}
          {me.isAdmin && (mode === 'paged' ? shown : [page]).map((n, _, all) => (
            <button key={n} className="flex w-full items-center gap-2 rounded-lg px-3 py-2 text-start hover:bg-white/10" onClick={() => { setSettings(false); setTaken(n) }}><ImagePlus size={16} className="shrink-0" />{all.length > 1 ? t('Prendre la page {n} comme image', { n: n + 1 }) : t('Prendre cette page comme image')}</button>
          ))}
        </div>
      )}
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
        <span className="w-16 text-center text-xs tabular-nums">{shown.length > 1 ? `${shown[0] + 1}-${lastShown + 1}` : page + 1} / {count}</span>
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

/** A page of the book: something turns while it comes, and it can be asked for again when it does not. */
function Page({ src, alt, className, onLoad }: { src: string; alt: string; className: string; onLoad: (im: HTMLImageElement) => void }) {
  const [state, setState] = useState<'coming' | 'here' | 'lost'>('coming')
  const [tries, setTries] = useState(0)
  // A connection that drops for a moment: two more goes before asking the reader.
  useEffect(() => { if (state !== 'lost' || tries > 1) return; const h = window.setTimeout(() => { setTries(n => n + 1); setState('coming') }, 700 * (tries + 1)); return () => window.clearTimeout(h) }, [state, tries])
  return (
    <>
      {(state !== 'lost' || tries < 2) && <img src={tries ? `${src}&again=${tries}` : src} alt={alt} draggable={false} fetchPriority="high" className={className}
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
function Strip({ zoom, count, url, width, start, inside, jump, onPlace, onTap, next, back, name }: {
  zoom: Zoom; count: number; url: (n: number) => string; width: number; start: number; inside: number; jump: { page: number } | null
  onPlace: (page: number, inside: number, end: boolean) => void; onTap: () => void; next?: () => void; back: () => void; name: string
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
