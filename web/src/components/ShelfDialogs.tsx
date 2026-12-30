import { useQuery, useQueryClient } from '@tanstack/react-query'
import { RotateCcw, Save } from 'lucide-react'
import { useDeferredValue, useEffect, useState } from 'react'
import { api, ApiError, type Category, type LibraryKind, type LibraryView, type MakerView, type ShelfBlock, type ShelfOn, type Shelves, type Way } from '../api'
import { t } from '../i18n'
import { SORTS } from '../sorts'
import { Toggle } from '../admin/ui'
import { Modal, Spinner } from './Modal'
import { OrderList } from './OrderList'
import { partLabel, ShelfCase } from './Shelf'

// How the shelves of a library are laid out, for everybody; and those of one author, studio or collection.

const WAY_NAMES: Record<Way, string> = { author: 'Par auteur', artist: 'Par artiste', studio: 'Par studio', series: 'Par série', collection: 'Par collection' }
interface Said { id: number; name: string; kind: LibraryKind; category: Category | null; view: LibraryView; usual: LibraryView }
export const useView = (id: number, on = true) => useQuery({ queryKey: ['admin', 'view', id], queryFn: () => api.get<Said>(`api/admin/libraries/${id}/view`), enabled: on })

function Parts({ list, kind, onChange }: { list: ShelfOn[]; kind: LibraryKind; onChange: (l: ShelfOn[]) => void }) {
  return <OrderList onOrder={keys => onChange(keys.map(k => list.find(p => p.key === k)!))} items={list.map(p => ({
    key: p.key, name: partLabel(p.key, kind), label: partLabel(p.key, kind), dim: !p.on,
    end: <Switch on={p.on} name={partLabel(p.key, kind)} onChange={on => onChange(list.map(x => (x.key === p.key ? { ...x, on } : x)))} />,
  }))} />
}
const Switch = ({ on, name, onChange }: { on: boolean; name: string; onChange: (on: boolean) => void }) => (
  <button type="button" role="switch" aria-checked={on} aria-label={name} onClick={() => onChange(!on)} className={`relative h-6 w-11 shrink-0 rounded-full transition-colors ${on ? 'bg-accent' : 'bg-fg/20'}`}>
    <span className={`absolute top-[3px] h-[18px] w-[18px] rounded-full bg-white shadow transition-all ${on ? 'start-[23px]' : 'start-[3px]'}`} />
  </button>
)

function RowsPick({ value, onChange }: { value: number; onChange: (n: number) => void }) {
  return (
    <div className="segments" role="radiogroup" aria-label={t('Rangées par étagère')}>
      {[1, 2, 3].map(n => <button key={n} type="button" role="radio" aria-checked={value === n} aria-selected={value === n} onClick={() => onChange(n)} className="tabular-nums">{n}</button>)}
    </div>
  )
}

/** The shelves as they would be, with the books of this library. */
function Preview({ id, view, by, only, kind }: { id: number; view: LibraryView; by: Way; only?: string; kind: LibraryKind }) {
  const body = useDeferredValue(JSON.stringify(view))
  const q = useQuery({
    queryKey: ['admin', 'view-try', id, body, by, only], placeholderData: x => x, staleTime: 60_000,
    queryFn: () => api.post<Shelves>(`api/admin/libraries/${id}/view/try?${new URLSearchParams({ by, ...(only ? { key: only } : {}) })}`, JSON.parse(body)),
  })
  if (!q.data) return <Spinner />
  return (
    <div className="shelf-preview" inert>
      {q.data.blocks.length === 0 ? <p className="p-6 text-center text-dim">{t('Rien à montrer de cette façon dans cette bibliothèque.')}</p>
        : q.data.blocks.slice(0, 2).map(b => <ShelfCase key={b.key} b={b} kind={kind} rows={q.data.rows} />)}
    </div>
  )
}

export function ViewDialog({ id, onClose }: { id: number; onClose: () => void }) {
  const qc = useQueryClient()
  const said = useView(id)
  const ways = useQuery({ queryKey: ['shelves', String(id), 'first'], queryFn: () => api.get<Shelves>(`api/libraries/${id}/shelves?limit=1`), staleTime: 60_000 })
  const [v, setV] = useState<LibraryView | null>(null)
  const [error, setError] = useState<string | null>(null)
  useEffect(() => { if (said.data && !v) setV(said.data.view) }, [said.data, v])
  if (!said.data || !v) return <Modal title={t('Présentation')} onClose={onClose} wide><Spinner /></Modal>
  const { kind, usual } = said.data
  const set = (x: Partial<LibraryView>) => setV({ ...v, ...x })
  const mine = Object.entries(v.makers ?? {})
  const save = async () => {
    try { await api.put(`api/admin/libraries/${id}/view`, v); void qc.invalidateQueries({ queryKey: ['shelves', String(id)] }); void qc.invalidateQueries({ queryKey: ['admin', 'view', id] }); void qc.invalidateQueries({ queryKey: ['group'] }); onClose() }
    catch (e) { setError(e instanceof ApiError ? e.message : t('Erreur')) }
  }
  return (
    <Modal title={t('Présentation de « {name} »', { name: said.data.name })} onClose={onClose} wide footer={<>
      <button className="btn btn-ghost me-auto" onClick={() => setV({ ...usual, makers: v.makers })}><RotateCcw size={16} />{t('Réglages d\'origine')}</button>
      <button className="btn btn-ghost" onClick={onClose}>{t('Annuler')}</button>
      <button className="btn btn-primary" onClick={() => void save()}><Save size={16} />{t('Enregistrer')}</button>
    </>}>
      <p className="mb-5 text-[.95rem] text-dim">{t('Ce que chacun voit en ouvrant cette bibliothèque. Chacun peut ensuite choisir autrement pour lui-même.')}</p>
      <div className="grid gap-x-10 gap-y-6 lg:grid-cols-2">
        <div className="space-y-6">
          <div><div className="label">{t('En ouvrant')}</div>
            <div className="flex flex-wrap gap-2" role="radiogroup" aria-label={t('En ouvrant')}>
              {(Object.keys(WAY_NAMES) as Way[]).filter(w => w === v.by || (ways.data?.ways ?? []).includes(w)).map(w => <button key={w} type="button" role="radio" aria-checked={v.mode === 'shelves' && v.by === w} className={`chip h-9 px-4 text-[.88rem] ${v.mode === 'shelves' && v.by === w ? 'chip-accent' : ''}`} onClick={() => set({ mode: 'shelves', by: w })}>{t(WAY_NAMES[w])}</button>)}
              <button type="button" role="radio" aria-checked={v.mode === 'grid'} className={`chip h-9 px-4 text-[.88rem] ${v.mode === 'grid' ? 'chip-accent' : ''}`} onClick={() => set({ mode: 'grid' })}>{t('En grille')}</button>
            </div>
          </div>
          <div className="flex flex-wrap items-center gap-x-8 gap-y-4">
            <div><div className="label">{t('Rangées par étagère')}</div><RowsPick value={v.rows} onChange={rows => set({ rows })} /></div>
            <label className="block min-w-44"><span className="label">{t('Dans cet ordre')}</span><select className="input h-9" value={v.sort} onChange={e => set({ sort: e.target.value })}>{SORTS.map(([k, l]) => <option key={k} value={k}>{t(l)}</option>)}</select></label>
          </div>
          <Toggle checked={v.backdrop} onChange={backdrop => set({ backdrop })} label={t('Fond flou')} help={t('L\'image de ce qu\'on regarde, floue, derrière toute la page.')} />
          <div><div className="label">{t('En haut de la page')}</div><Parts list={v.top} kind={kind} onChange={top => set({ top })} /></div>
        </div>
        <div className="space-y-6">
          <div><div className="label">{t('Les étagères d\'un auteur, d\'un studio ou d\'une collection')}</div><Parts list={v.parts} kind={kind} onChange={parts => set({ parts })} />
            <p className="mt-2 text-sm text-dim">{t('Une étagère vide ne s\'affiche pas.')}</p></div>
          {mine.length > 0 && (
            <div><div className="label">{t('Ceux qui ont leurs propres étagères')}</div>
              <div className="flex flex-wrap gap-2">{mine.map(([k, m]) => (
                <span key={k} className="chip h-9 px-3">{(m as MakerView).name ?? k}<button type="button" className="ms-1 opacity-60 hover:opacity-100" title={t('Comme les autres')} aria-label={`${t('Comme les autres')} : ${(m as MakerView).name ?? k}`} onClick={() => { const makers = { ...v.makers }; delete makers[k]; set({ makers }) }}><RotateCcw size={14} /></button></span>
              ))}</div></div>
          )}
        </div>
      </div>
      {error && <p className="mt-4 text-sm text-red-400">{error}</p>}
      {v.mode === 'shelves' && <><h3 className="label mt-7">{t('Aperçu')}</h3><Preview id={id} view={v} by={v.by} kind={kind} /></>}
    </Modal>
  )
}

export function MakerDialog({ library, b, kind, onClose }: { library: number; b: ShelfBlock; kind: LibraryKind; onClose: () => void }) {
  const qc = useQueryClient()
  const said = useView(library)
  const [v, setV] = useState<{ parts: ShelfOn[]; rows: number } | null>(null)
  const [error, setError] = useState<string | null>(null)
  useEffect(() => { if (said.data && !v) { const m = said.data.view.makers[b.key]; setV({ parts: m?.parts ?? said.data.view.parts, rows: m?.rows ?? said.data.view.rows }) } }, [said.data, v, b.key])
  const title = t('Les étagères de {name}', { name: b.name ?? '' })
  if (!said.data || !v) return <Modal title={title} onClose={onClose}><Spinner /></Modal>
  const lib = said.data.view
  const send = async (own: boolean) => {
    const same = JSON.stringify(v) === JSON.stringify({ parts: lib.parts, rows: lib.rows })
    try {
      await api.put(`api/admin/libraries/${library}/view/maker`, own && !same ? { key: b.key, name: b.name, ...v } : { key: b.key })
      for (const k of [['shelves', String(library)], ['admin', 'view', library], ['group'], ['person']]) void qc.invalidateQueries({ queryKey: k })
      onClose()
    } catch (e) { setError(e instanceof ApiError ? e.message : t('Erreur')) }
  }
  return (
    <Modal title={title} onClose={onClose} wide footer={<>
      {lib.makers[b.key] && <button className="btn btn-ghost me-auto" onClick={() => void send(false)}><RotateCcw size={16} />{t('Comme les autres')}</button>}
      <button className="btn btn-ghost" onClick={onClose}>{t('Annuler')}</button>
      <button className="btn btn-primary" onClick={() => void send(true)}><Save size={16} />{t('Enregistrer')}</button>
    </>}>
      <div className="grid gap-x-10 gap-y-6 sm:grid-cols-[minmax(0,1fr)_auto]">
        <div><div className="label">{t('Ordre des étagères')}</div><Parts list={v.parts} kind={kind} onChange={parts => setV({ ...v, parts })} /></div>
        <div><div className="label">{t('Rangées par étagère')}</div><RowsPick value={v.rows} onChange={rows => setV({ ...v, rows })} /></div>
      </div>
      {error && <p className="mt-4 text-sm text-red-400">{error}</p>}
      <h3 className="label mt-7">{t('Aperçu')}</h3>
      <Preview id={library} by={b.type === 'alone' || b.type === 'unknown' ? 'author' : b.type} only={b.key} kind={kind} view={{ ...lib, makers: { ...lib.makers, [b.key]: v } }} />
    </Modal>
  )
}
