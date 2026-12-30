import { useQuery, useQueryClient } from '@tanstack/react-query'
import { useNavigate } from '@tanstack/react-router'
import { ArrowDown, ArrowUp, ClipboardCheck, FolderTree, GripVertical, History, Library as LibIcon, Pencil, Plus, RefreshCw, SlidersHorizontal, Trash2 } from 'lucide-react'
import { useState } from 'react'
import { api, kindLabel } from '../api'
import { kindIcon } from '../components/LibraryIcon'
import { countBooks } from '../components/Shelf'
import { ViewDialog } from '../components/ShelfDialogs'
import { DotsMenu } from '../components/Menu'
import { Modal, Spinner } from '../components/Modal'
import { locale, num, t, tn } from '../i18n'
import { weigh } from '../size'
import { emptyLib, LibraryDialog, type LibraryDraft } from './LibraryDialog'
import { ago, Page, useFlash, type AdminLibrary } from './ui'

const FORMATS: Record<string, string> = { imageFolder: 'Images', archive: 'CBZ', pdf: 'PDF', epub: 'EPUB', audio: 'Audio' }

/** The libraries in a table: what each one holds, and everything that can be done with it behind its "⋮". */
export function AdminLibraries() {
  const qc = useQueryClient(), go = useNavigate(), { flash, node } = useFlash()
  const libs = useQuery({ queryKey: ['admin', 'libraries'], queryFn: () => api.get<AdminLibrary[]>('api/admin/libraries') })
  const [editing, setEditing] = useState<LibraryDraft | null>(null), [view, setView] = useState<number | null>(null), [scans, setScans] = useState<AdminLibrary | null>(null), [held, setHeld] = useState<number | null>(null)
  const reload = () => { for (const k of [['admin', 'libraries'], ['libraries'], ['home']]) void qc.invalidateQueries({ queryKey: k }) }
  const order = async (ids: number[]) => { qc.setQueryData<AdminLibrary[]>(['admin', 'libraries'], o => o && ids.map(id => o.find(l => l.id === id)!)); await api.put('api/admin/libraries/order', ids); reload() }
  const move = (from: number, to: number) => { const ids = libs.data!.map(l => l.id); if (to < 0 || to >= ids.length || from === to) return; ids.splice(to, 0, ...ids.splice(from, 1)); void order(ids) }
  const remove = async (l: AdminLibrary) => {
    if (!confirm(t('Supprimer la bibliothèque « {name} » ? Les fichiers ne sont pas touchés ; la progression de lecture de cette bibliothèque est perdue.', { name: l.name }))) return
    await api.del(`api/admin/libraries/${l.id}`); reload(); flash(t('Bibliothèque supprimée.'))
  }
  const scan = async (l: AdminLibrary) => { await api.post(`api/admin/libraries/${l.id}/scan`); flash(t('Scan demandé : {name}.', { name: l.name })) }
  const all = libs.data ?? []
  return (
    <Page title={t('Bibliothèques')} subtitle={t('Dossiers scannés, type de contenu et options. L\'ordre est celui des menus et de l\'accueil.')}
      actions={<button className="btn btn-primary" onClick={() => setEditing(emptyLib())}><Plus size={16} />{t('Ajouter')}</button>}>
      {libs.data?.length === 0 && (
        <div className="surface p-10 text-center">
          <LibIcon size={36} className="mx-auto mb-3 text-accent" />
          <p className="mb-1 font-semibold">{t('Aucune bibliothèque pour l\'instant.')}</p>
          <p className="mb-5 text-sm text-dim">{t('Ajoutez-en autant que vous voulez : BD, mangas, livres, livres audio, podcasts. Chacune apparaît dans le menu du haut.')}</p>
          <button className="btn btn-primary" onClick={() => setEditing(emptyLib())}><Plus size={16} />{t('Ajouter une bibliothèque')}</button>
        </div>
      )}
      {libs.isLoading ? <Spinner /> : all.length > 0 && (
        <div className="surface lines">
          {all.map((l, n) => {
            const Icon = kindIcon(l.kind, l.category, l.rules.icon)
            return (
              <div key={l.id} className="line" draggable={held === n} onDragStart={e => { e.dataTransfer.effectAllowed = 'move'; e.dataTransfer.setData('text/plain', String(n)) }} onDragOver={e => { if (held != null) e.preventDefault() }} onDrop={e => { e.preventDefault(); if (held != null) move(held, n); setHeld(null) }} onDragEnd={() => setHeld(null)}>
                <span className="line-grip" onPointerDown={() => setHeld(n)} onPointerUp={() => setHeld(null)} aria-hidden><GripVertical size={16} /></span>
                <span className="line-icon"><Icon size={19} /></span>
                <button className="line-main" onClick={() => setEditing({ ...l })}><b>{l.name}{!l.visible && <em className="chip h-5 px-2 text-[.7rem]">{t('masquée')}</em>}{l.adult && <em className="chip h-5 px-2 text-[.7rem]">18+</em>}</b><small className="font-mono" title={l.paths.join('\n')}>{l.paths.join(', ')}</small></button>
                <span className="line-cell max-md:hidden">{kindLabel(l.kind, l.category)}<small>{l.formats.slice(0, 3).map(f => `${FORMATS[f.format] ?? f.format} ${num(f.n)}`).join(', ')}</small></span>
                <span className="line-cell">{countBooks(l.items, l.kind)}<small>{weigh(l.bytes)}</small></span>
                <span className="line-cell max-lg:hidden">{ago(l.lastScanAt)}<small>{l.rules.scan === 'off' ? t('seulement à la demande') : l.rules.scan ? t('chaque jour à {h}', { h: l.rules.scan }) : t('dernier scan')}</small></span>
                <DotsMenu label={t('Actions pour {name}', { name: l.name })} groups={[
                  [{ label: t('Modifier'), Icon: Pencil, run: () => setEditing({ ...l }) }, { label: t('Présentation'), Icon: SlidersHorizontal, run: () => setView(l.id) }, l.kind !== 'podcast' && { label: t('Dossiers'), Icon: FolderTree, run: () => void go({ to: '/admin/folders/$id', params: { id: String(l.id) } }) }, { label: t('Fiches'), Icon: ClipboardCheck, run: () => void go({ to: '/admin/review/$id', params: { id: String(l.id) } }) }],
                  [{ label: t('Scanner'), Icon: RefreshCw, run: () => void scan(l) }, { label: t('Derniers scans'), Icon: History, run: () => setScans(l) }],
                  [{ label: t('Monter'), Icon: ArrowUp, off: n === 0, run: () => move(n, n - 1) }, { label: t('Descendre'), Icon: ArrowDown, off: n === all.length - 1, run: () => move(n, n + 1) }],
                  [{ label: t('Supprimer'), Icon: Trash2, danger: true, run: () => void remove(l) }]]} />
              </div>
            )
          })}
        </div>
      )}
      {view != null && <ViewDialog id={view} onClose={() => setView(null)} />}
      {editing && <LibraryDialog lib={editing} onClose={() => setEditing(null)} onSaved={msg => { reload(); flash(msg) }} />}
      {scans && <ScansDialog lib={scans} onClose={() => setScans(null)} />}
      {node}
    </Page>
  )
}

interface Run { id: number; at: string; seconds: number; found: number; added: number; updated: number; removed: number; errors: number; message: string | null }
/** What the last scans of a library brought. Those where nothing moved are one line only. */
function ScansDialog({ lib, onClose }: { lib: AdminLibrary; onClose: () => void }) {
  const runs = useQuery({ queryKey: ['admin', 'scans', lib.id], queryFn: () => api.get<Run[]>(`api/admin/libraries/${lib.id}/scans`) })
  return (
    <Modal title={t('Derniers scans : {name}', { name: lib.name })} onClose={onClose}>
      {!runs.data ? <Spinner /> : runs.data.length === 0 ? <p className="text-dim">{t('Rien encore : le prochain scan sera le premier de la liste.')}</p> : <ul className="divide-y divide-[var(--hair)]">
        {runs.data.map(r => <li key={r.id} className="flex flex-wrap items-baseline gap-x-4 gap-y-1 py-2.5">
          <b className="w-40 text-[.92rem]">{new Date(r.at).toLocaleString(locale(), { dateStyle: 'medium', timeStyle: 'short' })}</b>
          <span className="flex-1 text-[.92rem]">{[r.added && tn('{n} ajouté', '{n} ajoutés', r.added), r.updated && tn('{n} relu', '{n} relus', r.updated), r.removed && tn('{n} parti', '{n} partis', r.removed), r.errors && tn('{n} erreur', '{n} erreurs', r.errors)].filter(Boolean).join(', ') || <span className="text-dim">{t('Rien de nouveau')}</span>}{r.message && <small className="block text-dim">{r.message}</small>}</span>
          <span className="text-sm tabular-nums text-dim">{r.seconds < 90 ? t('{n} s', { n: num(r.seconds) }) : t('{n} min', { n: Math.round(r.seconds / 60) })}</span></li>)}
      </ul>}
    </Modal>
  )
}
