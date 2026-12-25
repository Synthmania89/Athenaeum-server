import { useQuery, useQueryClient } from '@tanstack/react-query'
import { Link, useNavigate } from '@tanstack/react-router'
import { BookOpen, Check, Headphones, Link2, Search, Unlink } from 'lucide-react'
import { useEffect, useState } from 'react'
import { api, ApiError, formatHours, itemLabel, type Companion, type ItemCard, type ItemDetail, type LinkCandidate } from '../api'
import { useMe } from '../auth'
import { t } from '../i18n'
import { usePlayer } from '../player/Player'
import { freshItem } from '../progress'
import { Img } from './Img'
import { Modal, Spinner } from './Modal'

/** The linked books of an item, up to date after a link is made or removed anywhere on the page. */
export function useCompanions(itemId: number | undefined, initial?: Companion[]): Companion[] {
  const { data } = useQuery({ queryKey: ['item', itemId], queryFn: () => api.get<ItemDetail>(`api/items/${itemId}`), enabled: itemId != null })
  return data?.companions ?? initial ?? []
}

export const startedAt = (c: Pick<ItemCard, 'progress'>) => (c.progress && !c.progress.finished ? c.progress : null)

/**
 * Open the book with its audiobook playing. The sound starts here, in the click. When only the book
 * was started, the reader does it instead: it first finds the moment that goes with the page.
 */
export function useReadAndListen() {
  const player = usePlayer()
  const navigate = useNavigate()
  return async (audioId: number, bookId: number) => {
    if (player.item?.card.id === audioId) { if (!player.playing) player.toggle() }
    else {
      const [audio, book] = await Promise.all([freshItem(audioId), freshItem(bookId)])
      if ((startedAt(audio.card)?.position ?? 0) > 5 || (startedAt(book.card)?.percent ?? 0) < 0.005) player.play(audio)
    }
    void navigate({ to: '/read/$id', params: { id: String(bookId) }, search: { listen: audioId } as never })
  }
}

/** Choose the book of an audiobook, or the audiobook of a book. */
export function LinkDialog({ item, onClose }: { item: Pick<ItemDetail, 'card' | 'seriesName'>; onClose: () => void }) {
  const qc = useQueryClient()
  const audio = item.card.format === 'audio'
  const [q, setQ] = useState('')
  const [asked, setAsked] = useState('')
  const [busy, setBusy] = useState<number | null>(null)
  const [error, setError] = useState<string | null>(null)
  useEffect(() => { const h = window.setTimeout(() => setAsked(q.trim()), 250); return () => window.clearTimeout(h) }, [q])
  const { data, isLoading } = useQuery({
    queryKey: ['link-candidates', item.card.id, asked],
    queryFn: () => api.get<LinkCandidate[]>(`api/admin/items/${item.card.id}/link/candidates${asked ? `?q=${encodeURIComponent(asked)}` : ''}`), staleTime: 0,
  })
  const refresh = () => {
    void qc.invalidateQueries({ queryKey: ['item'] }); void qc.invalidateQueries({ queryKey: ['series'] })
    void qc.invalidateQueries({ queryKey: ['link-candidates'] })
  }
  const pick = async (c: LinkCandidate) => {
    setBusy(c.item.card.id); setError(null)
    try {
      if (c.linked) { await api.del(`api/admin/items/${item.card.id}/link/${c.item.card.id}`); refresh() }
      else { await api.put(`api/admin/items/${item.card.id}/link`, { otherId: c.item.card.id }); refresh(); onClose() }
    } catch (e) { setError(e instanceof ApiError ? e.message : t('Erreur')) } finally { setBusy(null) }
  }
  return (
    <Modal title={audio ? t('Associer un livre à lire') : t('Associer un livre audio')} onClose={onClose}>
      <p className="mb-3 text-sm text-dim">
        {audio ? t('Le livre choisi s\'ouvrira avec « {name} » pour lire et écouter en même temps.', { name: itemLabel(item.card) })
          : t('Le livre audio choisi jouera pendant la lecture de « {name} ».', { name: itemLabel(item.card) })}
      </p>
      <div className="relative mb-3">
        <Search size={17} className="pointer-events-none absolute start-3 top-1/2 -translate-y-1/2 text-dim" />
        <input autoFocus className="input ps-9" value={q} onChange={e => setQ(e.target.value)} placeholder={t('Titre ou auteur')} aria-label={t('Titre ou auteur')} />
      </div>
      {error && <p className="mb-3 text-sm text-red-300">{error}</p>}
      {isLoading ? <Spinner label={t('Recherche…')} /> : !data || data.length === 0 ? (
        <p className="py-8 text-center text-sm text-dim">{asked ? t('Aucun résultat.') : t('Rien de ressemblant dans la bibliothèque. Cherchez par titre ou par auteur.')}</p>
      ) : (
        <>
          {!asked && <div className="label">{t('Suggestions')}</div>}
          <ul className="space-y-1">
            {data.map(c => (
              <li key={c.item.card.id}>
                <button disabled={busy != null} onClick={() => void pick(c)} className={`flex w-full items-center gap-3 rounded-lg p-2 text-start hover:bg-fg/8 ${c.linked ? 'bg-accent-soft' : ''}`}>
                  <span className="h-14 w-10 shrink-0 overflow-hidden rounded bg-well"><Img k={c.item.card.cover} hash={c.item.card.blurhash} width={200} className="h-full w-full" /></span>
                  <span className="min-w-0 flex-1">
                    <span className="block truncate text-sm font-semibold">{itemLabel(c.item.card, { series: c.item.seriesName, kind: c.item.kind })}</span>
                    <span className="block truncate text-xs text-dim">{[c.item.seriesName !== c.item.card.title ? c.item.seriesName : null, c.item.authors].filter(Boolean).join(' · ')}</span>
                    <span className="block truncate text-xs text-dim">{[c.item.libraryName, formatOf(c.item), c.linkedTo ? t('déjà associé à un autre livre') : null].filter(Boolean).join(' · ')}</span>
                  </span>
                  <span className={`chip shrink-0 ${c.linked ? 'chip-accent' : ''}`}>{c.linked ? <><Check size={13} />{t('Associé')}</> : <><Link2 size={13} />{t('Associer')}</>}</span>
                </button>
              </li>
            ))}
          </ul>
        </>
      )}
    </Modal>
  )
}

const formatOf = (c: Companion) => c.card.format === 'audio' ? formatHours(c.card.duration) : c.card.format === 'imageFolder' ? t('images') : c.card.format === 'archive' ? 'CBZ / CBR' : c.card.format.toUpperCase()

/** On a detail page: the linked book or audiobook, or the way to link one. */
export function CompanionSection({ item, companions }: { item: Pick<ItemDetail, 'card' | 'seriesName'>; companions: Companion[] }) {
  const me = useMe()
  const qc = useQueryClient()
  const together = useReadAndListen()
  const [dialog, setDialog] = useState(false)
  const audio = item.card.format === 'audio'
  if (companions.length === 0 && !me.isAdmin) return null
  const unlink = async (other: number) => {
    await api.del(`api/admin/items/${item.card.id}/link/${other}`)
    void qc.invalidateQueries({ queryKey: ['item'] }); void qc.invalidateQueries({ queryKey: ['series'] })
  }
  return (
    <section className="mt-10">
      <h2 className="sect-title mb-4">{t('Lire et écouter')}</h2>
      {companions.length > 0 ? (
        <div className="grid gap-3 xl:grid-cols-2">
          {companions.map(c => {
            const pct = c.card.progress?.finished ? 1 : c.card.progress?.percent ?? 0
            return (
              <div key={c.card.id} className="surface flex items-center gap-4 p-3.5">
                <Link to="/item/$id" params={{ id: String(c.card.id) }} className={`shrink-0 overflow-hidden rounded-md bg-well ${c.card.format === 'audio' ? 'h-20 w-20' : 'h-20 w-14'}`}>
                  <Img k={c.card.cover} hash={c.card.blurhash} width={200} className="h-full w-full" />
                </Link>
                <div className="min-w-0 flex-1">
                  <Link to="/item/$id" params={{ id: String(c.card.id) }} className="block truncate text-sm font-semibold hover:underline">{itemLabel(c.card, { series: c.seriesName, kind: c.kind })}</Link>
                  <div className="truncate text-xs text-dim">{[formatOf(c), c.card.format === 'audio' ? c.narrators : c.libraryName, pct > 0 ? (pct === 1 ? t('Terminé') : `${Math.max(1, Math.round(pct * 100))} %`) : null].filter(Boolean).join(', ')}</div>
                  <div className="mt-2 flex flex-wrap gap-2">
                    {/* One link: the page's main buttons already do it. */}
                    {companions.length > 1 && (
                      <button className="btn btn-ghost h-8 px-3 text-xs" onClick={() => void together(audio ? item.card.id : c.card.id, audio ? c.card.id : item.card.id)}>
                        {audio ? <BookOpen size={15} /> : <Headphones size={15} />}{t('Lire et écouter')}
                      </button>
                    )}
                    {me.isAdmin && <button className="btn btn-ghost h-8 px-3 text-xs" onClick={() => void unlink(c.card.id)}><Unlink size={14} />{t('Dissocier')}</button>}
                  </div>
                </div>
              </div>
            )
          })}
        </div>
      ) : <p className="mb-3 text-sm text-dim">{audio ? t('Associez le livre de ce livre audio pour lire et écouter en même temps.') : t('Associez le livre audio de ce livre pour lire et écouter en même temps.')}</p>}
      {me.isAdmin && (
        <button className={`btn btn-ghost h-9 text-sm ${companions.length > 0 ? 'mt-3' : ''}`} onClick={() => setDialog(true)}>
          <Link2 size={16} />{audio ? (companions.length > 0 ? t('Changer de livre') : t('Associer un livre')) : t('Associer un livre audio')}
        </button>
      )}
      {dialog && <LinkDialog item={item} onClose={() => setDialog(false)} />}
    </section>
  )
}
