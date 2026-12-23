import { useQuery } from '@tanstack/react-query'
import { useNavigate, useParams, useRouter } from '@tanstack/react-router'
import { ArrowLeft, ArrowLeftRight, BookOpen, ChevronLeft, ChevronRight, Columns2, Maximize, MonitorSmartphone, RectangleVertical, Rows3, Settings2 } from 'lucide-react'
import { lazy, Suspense, useCallback, useEffect, useMemo, useRef, useState } from 'react'
import { itemLabel, pageUrl, type ItemDetail } from '../api'
import { freshItem, useProgressSaver } from '../progress'
import { savePref } from '../userPrefs'
import { isRtl, t } from '../i18n'
import { pageSoundOn, playPageTurn } from './pageSound'
import { setReader } from '../ext'
import { Owl } from '../components/Logo'
import { offlineState } from '../offline'
import { ListenButton, ReadAlong, type ReaderPort } from './ReadAlong'

const EpubReader = lazy(() => import('./EpubReader'))

type Mode = 'paged' | 'webtoon'
type Fit = 'height' | 'width' | 'original'
type Dir = 'ltr' | 'rtl'
/** Single page, two pages side by side, or two pages only when the screen is landscape. */
type Spread = 'single' | 'double' | 'auto'

const pref = <T extends string>(k: string, d: T): T => { try { return (localStorage.getItem(k) as T) ?? d } catch { return d } }
const setPref = (k: string, v: string) => savePref(k, v)

/** Page width to ask for: what the screen shows, rounded up, or the original on big screens. */
function pageWidth(fit: Fit, double: boolean) {
  const dpr = Math.min(window.devicePixelRatio || 1, 2)
  const need = fit === 'height' ? window.innerHeight * 0.72 * dpr : (window.innerWidth / (double ? 2 : 1)) * dpr
  if (fit === 'original' || need > 1800) return undefined
  return Math.max(600, Math.ceil(need / 200) * 200)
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

  const kindKey = `ath.reader.${item.kind}`
  const [mode, setMode] = useState<Mode>('paged')
  const [fit, setFit] = useState<Fit>('height')
  const [dir, setDir] = useState<Dir>('ltr')
  const [spreadMode, setSpreadMode] = useState<Spread>('single')
  const [coverAlone, setCoverAlone] = useState(true)
  const [wide, setWide] = useState<Set<number>>(() => new Set())
  const [landscape, setLandscape] = useState(() => window.innerWidth > window.innerHeight)
  const [page, setPage] = useState(() => firstPage(item))
  const [jump, setJump] = useState<{ page: number } | null>(null)
  const [ui, setUi] = useState(true)
  const [settings, setSettings] = useState(false)
  const opened = useRef<number | null>(null)

  // Defaults per library kind: manga right-to-left, webtoon stays a manual choice.
  useEffect(() => {
    if (!item) return
    setMode(pref(`${kindKey}.mode`, 'paged'))
    setFit(pref(`${kindKey}.fit`, 'height'))
    setDir(pref(`${kindKey}.dir`, item.kind === 'manga' ? 'rtl' : 'ltr'))
    setSpreadMode(pref(`${kindKey}.spread`, 'single'))
    setCoverAlone(pref<string>(`${kindKey}.coverAlone`, 'true') !== 'false')
  }, [item, kindKey])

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
  const width = useMemo(() => pageWidth(fit, double), [fit, double])
  const url = useCallback((n: number) => (item ? pageUrl(item.card.id, n, item.version, width) : ''), [item, width])

  // Save the place. A finished book opened again stays finished until a page is turned.
  useEffect(() => {
    if (count === 0) return
    if (opened.current == null) { opened.current = page; if (item.card.progress?.finished) return }
    else if (item.card.progress?.finished && page === opened.current) return
    saver.save({ page: lastShown, percent: (lastShown + 1) / count, finished: lastShown >= count - 1 ? true : undefined })
  }, [lastShown, page, item, count, saver])

  // Preload the next pages so turning is instant.
  useEffect(() => {
    if (!item || mode !== 'paged') return
    for (let n = lastShown + 1; n <= Math.min(count - 1, lastShown + 4); n++) { const im = new Image(); im.src = url(n) }
  }, [lastShown, item, count, mode, url])

  const go = useCallback((delta: number) => {
    const next = spreadIndex + delta
    if (next >= spreads.length) {
      if (item.nextId) void navigate({ to: '/read/$id', params: { id: String(item.nextId) }, replace: true })
      return
    }
    const target = spreads[Math.max(0, next)][0]
    if (target !== spreads[spreadIndex]?.[0]) playPageTurn()
    setPage(target)
  }, [spreadIndex, spreads, item, navigate])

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
    <div dir="ltr" className="fixed inset-x-0 top-0 z-50 select-none bg-black text-white" style={{ bottom: 'var(--reader-audio, 0px)' }}>
      {mode === 'paged' ? (
        <div className={`absolute inset-0 flex items-center justify-center overflow-auto ${dir === 'rtl' ? 'flex-row-reverse' : ''}`} onClick={tap}>
          {shown.map(n => (
            <img key={n} src={url(n)} alt={t('Page {n}', { n: n + 1 })} draggable={false}
              onLoad={e => { const im = e.currentTarget; if (im.naturalWidth > im.naturalHeight * 1.1 && !wide.has(n)) setWide(w => new Set(w).add(n)) }}
              className={fit === 'height' ? `max-h-full object-contain ${shown.length > 1 ? 'max-w-[50%]' : 'max-w-full'}`
                : fit === 'width' ? (shown.length > 1 ? 'w-1/2' : 'w-full') : 'max-w-none'} />
          ))}
        </div>
      ) : (
        <Webtoon count={count} url={url} start={page} jump={jump} onPage={setPage} onTap={() => setUi(v => !v)} />
      )}

      <div className={`absolute inset-x-0 top-0 flex items-center gap-3 bg-gradient-to-b from-black/85 to-transparent px-4 pb-8 pt-3 transition-opacity ${ui ? 'opacity-100' : 'pointer-events-none opacity-0'}`}>
        <button className="btn btn-icon hover:bg-white/10" onClick={back} title={t('Retour')}><ArrowLeft /></button>
        <div className="min-w-0 flex-1">
          <div className="truncate text-sm font-semibold">{item.seriesName}</div>
          <div className="truncate text-xs text-white/70">{itemLabel(item.card)}</div>
        </div>
        <ListenButton item={item} port={port} className="btn btn-icon hover:bg-white/10" />
        <button className="btn btn-icon hover:bg-white/10" onClick={() => document.fullscreenElement ? void document.exitFullscreen() : void document.documentElement.requestFullscreen()} title={t('Plein écran')}><Maximize size={20} /></button>
        <button className="btn btn-icon hover:bg-white/10" onClick={() => setSettings(v => !v)} title={t('Réglages')}><Settings2 size={20} /></button>
      </div>

      {settings && ui && (
        <div dir={isRtl() ? 'rtl' : 'ltr'} className="glass absolute right-4 top-16 max-h-[80vh] w-72 space-y-4 overflow-y-auto rounded-xl border border-white/10 p-4 text-sm shadow-2xl">
          <Choice label={t('Mode')} value={mode} onChange={change<Mode>('mode', setMode)} options={[['paged', t('Pages'), <Columns2 size={15} />], ['webtoon', t('Défilement'), <Rows3 size={15} />]]} />
          <Choice label={t('Sens de lecture')} value={dir} onChange={change<Dir>('dir', setDir)} options={[['ltr', t('Gauche → droite'), <ArrowLeftRight size={15} />], ['rtl', t('Droite → gauche (manga)'), <ArrowLeftRight size={15} />]]} />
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
          <Choice label={t('Ajuster')} value={fit} onChange={change<Fit>('fit', setFit)} options={[['height', t('Hauteur')], ['width', t('Largeur')], ['original', t('Original')]]} />
          <SoundToggle />
        </div>
      )}

      <div className={`absolute inset-x-0 bottom-0 flex items-center gap-3 bg-gradient-to-t from-black/85 to-transparent px-4 pb-4 pt-10 transition-opacity ${ui ? 'opacity-100' : 'pointer-events-none opacity-0'}`}>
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
    <ReadAlong item={item} port={port} ready bg="#0b0b0c" fg="#f2f2f2" />
    </>
  )
}

function Choice<T extends string>({ label, value, onChange, options }: { label: string; value: T; onChange: (v: T) => void; options: [T, string, React.ReactNode?][] }) {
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

/** Vertical strip for webtoons and long reads; pages load as they come near the screen. */
function Webtoon({ count, url, start, jump, onPage, onTap }: { count: number; url: (n: number) => string; start: number; jump: { page: number } | null; onPage: (n: number) => void; onTap: () => void }) {
  const box = useRef<HTMLDivElement>(null)
  useEffect(() => {
    const el = box.current?.querySelector(`[data-page="${start}"]`)
    el?.scrollIntoView()
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [])
  useEffect(() => { if (jump) box.current?.querySelector(`[data-page="${jump.page}"]`)?.scrollIntoView() }, [jump])
  useEffect(() => {
    const root = box.current
    if (!root) return
    const io = new IntersectionObserver(entries => {
      for (const e of entries) if (e.isIntersecting) onPage(Number((e.target as HTMLElement).dataset.page))
    }, { root, threshold: 0.5 })
    root.querySelectorAll('[data-page]').forEach(n => io.observe(n))
    return () => io.disconnect()
  }, [count, onPage])
  return (
    <div ref={box} className="absolute inset-0 overflow-y-auto" onClick={onTap}>
      <div className="mx-auto max-w-[900px]">
        {Array.from({ length: count }, (_, n) => (
          <img key={n} data-page={n} src={url(n)} loading="lazy" alt="" className="block min-h-[40vh] w-full" />
        ))}
      </div>
    </div>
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
