import { useQuery, useQueryClient } from '@tanstack/react-query'
import { Check, Search } from 'lucide-react'
import { useDeferredValue, useEffect, useRef, useState } from 'react'
import { api, ApiError, isSquare, type LibraryKind } from '../api'
import { t, tn } from '../i18n'
import { sagaKey, titleParts, type Titled } from '../titles'
import { Img } from './Img'
import { Modal, Spinner } from './Modal'
import { SagaField } from './SagaField'
import { Title } from './Title'

type Book = Titled & { id: number; seriesId: number; series: string; alone: boolean; here: boolean; cover: string | null; blurhash: string | null }
interface Shelf { id: number; name: string; kind: LibraryKind; sagaPages: boolean; authors: string | null; total: number; books: Book[] }
interface Picked { book: Book; number: string }

const next = (list: Picked[]) => { const n = Number(list.at(-1)?.number); return list.length === 0 ? '1' : list.at(-1)!.number.trim() === '' || Number.isNaN(n) ? '' : String(Math.floor(n) + 1) }

/**
 * Makes a saga: tick its books in the order they are read, give it its name, and they are numbered. They may be in this folder, or each in a folder of
 * their own: then the saga gets a page where they stand together.
 */
export function SagaSorter({ id, onClose, onSaved }: { id: number; onClose: () => void; onSaved: (went: number, pages: number) => void }) {
  const qc = useQueryClient()
  const [text, setText] = useState('')
  const q = useDeferredValue(text.trim())
  const { data: s } = useQuery({ queryKey: ['admin', 'saga-books', id, q], queryFn: () => api.get<Shelf>(`api/admin/sagas/books?series=${id}&q=${encodeURIComponent(q)}`), placeholderData: p => p })
  /** In the order they are read: that is how they are numbered, wherever they are in the list. */
  const [picked, setPicked] = useState<Picked[]>([])
  const [saga, setSaga] = useState('')
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<string | null>(null)
  const begun = useRef(false)
  // Opened on a book of a saga, it begins with that saga as it is.
  useEffect(() => {
    if (!s || q !== '' || begun.current) return
    begun.current = true
    const here = s.books.filter(b => b.here), key = sagaKey(here[0]?.saga)
    if (key === '' || here.some(b => sagaKey(b.saga) !== key)) return
    const all = s.books.filter(b => sagaKey(b.saga) === key).sort((a, b) => (a.sagaNumber ?? 1e9) - (b.sagaNumber ?? 1e9))
    setSaga(here[0].saga!.trim()); setPicked(all.map(book => ({ book, number: book.sagaNumber != null ? String(book.sagaNumber) : '' })))
  }, [s, q])
  if (!s) return <Modal title={t('Saga ou trilogie')} onClose={onClose} wide><Spinner /></Modal>
  const name = saga.trim(), square = isSquare(s.kind), wide = s.kind === 'book' || s.kind === 'audiobook'
  const at = (b: Book) => picked.findIndex(p => p.book.id === b.id)
  // A book that is alone in its folder is one among those of its author.
  const folder = s.books.filter(b => b.here).length > 1
  const here = s.books.filter(b => folder && b.here), others = s.books.filter(b => !(folder && b.here))
  // What is ticked stays in sight while something else is looked for.
  const aside = q === '' ? picked.filter(p => !s.books.some(b => b.id === p.book.id)).map(p => p.book) : []
  const toggle = (b: Book, range: boolean, list: Book[]) => setPicked(p => {
    if (range && p.length > 0) {
      const from = list.findIndex(x => x.id === p.at(-1)!.book.id), to = list.findIndex(x => x.id === b.id)
      if (from >= 0) {
        const between = list.slice(Math.min(from, to), Math.max(from, to) + 1); if (to < from) between.reverse()
        return between.reduce((l, x) => l.some(y => y.book.id === x.id) ? l : [...l, { book: x, number: next(l) }], p)
      }
    }
    return p.some(x => x.book.id === b.id) ? p.filter(x => x.book.id !== b.id) : [...p, { book: b, number: next(p) }]
  })
  const all = (list: Book[]) => setPicked(p => list.every(b => p.some(x => x.book.id === b.id)) ? p.filter(x => !list.some(b => b.id === x.book.id)) : list.reduce((l, b) => l.some(x => x.book.id === b.id) ? l : [...l, { book: b, number: next(l) }], p))
  const empties = name === '' && picked.some(p => p.book.saga)
  const save = async () => {
    setError(null); setBusy(true)
    try {
      const r = await api.post<{ series: number; pages: number }>('api/admin/sagas/books', { name, books: picked.map(p => ({ id: p.book.id, number: p.number.trim() === '' || Number.isNaN(Number(p.number)) ? null : Number(p.number) })) })
      // From the folder where it was asked: its own books say where they are now.
      const mine = picked.some(p => p.book.here)
      setPicked([]); setSaga(''); setText(''); begun.current = true
      for (const k of [['admin', 'sagas'], ['admin', 'saga-books'], ['library'], ['libraries']]) void qc.invalidateQueries({ queryKey: k })
      onSaved(mine ? r.series : id, r.pages)
    } catch (e) { setError(e instanceof ApiError ? e.message : t('Erreur')) }
    finally { setBusy(false) }
  }
  const row = (b: Book, list: Book[]) => {
    const n = at(b), on = n >= 0, number = on ? picked[n].number : ''
    const shown = on ? { ...b, saga: name || null, sagaNumber: name === '' || number.trim() === '' || Number.isNaN(Number(number)) ? null : Number(number) } : b
    return (
      <li key={b.id} className={`flex items-center gap-2 rounded-lg pe-2.5 ${on ? 'bg-accent-soft' : 'hover:bg-fg/6'}`}>
        <button type="button" role="checkbox" aria-checked={on} onClick={e => toggle(b, e.shiftKey, list)} className="flex min-w-0 flex-1 items-center gap-3 px-2.5 py-1.5 text-start">
          <span className={`grid h-5 w-5 shrink-0 place-items-center rounded-md border ${on ? 'border-accent bg-accent text-on-accent' : 'border-[var(--hair-strong)]'}`}>{on && <Check size={14} strokeWidth={3} />}</span>
          <span className={`shrink-0 overflow-hidden rounded bg-well ${square ? 'h-10 w-10' : 'h-12 w-8'}`}><Img k={b.cover} hash={b.blurhash} width={200} title="" className="h-full w-full" /></span>
          <span className="min-w-0 flex-1 font-semibold leading-snug"><Title parts={titleParts(b.alone && !b.title ? { ...shown, title: b.series } : shown, { series: b.series, alone: b.alone, kind: s.kind })} />
            {!b.here && !b.alone && <span className="block truncate text-[.84rem] font-normal text-dim">{b.series}</span>}</span>
        </button>
        {on && name !== '' && <input className="input h-9 w-16 shrink-0 px-2 text-center" inputMode="decimal" aria-label={t('Tome')} title={t('Tome')} value={number} onChange={e => setPicked(p => p.map(x => x.book.id === b.id ? { ...x, number: e.target.value.replace(',', '.') } : x))} />}
      </li>
    )
  }
  const block = (title: string | null, list: Book[]) => list.length > 0 && (
    <section className="mb-5">
      {title && <div className="mb-1.5 flex items-center justify-between gap-3 text-sm"><h3 className="font-semibold text-dim">{title}</h3>
        <button type="button" className="shrink-0 font-semibold text-accent hover:underline" onClick={() => all(list)}>{list.every(b => at(b) >= 0) ? t('Aucun') : t('Tous')}</button></div>}
      <ul className="grid gap-1">{list.map(b => row(b, list))}</ul>
    </section>
  )
  return (
    <Modal title={t('Saga ou trilogie')} onClose={onClose} wide head={<>
      <div className={`grid gap-x-4 gap-y-3 ${wide ? 'sm:grid-cols-2' : ''}`}>
        <SagaField kind={s.kind} value={saga} onChange={setSaga} authors={s.authors} />
        {wide && <div><label className="label" htmlFor="ss-find">{t('Ajouter un autre livre')}</label>
          <div className="find"><Search size={17} /><input id="ss-find" className="input !h-11 !text-base" value={text} onChange={e => setText(e.target.value)} placeholder={t('Un titre, un auteur…')} /></div></div>}
      </div>
    </>} footer={<><span className="me-auto self-center text-sm text-dim">{tn('{n} livre choisi', '{n} livres choisis', picked.length)}</span><button className="btn btn-ghost" onClick={onClose}>{t('Fermer')}</button>
      <button className="btn btn-primary" disabled={picked.length === 0 || busy || (name === '' && !empties)} onClick={() => void save()}>{empties ? t('Retirer la saga') : tn('Ranger {n} livre', 'Ranger {n} livres', picked.length)}</button></>}>
      <p className="mb-4 text-sm text-dim">{t('Cochez les livres d\'une même trilogie dans l\'ordre où ils se lisent, et donnez-lui son nom : ils sont numérotés à mesure. Puis passez à la suivante.')}
        {wide && s.sagaPages && ` ${t('Ceux qui sont dans des dossiers séparés auront une page ensemble.')}`}</p>
      {block(aside.length > 0 ? t('Déjà choisis') : null, aside)}
      {block(s.name, here)}
      {block(q !== '' ? t('Trouvés') : t('Du même auteur'), others)}
      {q !== '' && s.books.length === 0 && <p className="py-8 text-center text-dim">{t('Aucun résultat.')}</p>}
      {error && <p className="mt-3 text-sm text-red-400">{error}</p>}
    </Modal>
  )
}
