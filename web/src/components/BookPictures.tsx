import { useQuery } from '@tanstack/react-query'
import { ArrowLeft, Check, Crop, Maximize2 } from 'lucide-react'
import { useEffect, useRef, useState, type KeyboardEvent, type PointerEvent } from 'react'
import { api, ApiError, img, isSquare, itemLabel, pageUrl, type ItemCard, type LibraryKind } from '../api'
import { t, tn } from '../i18n'
import { Img } from './Img'
import { Spinner } from './Modal'

export type ArtKind = 'cover' | 'backdrop' | 'banner' | 'poster'
/** Width over height of each kind of picture. */
export const shapeOf = (k: ArtKind, square: boolean) => (k === 'cover' ? (square ? 1 : 2 / 3) : k === 'backdrop' ? 16 / 9 : k === 'banner' ? 16 / 5 : 2 / 3)

interface Inside { pages: number; version: string; files: { path: string; width: number; height: number }[]; cover: string | null; coverAspect: number }
/** What was picked: a page, a picture inside an EPUB, or the cover of the book when it is neither. */
export interface Picked { page?: number; path?: string; src: string; name: string }

const epubUrl = (id: number, version: string, path: string) => `api/items/${id}/epub/${version}/${path.split('/').map(encodeURIComponent).join('/')}`

/** A cover, a backdrop, a banner or a poster taken from the books themselves: which book, which page, which part of it. */
export function FromBooks({ books, kind, art, busy, onUse }: { books: ItemCard[]; kind: LibraryKind; art: ArtKind; busy: boolean; onUse: (itemId: number, pick: Picked, crop: number[] | null) => void }) {
  const [book, setBook] = useState<ItemCard | null>(books.length === 1 ? books[0] : null)
  const [pick, setPick] = useState<Picked | null>(null)
  const back = pick ? () => setPick(null) : book && books.length > 1 ? () => setBook(null) : null
  const square = isSquare(kind)
  return (
    <div>
      {(back || book) && (
        <div className="mb-4 flex items-center gap-3">
          {back && <button className="btn btn-ghost btn-icon h-9 w-9 shrink-0" onClick={back} aria-label={t('Retour')} title={t('Retour')}><ArrowLeft size={17} className="flip" /></button>}
          <p className="min-w-0 truncate text-sm font-semibold">{[book && books.length > 1 ? itemLabel(book) : null, pick?.name].filter(Boolean).join(', ') || t('Choisissez une image')}</p>
        </div>
      )}
      {!book ? (
        <>
          <p className="mb-4 text-sm text-dim">{t('Choisissez un livre, puis sa couverture ou une de ses pages.')}</p>
          <div className="grid grid-cols-3 items-start gap-x-3 gap-y-4 sm:grid-cols-5 lg:grid-cols-6">
            {books.map(b => (
              <button key={b.id} className="card text-start" onClick={() => setBook(b)}>
                <div className="card-img" style={{ aspectRatio: square ? '1 / 1' : '2 / 3' }}><Img k={b.cover} hash={b.blurhash} width={200} title={itemLabel(b)} className="h-full w-full" /></div>
                <span className="mt-1.5 line-clamp-2 text-xs text-dim">{itemLabel(b)}</span>
              </button>
            ))}
          </div>
        </>
      ) : !pick ? <Pages book={book} square={square} onPick={setPick} />
        : <Cut key={pick.src} src={pick.src} shape={shapeOf(art, square)} cover={art === 'cover'} busy={busy} onUse={crop => onUse(book.id, pick, crop)} />}
    </div>
  )
}

function Pages({ book, square, onPick }: { book: ItemCard; square: boolean; onPick: (p: Picked) => void }) {
  const { data, isLoading } = useQuery({ queryKey: ['item', book.id, 'pictures'], queryFn: () => api.get<Inside>(`api/admin/items/${book.id}/pictures`) })
  const [many, setMany] = useState(48)
  if (isLoading || !data) return <Spinner />
  const count = data.pages || data.files.length
  const tile = (key: string, thumb: string, name: string, pick: Picked) => (
    <button key={key} className="card text-start" onClick={() => onPick(pick)}>
      <div className="card-img" style={{ aspectRatio: square ? '1 / 1' : '2 / 3' }}><img src={thumb} alt="" loading="lazy" decoding="async" className="h-full w-full object-contain" /></div>
      <span className="mt-1.5 block truncate text-xs text-dim">{name}</span>
    </button>
  )
  if (!data.cover && count === 0) return <p className="py-10 text-center text-dim">{t('Ce livre ne contient pas d\'image.')}</p>
  return (
    <>
      <div className="grid grid-cols-3 items-start gap-x-3 gap-y-4 sm:grid-cols-5 lg:grid-cols-7">
        {data.cover && tile('cover', img(data.cover, 200)!, t('Sa couverture'), { src: img(data.cover, 800)!, name: t('Sa couverture') })}
        {data.pages > 0 && Array.from({ length: Math.min(many, data.pages) }, (_, n) => tile(`p${n}`, pageUrl(book.id, n, data.version, 200), t('Page {n}', { n: n + 1 }), { page: n, src: pageUrl(book.id, n, data.version, 1200), name: t('Page {n}', { n: n + 1 }) }))}
        {data.files.slice(0, many).map((f, n) => tile(f.path, epubUrl(book.id, data.version, f.path), `${f.width} × ${f.height}`, { path: f.path, src: epubUrl(book.id, data.version, f.path), name: t('Image {n}', { n: n + 1 }) }))}
      </div>
      {count > many && <div className="mt-6 text-center"><button className="btn btn-ghost" onClick={() => setMany(n => n + 96)}>{t('En voir plus')} ({tn('{n} page', '{n} pages', count - many)})</button></div>}
    </>
  )
}

/** The picture, whole or in part. The frame has the shape of what it is for; it is moved with the pointer or the arrows. */
export function Cut({ src, shape, cover, busy, onUse }: { src: string; shape: number; cover: boolean; busy: boolean; onUse: (crop: number[] | null) => void }) {
  const box = useRef<HTMLDivElement>(null)
  const [size, setSize] = useState<{ w: number; h: number } | null>(null)
  const [cut, setCut] = useState(!cover)
  const [frame, setFrame] = useState({ x: 0, y: 0, w: 1 })
  const from = useRef<{ px: number; py: number; x: number; y: number } | null>(null)
  // The frame as parts of the picture: its height follows from its width and the shape.
  const ratio = size ? size.w / size.h / shape : 1
  const most = Math.min(1, 1 / ratio)
  const high = (w: number) => w * ratio
  const place = (x: number, y: number, w: number) => { const width = Math.min(most, Math.max(.15 * most, w)); setFrame({ w: width, x: Math.min(1 - width, Math.max(0, x)), y: Math.min(1 - high(width), Math.max(0, y)) }) }
  useEffect(() => {
    if (!size) return
    const w = Math.min(1, 1 / (size.w / size.h / shape))
    // A jacket unfolded: its front is on the right.
    setFrame({ w, x: cover && size.w > size.h ? 1 - w : (1 - w) / 2, y: (1 - w * (size.w / size.h / shape)) / 2 })
    if (cover && size.w > size.h * 1.15) setCut(true)
  }, [size, shape, cover])
  const down = (e: PointerEvent<HTMLDivElement>) => { e.currentTarget.setPointerCapture(e.pointerId); from.current = { px: e.clientX, py: e.clientY, x: frame.x, y: frame.y } }
  const move = (e: PointerEvent<HTMLDivElement>) => { const f = from.current, b = box.current; if (f && b) place(f.x + (e.clientX - f.px) / b.clientWidth, f.y + (e.clientY - f.py) / b.clientHeight, frame.w) }
  const key = (e: KeyboardEvent) => {
    const d = { ArrowLeft: [-.02, 0], ArrowRight: [.02, 0], ArrowUp: [0, -.02], ArrowDown: [0, .02] }[e.key]
    if (d) { e.preventDefault(); e.stopPropagation(); place(frame.x + d[0], frame.y + d[1], frame.w) }
  }
  const tall = size != null && size.h > size.w * 2.2
  const zoom = Math.round((1 - (frame.w / most - .15) / .85) * 100)
  return (
    <div className="grid items-start gap-6 md:grid-cols-[minmax(0,1fr)_15rem]">
      <div className="grid place-items-center rounded-xl bg-well p-3" dir="ltr">
        <div ref={box} className="relative select-none overflow-hidden rounded" style={{ width: tall ? 'min(100%, 22rem)' : 'fit-content' }}>
          <img src={src} alt="" draggable={false} onLoad={e => setSize({ w: e.currentTarget.naturalWidth, h: e.currentTarget.naturalHeight })} className={tall ? 'block w-full' : 'block max-h-[58vh] max-w-full'} />
          {!size && <div className="grid h-52 w-52 place-items-center"><span className="h-6 w-6 animate-spin rounded-full border-2 border-accent border-t-transparent" /></div>}
          {size && cut && (
            <div role="slider" tabIndex={0} aria-label={t('Partie de l\'image à garder')} aria-valuenow={Math.round(frame.x * 100)} aria-valuetext={`${Math.round(frame.x * 100)} %, ${Math.round(frame.y * 100)} %`} onKeyDown={key} onPointerDown={down} onPointerMove={move} onPointerUp={() => { from.current = null }} onPointerCancel={() => { from.current = null }}
              className="cut-frame" style={{ left: `${frame.x * 100}%`, top: `${frame.y * 100}%`, width: `${frame.w * 100}%`, height: `${high(frame.w) * 100}%` }} />
          )}
        </div>
      </div>
      <div className="space-y-4">
        <div className="grid gap-2" role="radiogroup" aria-label={t('Partie de l\'image à garder')}>
          <button role="radio" aria-checked={!cut} className={`choice flex items-center gap-2.5 ${cut ? '' : 'choice-on'}`} onClick={() => setCut(false)}><Maximize2 size={16} className="shrink-0" />{t('Image entière')}</button>
          <button role="radio" aria-checked={cut} className={`choice flex items-center gap-2.5 ${cut ? 'choice-on' : ''}`} onClick={() => setCut(true)}><Crop size={16} className="shrink-0" />{t('Une partie')}</button>
        </div>
        {cut && (
          <label className="block">
            <span className="label">{t('Zoom')}</span>
            <input type="range" className="slider w-full" min={0} max={100} value={zoom} style={{ ['--fill' as string]: `${zoom}%` }}
              onChange={e => { const w = most * (.15 + .85 * (1 - Number(e.target.value) / 100)); place(frame.x + (frame.w - w) / 2, frame.y + (high(frame.w) - high(w)) / 2, w) }} />
            <span className="mt-1.5 block text-xs text-dim">{t('Déplacez le cadre sur l\'image.')}</span>
          </label>
        )}
        <button className="btn btn-primary w-full" disabled={busy || !size} onClick={() => onUse(cut ? [frame.x, frame.y, frame.w, high(frame.w)] : null)}><Check size={17} />{t('Utiliser')}</button>
      </div>
    </div>
  )
}

type Use = 'book' | 'series' | 'backdrop' | 'poster'

/** In the reader: the page on screen becomes the cover of the book, or a picture of its series. */
export function PageAsPicture({ itemId, seriesId, kind, single, src, page, onDone }: { itemId: number; seriesId: number; kind: LibraryKind; single: boolean; src: string; page: number; onDone: (text: string | null) => void }) {
  const [use, setUse] = useState<Use>('book')
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<string | null>(null)
  const art: ArtKind = use === 'backdrop' ? 'backdrop' : use === 'poster' ? 'poster' : 'cover'
  const save = async (crop: number[] | null) => {
    setBusy(true); setError(null)
    try { await api.post(use === 'book' ? `api/admin/items/${itemId}/images/book` : `api/admin/series/${seriesId}/images/book`, { itemId, page, kind: art, crop }); onDone(t('Image appliquée.')) }
    catch (e) { setError(e instanceof ApiError ? e.message : t('Erreur')); setBusy(false) }
  }
  const uses: [Use, string][] = [['book', t('Couverture du livre')], ...(single ? [] : [['series', t('Couverture de la série')] as [Use, string]]), ['backdrop', t('Fond de la page')], ['poster', t('Affiche')]]
  return (
    <>
      <div className="mb-5 flex flex-wrap gap-2">{uses.map(([u, name]) => <button key={u} className={`chip ${use === u ? 'chip-accent' : ''}`} aria-pressed={use === u} onClick={() => setUse(u)}>{name}</button>)}</div>
      {error && <p className="mb-3 text-sm text-red-400">{error}</p>}
      <Cut key={art} src={src} shape={shapeOf(art, isSquare(kind))} cover={art === 'cover'} busy={busy} onUse={c => void save(c)} />
    </>
  )
}
