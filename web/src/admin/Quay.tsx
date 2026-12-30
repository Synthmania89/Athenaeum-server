// The quay: what came in, by a page or by a folder, waits here for somebody to look at it and put it on its shelf.
import { useQuery, useQueryClient } from '@tanstack/react-query'
import { Link } from '@tanstack/react-router'
import { Anchor, BookCheck, FolderInput, Headphones, Trash2 } from 'lucide-react'
import { useEffect, useState } from 'react'
import { api, ApiError, type Category, type LibraryKind } from '../api'
import { AddBooks } from '../components/AddBooks'
import { kindIcon } from '../components/Layout'
import { Confirm, Spinner } from '../components/Modal'
import { t, tn } from '../i18n'
import { weigh } from '../size'
import { ago, Card, Page, useFlash } from './ui'

interface Cargo { kind: LibraryKind; title: string | null; author: string | null; series: string | null; number: number | null; year: number | null; narrator: string | null; files: number; same: number | null; sameTitle: string | null }
interface Arrival { id: number; file: string; size: number; at: string; by: string | null; state: string; went: string | null; error: string | null; about: Cargo }
interface Shelf { id: number; name: string; kind: LibraryKind; category: Category | null; roots: string[]; model: string }
interface QuayData { folder: string | null; wrong: string | null; waiting: Arrival[]; done: Arrival[]; libraries: Shelf[] }

export function AdminQuay() {
  const qc = useQueryClient(), { flash, node } = useFlash(), { data } = useQuery({ queryKey: ['quay'], queryFn: () => api.get<QuayData>('api/admin/quay'), refetchInterval: 20_000 }), again = () => void qc.invalidateQueries({ queryKey: ['quay'] })
  return (
    <Page title={t('Le quai')} subtitle={t('Les livres qui arrivent attendent ici. Vérifiez ce qu\'ils sont, et chacun va à sa place dans la bibliothèque.')}>
      <Card><AddBooks onDone={again} big />{data?.folder && <p className="mt-4 text-sm text-dim">{t('Vous pouvez aussi les déposer dans ce dossier :')} <code dir="ltr" className="[overflow-wrap:anywhere]">{data.folder}</code></p>}{data?.wrong && <p className="mt-3 text-sm text-red-400">{data.wrong}</p>}</Card>
      {!data ? <Spinner /> : data.waiting.length === 0 ? <p className="flex flex-col items-center gap-3 py-10 text-center text-dim"><Anchor size={30} className="text-accent" />{t('Le quai est vide.')}</p> : data.waiting.map(a => <Waiting key={a.id} a={a} shelves={data.libraries} flash={flash} onDone={again} />)}
      {data && data.done.length > 0 && <Card title={t('Déjà rangés')}><ul className="divide-y divide-line">{data.done.map(a => <li key={a.id} className="flex items-center gap-3 py-2.5"><BookCheck size={18} className={a.state === 'placed' ? 'text-accent' : 'text-dim'} /><span className="min-w-0 flex-1"><span className="line-clamp-1 font-medium">{a.about.title ?? a.file}</span><span dir="ltr" className="line-clamp-1 text-start text-sm text-dim">{a.state === 'placed' ? a.went : t('Refusé')}</span></span><span className="shrink-0 text-sm text-dim">{ago(a.at)}</span></li>)}</ul></Card>}
      {node}
    </Page>
  )
}

function Waiting({ a, shelves, flash, onDone }: { a: Arrival; shelves: Shelf[]; flash: (s: string, tone?: 'ok' | 'error') => void; onDone: () => void }) {
  const drawn = a.about.kind === 'comic' || a.about.kind === 'manga', fits = shelves.filter(s => drawn ? s.kind === 'comic' || s.kind === 'manga' : s.kind === a.about.kind), list = fits.length ? fits : shelves
  const [v, setV] = useState({ libraryId: list[0]?.id ?? 0, root: 0, title: a.about.title ?? '', author: a.about.author ?? '', series: a.about.series ?? '', number: a.about.number?.toString() ?? '', year: a.about.year?.toString() ?? '', narrator: a.about.narrator ?? '' }), [path, setPath] = useState(''), [own, setOwn] = useState<string | null>(null), [busy, setBusy] = useState(false), [sure, setSure] = useState(false)
  const shelf = shelves.find(s => s.id === v.libraryId), body = { ...v, number: v.number ? Number(v.number.replace(',', '.')) : null, year: v.year ? Number(v.year) : null }
  const key = JSON.stringify(body)
  useEffect(() => { if (!v.libraryId) return; const h = window.setTimeout(() => void api.post<{ path: string }>(`api/admin/quay/${a.id}/try`, body).then(r => setPath(r.path)).catch(() => {}), 250); return () => window.clearTimeout(h) /* eslint-disable-next-line react-hooks/exhaustive-deps */ }, [key])
  const place = async () => { setBusy(true); try { await api.post(`api/admin/quay/${a.id}/place`, { ...body, path: own }); flash(t('Rangé. La bibliothèque le lit.')); onDone() } catch (e) { flash(e instanceof ApiError ? e.message : t('Erreur'), 'error'); setBusy(false) } }
  const refuse = async () => { setSure(false); await api.del(`api/admin/quay/${a.id}`).catch(() => {}); onDone() }
  const field = (k: keyof typeof v, label: string, cls = '') => <label className={`block ${cls}`}><span className="label">{label}</span><input className="input h-10" value={v[k]} onChange={e => { setV({ ...v, [k]: e.target.value }); setOwn(null) }} /></label>
  const Icon = shelf ? kindIcon(shelf.kind, shelf.category) : Headphones
  return (
    <Card><div className="mb-4 flex flex-wrap items-center gap-x-3 gap-y-1"><span className="grid h-11 w-11 shrink-0 place-items-center rounded-xl bg-accent-soft text-accent"><Icon size={20} /></span><div className="min-w-0 flex-1"><h2 className="font-bold [overflow-wrap:anywhere]">{a.file}</h2><p className="text-sm text-dim">{[weigh(a.size), a.about.files > 1 ? tn('{n} fichier', '{n} fichiers', a.about.files) : null, a.by ? t('de {name}', { name: a.by }) : t('trouvé dans le dossier'), ago(a.at)].filter(Boolean).join(', ')}</p></div></div>
      {a.about.same && <p className="mb-4 rounded-xl bg-amber-500/15 px-4 py-2.5 text-sm">{t('Vous l\'avez peut-être déjà :')} <Link to="/item/$id" params={{ id: String(a.about.same) }} className="font-semibold underline">{a.about.sameTitle}</Link></p>}
      <div className="grid gap-3 sm:grid-cols-6">{field('title', t('Titre'), 'sm:col-span-3')}{field('author', t('Auteur'), 'sm:col-span-3')}{field('series', t('Série'), 'sm:col-span-3')}{field('number', t('Numéro'))}{field('year', t('Année'))}
        <label className="block"><span className="label">{t('Bibliothèque')}</span><select className="input h-10" value={v.libraryId} onChange={e => { setV({ ...v, libraryId: Number(e.target.value), root: 0 }); setOwn(null) }}>{shelves.map(s => <option key={s.id} value={s.id}>{s.name}</option>)}</select></label></div>
      {(shelf?.roots.length ?? 0) > 1 && <select className="input mt-3 h-10" aria-label={t('Dossier')} value={v.root} onChange={e => setV({ ...v, root: Number(e.target.value) })}>{shelf!.roots.map((r, i) => <option key={r} value={i}>{r}</option>)}</select>}
      <label className="mt-4 block"><span className="label">{t('Il ira ici')}</span><input className="input h-10 font-mono text-sm" dir="ltr" value={own ?? path} onChange={e => setOwn(e.target.value)} /></label>
      <div className="mt-4 flex flex-wrap gap-2"><button className="btn btn-primary" disabled={busy || !(own ?? path)} onClick={() => void place()}><FolderInput size={17} />{t('Ranger')}</button><button className="btn btn-ghost" onClick={() => setSure(true)}><Trash2 size={16} />{t('Refuser')}</button></div>
      {sure && <Confirm title={t('Refuser « {name} » ?', { name: a.file })} text={t('Ce fichier est effacé du quai. Vos bibliothèques ne changent pas.')} yes={t('Refuser')} onYes={() => void refuse()} onClose={() => setSure(false)} />}
    </Card>
  )
}
