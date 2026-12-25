import { useQuery, useQueryClient } from '@tanstack/react-query'
import { Check } from 'lucide-react'
import { useState } from 'react'
import { api, ApiError, isSquare, type SeriesDetail } from '../api'
import { t, tn } from '../i18n'
import { titleParts } from '../titles'
import { Img } from './Img'
import { Modal, Spinner } from './Modal'
import { SagaField } from './SagaField'
import { Title } from './Title'

/** A folder that holds several trilogies: tick the books of one in the order they are read, give it its name, and they are numbered. Then the next one. */
export function SagaSorter({ id, onClose, onSaved }: { id: number; onClose: () => void; onSaved: () => void }) {
  const qc = useQueryClient()
  const { data: s } = useQuery({ queryKey: ['series', id], queryFn: () => api.get<SeriesDetail>(`api/series/${id}`) })
  /** In the order they are read: that is how they are numbered, wherever they are in the list. */
  const [picked, setPicked] = useState<number[]>([])
  const [saga, setSaga] = useState('')
  const [from, setFrom] = useState('1')
  const [done, setDone] = useState<number | null>(null)
  const [error, setError] = useState<string | null>(null)
  if (!s) return <Modal title={t('Ranger par sagas')} onClose={onClose} wide><Spinner /></Modal>
  const books = s.items.filter(i => !i.isSpecial), chosen = picked.flatMap(x => books.filter(b => b.id === x))
  const start = from.trim() === '' || Number.isNaN(Number(from)) ? null : Number(from), name = saga.trim()
  const placeOf = (bookId: number) => { const n = chosen.findIndex(b => b.id === bookId); return n < 0 || start == null ? null : start + n }
  const toggle = (bookId: number, range: boolean) => setPicked(p => {
    const last = p.at(-1)
    if (range && last != null) {
      const a = books.findIndex(x => x.id === last), b = books.findIndex(x => x.id === bookId)
      const between = books.slice(Math.min(a, b), Math.max(a, b) + 1).map(x => x.id)
      return [...new Set([...p, ...(a <= b ? between : between.reverse())])]
    }
    return p.includes(bookId) ? p.filter(x => x !== bookId) : [...p, bookId]
  })
  const save = async () => {
    setError(null); setDone(0)
    try {
      for (const [n, b] of chosen.entries()) { await api.put(`api/admin/items/${b.id}`, { saga: name, sagaNumber: name === '' || start == null ? -1 : start + n }); setDone(n + 1) }
      setPicked([]); setSaga(''); setFrom('1')
    } catch (e) { setError(e instanceof ApiError ? e.message : t('Erreur')) }
    finally { setDone(null); void qc.invalidateQueries({ queryKey: ['admin', 'sagas'] }); onSaved() }
  }
  const square = isSquare(s.kind), empties = name === '' && chosen.some(b => b.saga)
  return (
    <Modal title={t('Ranger par sagas')} onClose={onClose} wide footer={<><button className="btn btn-ghost" onClick={onClose}>{t('Fermer')}</button>
      <button className="btn btn-primary" disabled={chosen.length === 0 || done != null || (name === '' && !empties)} onClick={() => void save()}>{done != null ? `${done} / ${chosen.length}` : empties ? t('Retirer la saga') : tn('Ranger {n} livre', 'Ranger {n} livres', chosen.length)}</button></>}>
      <p className="mb-4 text-sm text-dim">{t('Cochez les livres d\'une même trilogie dans l\'ordre où ils se lisent, et donnez-lui son nom : ils sont numérotés à mesure. Puis passez à la suivante.')}</p>
      <div className="mb-5 grid gap-4 rounded-xl bg-well p-4 sm:grid-cols-[minmax(0,1fr)_9rem]">
        <SagaField kind={s.kind} value={saga} onChange={setSaga} authors={s.authors} />
        <div><label className="label" htmlFor="ss-from">{t('À partir du tome')}</label><input id="ss-from" className="input" type="number" step="any" min="0" value={from} onChange={e => setFrom(e.target.value)} /></div>
      </div>
      <div className="mb-2 flex items-center justify-between text-sm">
        <span className="text-dim">{tn('{n} livre choisi', '{n} livres choisis', chosen.length)}</span>
        <button className="font-semibold text-accent hover:underline" onClick={() => setPicked(chosen.length === books.length ? [] : books.map(b => b.id))}>{chosen.length === books.length ? t('Aucun') : t('Tous')}</button>
      </div>
      <ul className="grid gap-1">
        {books.map(b => {
          const on = picked.includes(b.id)
          const shown = on ? { ...b, saga: name || null, sagaNumber: name === '' ? null : placeOf(b.id) } : b
          return (
            <li key={b.id}>
              <button type="button" role="checkbox" aria-checked={on} onClick={e => toggle(b.id, e.shiftKey)} className={`flex w-full items-center gap-3 rounded-lg px-2.5 py-1.5 text-start ${on ? 'bg-accent-soft' : 'hover:bg-fg/6'}`}>
                <span className={`grid h-5 w-5 shrink-0 place-items-center rounded-md border ${on ? 'border-accent bg-accent text-on-accent' : 'border-[var(--hair-strong)]'}`}>{on && <Check size={14} strokeWidth={3} />}</span>
                <span className={`shrink-0 overflow-hidden rounded bg-well ${square ? 'h-10 w-10' : 'h-12 w-8'}`}><Img k={b.cover} hash={b.blurhash} width={200} title="" className="h-full w-full" /></span>
                <span className="min-w-0 flex-1 font-semibold leading-snug"><Title parts={titleParts(shown, { series: s.name, kind: s.kind })} /></span>
              </button>
            </li>
          )
        })}
      </ul>
      {error && <p className="mt-3 text-sm text-red-400">{error}</p>}
    </Modal>
  )
}
