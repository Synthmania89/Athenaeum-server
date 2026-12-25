import { useQuery, useQueryClient } from '@tanstack/react-query'
import { useNavigate } from '@tanstack/react-router'
import { Trash2, TriangleAlert } from 'lucide-react'
import { useState } from 'react'
import { api, ApiError } from '../api'
import { Toggle } from '../admin/ui'
import { locale, t, tn } from '../i18n'
import { usePlayer } from '../player/Player'
import { base, type Target } from './MetaDialogs'
import { Modal, Spinner } from './Modal'

interface Files { files: number; media: number; books: number; bytes: number; problem: string | null; sample: string[]; others: number; otherNames: string[]; folders: number; feed: { id: number; title: string } | null }
interface Done { deleted: number; failed: { file: string; why: string }[]; left: number; series: number | null }

const size = (bytes: number) => bytes > 1.5e9 ? `${(bytes / 1073741824).toLocaleString(locale(), { maximumFractionDigits: 1 })} ${t('Go')}` : `${Math.max(1, Math.round(bytes / 1048576)).toLocaleString(locale())} ${t('Mo')}`

/** A book, an episode or a whole series goes, and its files with it. What will go is shown first, and nothing goes without a tick. */
export function DeleteDialog({ target, onClose }: { target: Target; onClose: () => void }) {
  const qc = useQueryClient()
  const navigate = useNavigate()
  const player = usePlayer()
  const [sure, setSure] = useState(false)
  const [others, setOthers] = useState(false)
  const [leave, setLeave] = useState(true)
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<string | null>(null)
  const [done, setDone] = useState<Done | null>(null)
  const series = target.type === 'series'
  const name = series ? target.data.name : target.data.card.title ?? target.data.card.fileName
  const library = target.data.libraryId
  const shelf = series ? target.data.id : target.data.card.seriesId
  const { data: f, error: broken, refetch, isFetching } = useQuery({ queryKey: ['delete', target.type, series ? target.data.id : target.data.card.id], queryFn: () => api.get<Files>(`${base(target)}/files`), gcTime: 0, staleTime: 0 })

  const away = (r: Done) => {
    for (const k of ['series', 'item', 'series-list', 'home', 'podcast', 'podcasts', 'people', 'person', 'admin', 'libraries']) void qc.invalidateQueries({ queryKey: [k], refetchType: 'none' })
    onClose()
    if (r.series != null) void navigate({ to: '/series/$id', params: { id: String(r.series) } }).then(() => qc.invalidateQueries({ queryKey: ['series', shelf] }))
    else void navigate({ to: '/library/$id', params: { id: String(library) } }).then(() => qc.invalidateQueries({ queryKey: ['series-list'] }))
  }
  const run = async () => {
    setBusy(true); setError(null)
    // On Windows, a file that somebody listens to cannot be deleted: at least not here.
    if (player.item && (series ? player.item.card.seriesId === target.data.id : player.item.card.id === target.data.card.id)) player.close()
    try {
      const r = await api.del<Done>(`${base(target)}?expect=${f!.files}&others=${others}&unsubscribe=${leave}`)
      if (r.failed.length > 0) { setDone(r); setBusy(false) } else away(r)
    } catch (e) {
      setError(e instanceof ApiError ? e.message : t('Erreur')); setBusy(false); setSure(false)
      void refetch()
    }
  }

  if (done) return (
    <Modal title={t('Supprimer')} onClose={() => away(done)} footer={<button className="btn btn-primary" onClick={() => away(done)}>{t('Fermer')}</button>}>
      <p>{tn('{n} fichier a été effacé.', '{n} fichiers ont été effacés.', done.deleted)} {tn('{n} n\'a pas pu l\'être :', '{n} n\'ont pas pu l\'être :', done.failed.length)}</p>
      <ul className="mt-3 space-y-2">{done.failed.slice(0, 20).map(x => <li key={x.file} className="text-sm"><span className="font-mono text-xs [overflow-wrap:anywhere]">{x.file}</span><br /><span className="text-red-300">{t(x.why)}</span></li>)}</ul>
    </Modal>
  )
  return (
    <Modal title={series ? t('Supprimer la série') : t('Supprimer')} onClose={onClose} footer={<>
      <button className="btn btn-ghost" onClick={onClose}>{t('Annuler')}</button>
      <button className="btn btn-danger" disabled={!f || !!f.problem || !sure || busy || isFetching} onClick={() => void run()}><Trash2 size={16} />{busy ? t('Suppression…') : t('Supprimer pour toujours')}</button>
    </>}>
      <h3 className="text-lg font-bold leading-snug">{name}</h3>
      {broken ? <p className="mt-3 text-red-300">{broken instanceof ApiError ? broken.message : t('Erreur')}</p> : !f ? <Spinner /> : f.problem ? <p className="mt-3 text-red-300">{t(f.problem)}</p> : <>
        <p className="mt-1 text-dim">{[series && f.books > 1 && tn(target.data.kind === 'podcast' ? '{n} épisode' : '{n} livre', target.data.kind === 'podcast' ? '{n} épisodes' : '{n} livres', f.books), tn('{n} fichier', '{n} fichiers', f.files), size(f.bytes)].filter(Boolean).join(', ')}</p>
        <ul className="mt-4 space-y-1 rounded-xl bg-well p-3 font-mono text-xs leading-relaxed text-dim [overflow-wrap:anywhere]">
          {f.sample.map(p => <li key={p}>{p}</li>)}
          {f.media > f.sample.length && <li className="font-sans text-sm">{tn('et {n} autre', 'et {n} autres', f.media - f.sample.length)}</li>}
        </ul>
        <p className="mt-4 flex items-start gap-2.5"><TriangleAlert size={18} className="mt-0.5 shrink-0 text-red-300" /><span>{t('Les fichiers sont effacés du disque du serveur, avec leurs images et leurs fiches. Il n\'y a pas de corbeille.')}</span></p>
        <div className="mt-4 space-y-2">
          {f.others > 0 && <Toggle checked={others} onChange={setOthers} label={tn('Effacer aussi {n} autre fichier du dossier', 'Effacer aussi {n} autres fichiers du dossier', f.others)} help={`${f.otherNames.join(', ')}${f.others > f.otherNames.length ? '…' : ''}`} />}
          {f.feed && <Toggle checked={leave} onChange={setLeave} label={t('Se désabonner aussi')} help={t('Sinon, les prochains épisodes arriveront encore.')} />}
          <label className="flex cursor-pointer items-center gap-3 py-1.5 font-medium"><input type="checkbox" className="h-5 w-5 shrink-0 accent-[var(--accent)]" checked={sure} onChange={e => setSure(e.target.checked)} />{t('Oui, effacer ces fichiers')}</label>
        </div>
        {error && <p className="mt-3 text-sm text-red-300" role="alert">{t(error)}</p>}
      </>}
    </Modal>
  )
}
