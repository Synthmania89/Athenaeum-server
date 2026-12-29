import { useQuery } from '@tanstack/react-query'
import { Combine, ListFilter } from 'lucide-react'
import { useDeferredValue, useState } from 'react'
import { api, ApiError, isSquare, type PagedSeries, type SeriesCard, type SeriesDetail } from '../api'
import { t } from '../i18n'
import { Img } from './Img'
import { Modal, Spinner } from './Modal'
import { countBooks } from './Shelf'

/** Two pages that are one saga: the books of this one go to the other, and stay there. */
export function MergeDialog({ s, onClose, onDone }: { s: SeriesDetail; onClose: () => void; onDone: (into: number) => void }) {
  const [text, setText] = useState('')
  const q = useDeferredValue(text.trim())
  const [into, setInto] = useState<SeriesCard | null>(null)
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<string | null>(null)
  // Those of the same author first.
  const list = useQuery({ queryKey: ['admin', 'merge', s.libraryId, q], queryFn: () => api.get<PagedSeries>(`api/libraries/${s.libraryId}/series?${new URLSearchParams({ limit: '60', ...(q || s.authors ? { q: q || s.authors!.split(',')[0] } : {}) })}`), placeholderData: x => x })
  const run = async () => {
    setBusy(true); setError(null)
    try { await api.post(`api/admin/series/${s.id}/merge`, { into: into!.id }); onDone(into!.id); onClose() } catch (e) { setError(e instanceof ApiError ? e.message : t('Erreur')); setBusy(false) }
  }
  const others = (list.data?.items ?? []).filter(x => x.id !== s.id && !x.itemId)
  return (
    <Modal title={t('Réunir « {name} » avec…', { name: s.name })} onClose={onClose}
      head={<div className="find"><ListFilter size={16} /><input className="input" autoFocus value={text} onChange={e => setText(e.target.value)} placeholder={t('Une série, une saga, un auteur…')} aria-label={t('Une série, une saga, un auteur…')} /></div>}
      footer={<><button className="btn btn-ghost" onClick={onClose}>{t('Annuler')}</button><button className="btn btn-primary" disabled={!into || busy} onClick={() => void run()}><Combine size={16} />{t('Réunir')}</button></>}>
      <p className="mb-4 text-sm text-dim">{t('Les {books} de cette page iront sur l\'autre, qui garde son nom et sa fiche. Les prochains scans ne les sépareront plus.', { books: countBooks(s.items.length, s.kind) })} {t('Pour les séparer de nouveau : Administration, Bibliothèques, Dossiers.')}</p>
      {list.isLoading ? <Spinner /> : others.length === 0 ? <p className="py-8 text-center text-dim">{t('Aucun résultat.')}</p> : (
        <div className="grid gap-1.5" role="radiogroup" aria-label={t('Pages')}>{others.map(x => (
          <button key={x.id} type="button" role="radio" aria-checked={into?.id === x.id} onClick={() => setInto(x)} className={`flex items-center gap-3 rounded-xl px-3 py-2 text-start ${into?.id === x.id ? 'bg-accent-soft ring-1 ring-accent' : 'hover:bg-fg/6'}`}>
            <span className={`shrink-0 overflow-hidden rounded ${isSquare(s.kind) ? 'h-12 w-12' : 'h-14 w-10'}`}><Img k={x.cover} width={200} className="h-full w-full" /></span>
            <span className="min-w-0"><b className="block truncate font-semibold">{x.name}</b><span className="text-sm text-dim">{[x.authors?.split(',')[0], countBooks(x.itemCount, s.kind)].filter(Boolean).join(', ')}</span></span>
          </button>
        ))}</div>
      )}
      {error && <p className="mt-3 text-sm text-red-400">{error}</p>}
    </Modal>
  )
}
