import { keepPreviousData, useQuery, useQueryClient } from '@tanstack/react-query'
import { Link, useParams } from '@tanstack/react-router'
import { ArrowLeft, Check, ClipboardCheck, Eraser, RefreshCw, RotateCcw, TriangleAlert, UserRoundPen, Wand2 } from 'lucide-react'
import { useEffect, useState, type ReactNode } from 'react'
import { api, ApiError, isSquare, type ItemDetail, type SeriesDetail, type Touched } from '../api'
import { FieldPick, said } from '../components/Corrections'
import { Img } from '../components/Img'
import { IdentifyDialog, type Target } from '../components/MetaDialogs'
import { Modal, Spinner } from '../components/Modal'
import { PeopleFound } from '../components/PeopleEditor'
import { FIELDS_OF } from '../fields'
import { t, tn } from '../i18n'
import { Card, Page, Toggle, useFlash, type AdminLibrary } from './ui'

// The entries of a library that need somebody: those no source knows, those that look like another book, and tools for several at once.

interface Row { type: 'series' | 'item'; id: number; seriesId: number; title: string; file: string; people: string | null; also: string | null; found: boolean; cover: string | null; blurhash: string | null; custom: boolean; year: number | null }
type What = 'unknown' | 'doubtful' | 'nobody' | 'nocover' | 'hand'
interface Found { counts: Record<What, number>; total: number; all: number; items: Row[] }
const TABS: [What, string, string][] = [
  ['unknown', 'Non identifiés', 'Aucune source ne les a reconnus.'], ['doubtful', 'Peut-être faux', 'Le titre trouvé ne ressemble pas à celui du fichier.'], ['nobody', 'Sans auteur', 'Personne n\'est écrit dessus.'],
  ['nocover', 'Sans couverture', 'Il n\'y a pas d\'image.'], ['hand', 'Corrigés à la main', 'Les scans et les sources n\'y touchent pas.'],
]
const STEP = 60

export function AdminReview() {
  const { id } = useParams({ strict: false }) as { id: string }
  const qc = useQueryClient()
  const { flash, node } = useFlash()
  const lib = useQuery({ queryKey: ['admin', 'libraries'], queryFn: () => api.get<AdminLibrary[]>('api/admin/libraries') }).data?.find(l => l.id === Number(id))
  const [what, setWhat] = useState<What>('unknown')
  const [page, setPage] = useState(0)
  const [picked, setPicked] = useState<Map<string, Row>>(new Map())
  const [target, setTarget] = useState<Target | null>(null)
  const [dialog, setDialog] = useState<null | 'fields' | 'person' | 'all'>(null)
  const q = useQuery<Found>({ queryKey: ['admin', 'review', id, what, page], queryFn: () => api.get(`api/admin/libraries/${id}/metadata/review?what=${what}&offset=${page * STEP}&limit=${STEP}`), placeholderData: keepPreviousData })
  // The first thing to look at is what there is.
  const [looked, setLooked] = useState(false)
  useEffect(() => { if (q.data && !looked) { setLooked(true); if (q.data.counts.unknown === 0) { const first = TABS.find(([k]) => k !== 'hand' && q.data.counts[k] > 0); if (first) setWhat(first[0]) } } }, [q.data, looked])
  const reload = () => { setPicked(new Map()); for (const k of [['admin', 'review'], ['series'], ['item'], ['shelves'], ['series-list'], ['home'], ['person'], ['people'], ['group']]) void qc.invalidateQueries({ queryKey: k }) }
  const key = (r: Row) => `${r.type}${r.id}`
  const flip = (r: Row) => setPicked(m => { const n = new Map(m); if (n.has(key(r))) n.delete(key(r)); else n.set(key(r), r); return n })
  const list = q.data?.items ?? [], every = list.length > 0 && list.every(r => picked.has(key(r)))
  const among = { items: [...picked.values()].filter(r => r.type === 'item').map(r => r.id), series: [...picked.values()].filter(r => r.type === 'series').map(r => r.id) }
  const open = async (r: Row) => {
    try { setTarget(r.type === 'item' ? { type: 'item', data: await api.get<ItemDetail>(`api/items/${r.id}`) } : { type: 'series', data: await api.get<SeriesDetail>(`api/series/${r.id}`) }) }
    catch (e) { flash(e instanceof ApiError ? e.message : t('Erreur'), 'error') }
  }
  const again = async () => {
    try { const n = await api.post<Touched>('api/admin/metadata/bulk', { among, do: 'look', fields: [], sure: true }); setPicked(new Map()); flash(t('{what} : les sources sont interrogées, les fiches arrivent une à une.', { what: said(n) })) }
    catch (e) { flash(e instanceof ApiError ? e.message : t('Erreur'), 'error') }
  }
  const tab = TABS.find(([k]) => k === what)!
  return (
    <Page title={t('Fiches de « {name} »', { name: lib?.name ?? '…' })} subtitle={t('Ce qui manque, ce qui a l\'air faux, et de quoi corriger plusieurs fiches à la fois.')}
      actions={<><Link to="/admin/libraries" className="btn btn-ghost"><ArrowLeft size={16} className="flip" />{t('Bibliothèques')}</Link><button className="btn btn-ghost" onClick={() => setDialog('all')}><Eraser size={16} />{t('Toute la bibliothèque…')}</button></>}>
      <div className="segments mb-4" role="tablist">
        {TABS.map(([k, name]) => <button key={k} role="tab" aria-selected={what === k} onClick={() => { setWhat(k); setPage(0) }}>{t(name)}<small className="tabular-nums opacity-70">{q.data?.counts[k] ?? ''}</small></button>)}
      </div>
      <Card>
        {!q.data ? <Spinner /> : q.data.total === 0 ? <p className="flex items-center justify-center gap-3 py-12 text-dim"><Check size={20} className="text-accent" />{t('Rien ici.')}</p> : <>
          <div className="mb-3 flex flex-wrap items-center gap-3">
            <button type="button" role="checkbox" aria-checked={every} className="flex items-center gap-3 font-semibold" onClick={() => setPicked(m => { const n = new Map(m); for (const r of list) if (every) n.delete(key(r)); else n.set(key(r), r); return n })}><Tick on={every} />{every ? t('Aucun') : t('Tout cocher')}</button>
            <span className="text-sm text-dim">{t(tab[2])}</span>
          </div>
          <ul className="divide-y divide-[var(--hair)]">
            {list.map(r => (
              <li key={key(r)} className="flex items-center gap-3 py-2.5">
                <button type="button" role="checkbox" aria-checked={picked.has(key(r))} aria-label={r.title} onClick={() => flip(r)}><Tick on={picked.has(key(r))} /></button>
                <span className={`shrink-0 overflow-hidden rounded bg-well ${lib && isSquare(lib.kind) ? 'h-12 w-12' : 'h-14 w-10'}`}><Img k={r.cover} hash={r.blurhash} width={200} className="h-full w-full" /></span>
                <div className="min-w-0 flex-1">
                  <Link to={r.type === 'series' ? '/series/$id' : '/item/$id'} params={{ id: String(r.id) }} className="block truncate font-semibold hover:text-accent">{r.title}</Link>
                  <div className="truncate text-sm text-dim">{[r.people, r.year].filter(Boolean).join(', ') || t('Auteur inconnu')}</div>
                  {r.file !== r.title && <div className="truncate font-mono text-xs text-dim" title={r.file} dir="ltr">{r.file}</div>}
                </div>
                <button className="btn btn-ghost h-9 shrink-0 text-sm" onClick={() => void open(r)}><Wand2 size={15} /><span className="max-sm:hidden">{t('Identifier')}</span></button>
              </li>
            ))}
          </ul>
          {q.data.total > STEP && (
            <div className="mt-5 flex items-center justify-center gap-4">
              <button className="btn btn-ghost" disabled={page === 0} onClick={() => setPage(n => n - 1)}>{t('Précédent')}</button>
              <span className="tabular-nums text-dim">{page + 1} / {Math.ceil(q.data.total / STEP)}</span>
              <button className="btn btn-ghost" disabled={(page + 1) * STEP >= q.data.total} onClick={() => setPage(n => n + 1)}>{t('Suivant')}</button>
            </div>
          )}
        </>}
      </Card>
      {picked.size > 0 && (
        <div className="save-bar">
          <span className="me-auto">{tn('{n} fiche cochée', '{n} fiches cochées', picked.size)}</span>
          <button className="btn btn-ghost" onClick={() => setDialog('person')}><UserRoundPen size={16} />{t('Une personne…')}</button>
          <button className="btn btn-ghost" onClick={() => setDialog('fields')}><RotateCcw size={16} />{t('Vider des champs…')}</button>
          <button className="btn btn-primary" onClick={() => void again()}><RefreshCw size={16} />{t('Chercher de nouveau')}</button>
        </div>
      )}
      {dialog && lib && <BulkDialog kind={lib.kind} mode={dialog} library={{ id: Number(id), name: lib.name }} among={among} onClose={() => setDialog(null)} onDone={n => { setDialog(null); reload(); flash(t('Fait : {what}.', { what: said(n) })) }} />}
      {target && <IdentifyDialog target={target} onClose={() => setTarget(null)} onApplied={() => { reload(); flash(t('Identifié.')) }} />}
      {node}
    </Page>
  )
}
const Tick = ({ on }: { on: boolean }) => <span className={`grid h-5 w-5 shrink-0 place-items-center rounded-md border ${on ? 'border-accent bg-accent text-on-accent' : 'border-[var(--hair-strong)]'}`}>{on && <Check size={14} strokeWidth={3} />}</span>

/** Several entries at once, or the whole library: what it touches is said first, and a whole library asks for its name. */
function BulkDialog({ kind, mode, library, among, onClose, onDone }: { kind: AdminLibrary['kind']; mode: 'fields' | 'person' | 'all'; library: { id: number; name: string }; among: { items: number[]; series: number[] }; onClose: () => void; onDone: (n: Touched) => void }) {
  const [what, setWhat] = useState<'fields' | 'person'>(mode === 'person' ? 'person' : 'fields')
  const [act, setAct] = useState<'remove' | 'replace' | 'add'>('replace')
  const [fields, setFields] = useState<string[]>([])
  const [name, setName] = useState(''), [by, setBy] = useState('')
  const [part, setPart] = useState('authors')
  const [hand, setHand] = useState(false), [look, setLook] = useState(true)
  const [typed, setTyped] = useState('')
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<string | null>(null)
  const whole = mode === 'all'
  const body = what === 'fields' ? { do: 'forget', fields, hand, look } : { do: act, fields: [part], ...(act === 'add' ? { by: by.trim() } : { name: name.trim(), by: act === 'replace' ? by.trim() : null }) }
  const ready = what === 'fields' ? fields.length > 0 : (act === 'add' || name.trim().length > 1) && (act === 'remove' || by.trim().length > 1)
  const ask = { among: whole ? { library: library.id } : among, ...body }
  const n = useQuery({ queryKey: ['admin', 'bulk', JSON.stringify(ask)], queryFn: () => api.post<Touched>('api/admin/metadata/bulk', { ...ask, sure: false }), enabled: ready, gcTime: 0, staleTime: 0 })
  const each = MetadataPerItem(kind) ? 'item' : 'series'
  const run = async () => {
    setBusy(true); setError(null)
    try { onDone(await api.post<Touched>('api/admin/metadata/bulk', { ...ask, sure: true, confirm: whole ? typed : null })) } catch (e) { setError(e instanceof ApiError ? e.message : t('Erreur')); setBusy(false) }
  }
  const right = !whole || typed.trim().toLowerCase() === library.name.trim().toLowerCase()
  const parts: [string, string][] = [['authors', t('Auteurs')], ['artists', t('Artistes')], ...(kind === 'audiobook' ? [['narrators', t('Narrateurs')] as [string, string]] : []), ...(kind === 'comic' || kind === 'manga' ? [['studios', t('Studios')] as [string, string]] : [])]
  return (
    <Modal title={whole ? t('Toute la bibliothèque « {name} »', { name: library.name }) : what === 'fields' ? t('Vider des champs') : t('Une personne sur plusieurs fiches')} onClose={onClose} footer={<>
      <button className="btn btn-ghost" onClick={onClose}>{t('Annuler')}</button>
      <button className={`btn ${what === 'fields' || act === 'remove' ? 'btn-danger' : 'btn-primary'}`} disabled={!ready || busy || !right || !n.data || n.data.series + n.data.books === 0} onClick={() => void run()}>{busy ? '…' : t('Faire')}</button></>}>
      {whole && <div className="segments mb-5" role="tablist"><button role="tab" aria-selected={what === 'fields'} onClick={() => setWhat('fields')}>{t('Vider des champs')}</button><button role="tab" aria-selected={what === 'person'} onClick={() => setWhat('person')}>{t('Une personne')}</button></div>}
      {what === 'fields' ? <>
        <FieldPick fields={FIELDS_OF(each, kind)} value={fields} onChange={setFields} />
        <div className="mt-4"><Toggle checked={hand} onChange={setHand} label={t('Aussi ce qui a été écrit à la main')} help={t('Sinon, les champs au cadenas fermé sont gardés.')} /><Toggle checked={look} onChange={setLook} label={t('Chercher de nouveau ensuite')} /></div>
      </> : (
        <div className="space-y-4">
          <div className="flex flex-wrap gap-2">{([['replace', t('Remplacer')], ['remove', t('Retirer')], ['add', t('Ajouter')]] as const).map(([k, l]) => <button key={k} type="button" className={`chip h-9 px-4 ${act === k ? 'chip-accent' : ''}`} aria-pressed={act === k} onClick={() => setAct(k)}>{l}</button>)}</div>
          <div><label className="label" htmlFor="bk-part">{t('Parmi les')}</label><select id="bk-part" className="input" value={part} onChange={e => setPart(e.target.value)}>{parts.map(([k, l]) => <option key={k} value={k}>{l}</option>)}</select></div>
          {act !== 'add' && <NameField id="bk-name" label={act === 'replace' ? t('Ce nom') : t('Qui ?')} value={name} set={setName} />}
          {act !== 'remove' && <NameField id="bk-by" label={act === 'replace' ? t('Devient') : t('Qui ?')} value={by} set={setBy} />}
        </div>
      )}
      <p className="mt-5 min-h-6 font-semibold" aria-live="polite">{ready ? n.isFetching ? t('Calcul…') : n.data && <>{said(n.data)}{n.data.kept > 0 && <span className="ms-2 font-normal text-dim">{tn('{n} gardé, écrit à la main', '{n} gardés, écrits à la main', n.data.kept)}</span>}</> : '\u00a0'}</p>
      {ready && n.data && n.data.names.length > 0 && <p className="mt-1 line-clamp-2 text-sm text-dim">{n.data.names.join(', ')}</p>}
      {whole && <div className="mt-5 rounded-xl bg-well p-4"><label className="flex items-start gap-2 text-[.95rem]" htmlFor="bk-sure"><TriangleAlert size={18} className="mt-0.5 shrink-0 text-amber-300" />{t('Écrivez « {name} » pour confirmer. Cela touche toute la bibliothèque.', { name: library.name })}</label><input id="bk-sure" className="input mt-3" value={typed} onChange={e => setTyped(e.target.value)} autoComplete="off" /></div>}
      <p className="mt-4 text-sm text-dim">{t('Les lectures en cours sont gardées, et aucun fichier n\'est touché.')}</p>
      {error && <p className="mt-3 text-sm text-red-400">{error}</p>}
    </Modal>
  )
}
/** Books, audiobooks and episodes have each their own entry; a comic or a manga has that of its series. */
const MetadataPerItem = (kind: AdminLibrary['kind']) => kind === 'book' || kind === 'audiobook' || kind === 'podcast'

function NameField({ id, label, value, set }: { id: string; label: string; value: string; set: (v: string) => void }) {
  const [typing, setTyping] = useState(false)
  return <div><label className="label" htmlFor={id}>{label}</label><input id={id} className="input" value={value} onChange={e => { set(e.target.value); setTyping(true) }} placeholder={t('Chercher ou écrire un nom…')} autoComplete="off" />{typing && <PeopleFound q={value} online={false} onPick={p => { set(p.name); setTyping(false) }} />}</div>
}

export const ReviewButton = ({ id }: { id: number }): ReactNode => <Link to="/admin/review/$id" params={{ id: String(id) }} className="btn btn-ghost h-9"><ClipboardCheck size={16} />{t('Fiches')}</Link>
