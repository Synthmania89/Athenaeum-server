// The care of the library: how it is, what is there twice, how names are written, the fields of the house, chapters that look wrong, and the files.
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { Link, useNavigate, useRouterState } from '@tanstack/react-router'
import { AudioLines, Check, Copy, FileSearch, FileWarning, FolderPen, Gauge, HardDriveDownload, ImageOff, Merge, Plus, RotateCcw, Scissors, Search, Shapes, Tags, Trash2, Type, Undo2, X, type LucideIcon } from 'lucide-react'
import { useMemo, useState, type ReactNode } from 'react'
import { api, ApiError, formatHours, img, type LibraryKind } from '../api'
import { Chart, Ranks } from '../components/Chart'
import { Confirm, Modal, Spinner } from '../components/Modal'
import { locale, num, t, tn } from '../i18n'
import { weigh } from '../size'
import { Card, Page, Toggle, useFlash, type AdminLibrary } from './ui'

type Flash = ReturnType<typeof useFlash>['flash']
const PARTS: { id: string; name: string; Icon: LucideIcon }[] = [
  { id: 'state', name: 'État', Icon: Gauge }, { id: 'doubles', name: 'En double', Icon: Copy }, { id: 'names', name: 'Noms', Icon: Type }, { id: 'chapters', name: 'Chapitres', Icon: AudioLines }, { id: 'fields', name: 'Mes champs', Icon: Shapes }, { id: 'files', name: 'Fichiers', Icon: FolderPen },
]
const why = (e: unknown) => (e instanceof ApiError ? e.message : t('Erreur'))

export function AdminCare() {
  const hash = useRouterState({ select: s => s.location.hash }), go = useNavigate(), { flash, node } = useFlash(), on = PARTS.find(p => p.id === hash)?.id ?? 'state'
  return (
    <Page title={t('Entretien')} subtitle={t('Garder la bibliothèque propre. Rien n\'est effacé ni renommé sans que vous l\'ayez vu d\'abord.')}>
      <div className="segments mb-6" role="tablist">{PARTS.map(({ id, name, Icon }) => <button key={id} role="tab" aria-selected={on === id} onClick={() => void go({ to: '/admin/care', hash: id, replace: true, resetScroll: false })}><Icon size={16} />{t(name)}</button>)}</div>
      {on === 'state' ? <State /> : on === 'doubles' ? <Doubles flash={flash} /> : on === 'names' ? <NamesPart flash={flash} /> : on === 'chapters' ? <ChaptersPart /> : on === 'fields' ? <Fields flash={flash} /> : <Files flash={flash} />}
      {node}
    </Page>
  )
}

const useLibs = () => useQuery({ queryKey: ['admin', 'libraries'], queryFn: () => api.get<AdminLibrary[]>('api/admin/libraries') }).data ?? []
function PickLibrary({ value, onChange, all = true, kinds }: { value: number | null; onChange: (id: number | null) => void; all?: boolean; kinds?: LibraryKind[] }) {
  const libs = useLibs().filter(l => l.kind !== 'podcast' && (!kinds || kinds.includes(l.kind)))
  return <select className="input h-10 w-auto" aria-label={t('Bibliothèque')} value={value ?? ''} onChange={e => onChange(e.target.value ? Number(e.target.value) : null)}>{all ? <option value="">{t('Toutes les bibliothèques')}</option> : <option value="" disabled>{t('Choisir une bibliothèque')}</option>}{libs.map(l => <option key={l.id} value={l.id}>{l.name}</option>)}</select>
}
const Thumb = ({ k }: { k: string | null }) => k ? <img src={img(k, 200)} alt="" loading="lazy" className="h-14 w-10 shrink-0 rounded object-cover" /> : <span className="grid h-14 w-10 shrink-0 place-items-center rounded bg-well text-dim"><ImageOff size={15} /></span>

// ------------------------------------------------------------------ how it is

interface Stats { books: number; bytes: number; hours: number; pages: number; growth: { month: string; added: number; books: number; bytes: number }[]; formats: { kind: string; format: string; n: number; bytes: number }[]; languages: Record<string, number>; genres: Record<string, number>; decades: { decade: number; n: number }[] | Record<string, number>; authors: Record<string, number>; publishers: Record<string, number>; missing: Record<string, number>; score: number; spread: number[] }
interface Worst { total: number; items: { id: number; seriesId: number; title: string; series: string; authors: string | null; cover: string | null; kind: LibraryKind; score: number; wants: string[] }[] }
const WANT: Record<string, string> = { cover: 'Couverture', summary: 'Résumé', authors: 'Auteur', genres: 'Genres', year: 'Année', language: 'Langue', publisher: 'Éditeur', ids: 'Identifié' }
/** What a filter of the pages calls it. */
const MISSING: Record<string, string> = { authors: 'author', ids: '' }

function State() {
  const [lib, setLib] = useState<number | null>(null), [without, setWithout] = useState<string | null>(null), go = useNavigate(), q = lib ? `?library=${lib}` : ''
  const { data: d } = useQuery({ queryKey: ['care', 'stats', lib], queryFn: () => api.get<Stats>(`api/admin/care/stats${q}`) })
  const worst = useQuery({ queryKey: ['care', 'worst', lib, without], queryFn: () => api.get<Worst>(`api/admin/care/worst?limit=24${lib ? `&library=${lib}` : ''}${without ? `&without=${without}` : ''}`) }).data
  if (!d) return <Spinner />
  const find = (search: Record<string, string>) => void go({ to: '/books', search: { ...(lib ? { lib: String(lib) } : {}), ...search } as never })
  const rows = (m: Record<string, number>, key: string) => Object.entries(m).slice(0, 10).map(([name, value]) => ({ name, value, run: () => find({ [key]: name }) }))
  const decades = Array.isArray(d.decades) ? d.decades.map(x => [String(x.decade), x.n] as const) : Object.entries(d.decades)
  const month = (m: string) => new Date(m + '-15').toLocaleDateString(locale(), { month: 'short', year: '2-digit' })
  return <>
    <div className="mb-5 flex flex-wrap items-center justify-between gap-4"><PickLibrary value={lib} onChange={setLib} />
      <dl className="flex flex-wrap gap-x-8 gap-y-2">{([[tn('livre', 'livres', d.books), num(d.books)], [t('sur le disque'), weigh(d.bytes)], [t('heures à écouter'), num(d.hours)], [t('pages'), num(d.pages)]] as const).map(([k, v]) => <div key={k} className="flex flex-col-reverse"><dt className="text-sm text-dim">{k}</dt><dd className="text-xl font-bold tabular-nums">{v}</dd></div>)}</dl></div>
    <div className="grid items-start gap-5 xl:grid-cols-[minmax(0,5fr)_minmax(0,7fr)]">
      <Card title={t('Les fiches')}>
        <div className="mb-4 flex items-center gap-4"><span className="text-5xl font-bold tabular-nums tracking-tight">{num(d.score)}</span><p className="text-sm leading-snug text-dim">{t('sur 100 en moyenne. Une fiche complète a une couverture, un résumé, un auteur, des genres, une année, une langue et un éditeur.')}</p></div>
        <ul className="space-y-1">{Object.entries(WANT).filter(([k]) => d.missing[k] !== undefined).map(([k, name]) => { const n = d.missing[k], part = d.books ? 1 - n / d.books : 1; return (
          <li key={k}><button className={`care-row ${without === k ? 'care-row-on' : ''}`} aria-pressed={without === k} onClick={() => setWithout(without === k ? null : k)}><span className="w-24 shrink-0 text-start">{t(name)}</span><i><b style={{ width: `${part * 100}%` }} /></i><span className="w-24 shrink-0 text-end text-sm tabular-nums text-dim">{n ? t('{n} sans', { n: num(n) }) : t('tous')}</span></button></li>) })}</ul>
      </Card>
      <Card title={without ? t('Sans : {what}', { what: t(WANT[without]).toLowerCase() }) : t('Par où commencer')} actions={without && MISSING[without] !== '' && <button className="btn btn-ghost h-9 px-3.5 text-sm" onClick={() => find({ missing: MISSING[without] ?? without })}><Search size={15} />{t('Dans Explorer')}</button>}>
        {!worst ? <Spinner /> : worst.items.length === 0 ? <p className="flex items-center gap-2 text-dim"><Check size={18} className="text-accent" />{t('Rien à faire ici.')}</p> : <>
          <p className="-mt-3 mb-3 text-sm text-dim">{tn('{n} fiche. Les livres les plus ouverts d\'abord.', '{n} fiches. Les livres les plus ouverts d\'abord.', worst.total)}</p>
          <ul className="grid gap-x-5 sm:grid-cols-2">{worst.items.map(i => <li key={i.id}><Link to="/item/$id" params={{ id: String(i.id) }} className="flex items-center gap-3 rounded-lg px-1.5 py-1.5 hover:bg-fg/5"><Thumb k={i.cover} /><span className="min-w-0 flex-1"><b className="line-clamp-1 font-semibold">{i.title}</b><span className="line-clamp-1 text-sm text-dim">{t('manque : {what}', { what: i.wants.map(w => t(WANT[w] ?? w).toLowerCase()).join(', ') })}</span></span><span className="score" style={{ '--v': i.score } as React.CSSProperties}>{i.score}</span></Link></li>)}</ul></>}
      </Card>
    </div>
    {d.growth.length > 1 && <Card title={t('Comment elle grandit')}><Chart kind="lines" labels={d.growth.map(g => month(g.month))} format={weigh} unit={1024} height={200} title={t('Poids sur le disque')} series={[{ name: t('Poids'), values: d.growth.map(g => g.bytes) }]} /></Card>}
    <div className="grid items-start gap-5 lg:grid-cols-2">
      <Card title={t('Genres')}><Ranks rows={rows(d.genres, 'genre')} /></Card><Card title={t('Auteurs')}><Ranks rows={rows(d.authors, 'author')} /></Card>
      <Card title={t('Formats')}><Ranks rows={d.formats.slice(0, 10).map(f => ({ name: f.format.toUpperCase(), note: tn('{n} livre', '{n} livres', f.n), value: f.bytes, run: f.format === 'images' || f.format === 'audio' ? undefined : () => find({ format: f.format }) }))} format={weigh} /></Card>
      <Card title={t('Années de parution')}><Chart kind="bars" labels={decades.map(([k]) => k)} height={210} title={t('Années de parution')} series={[{ name: t('Livres'), values: decades.map(([, n]) => n) }]} /></Card>
      <Card title={t('Langues')}><Ranks rows={Object.entries(d.languages).map(([name, value]) => ({ name, value }))} /></Card><Card title={t('Éditeurs')}><Ranks rows={rows(d.publishers, 'publisher')} /></Card>
    </div>
  </>
}

// ------------------------------------------------------------------ twice

interface Twin { id: number; seriesId: number; title: string; library: string; authors: string | null; language: string | null; cover: string | null; size: number; file: string; folder: string; readers: number; pages: number; duration?: number; kind: LibraryKind }
interface Double { why: 'file' | 'isbn' | 'work' | 'title'; title: string; regain: number; items: Twin[] }
const WHY: Record<Double['why'], string> = { file: 'Le même fichier', isbn: 'Le même ISBN', work: 'Le même livre', title: 'Le même titre' }

function Doubles({ flash }: { flash: Flash }) {
  const qc = useQueryClient(), { data } = useQuery({ queryKey: ['care', 'doubles'], queryFn: () => api.get<Double[]>('api/admin/care/doubles') }), [asked, setAsked] = useState<{ keep: Twin; others: Twin[] } | null>(null), [only, setOnly] = useState<Double['why'] | null>(null)
  if (!data) return <Spinner label={t('On compare les livres…')} />
  if (!data.length) return <Card><p className="flex items-center gap-2 text-dim"><Check size={18} className="text-accent" />{t('Aucun double.')}</p></Card>
  const merge = async () => { const a = asked!; setAsked(null); try { await api.post('api/admin/care/merge', { keep: a.keep.id, others: a.others.map(o => o.id) }); flash(t('La lecture de chacun est réunie.')); void qc.invalidateQueries({ queryKey: ['care'] }) } catch (e) { flash(why(e), 'error') } }
  const kinds = [...new Set(data.map(d => d.why))], shown = data.filter(d => !only || d.why === only).slice(0, 120)
  return <>
    <div className="mb-4 flex flex-wrap items-center gap-2"><p className="me-auto text-dim">{t('{n} à regagner sur le disque, au plus.', { n: weigh(data.reduce((a, d) => a + d.regain, 0)) })}</p>{kinds.length > 1 && [null, ...kinds].map(k => <button key={k ?? 'all'} className={`chip h-9 px-3 ${only === k ? 'chip-accent' : ''}`} aria-pressed={only === k} onClick={() => setOnly(k)}>{k ? t(WHY[k]) : t('Tous')}</button>)}</div>
    {shown.map((d, n) => (
      <Card key={d.items[0].id}><div className="-mt-1 mb-3 flex flex-wrap items-baseline justify-between gap-2"><h2 className="text-lg font-bold">{d.title}</h2><span className="text-sm text-dim">{t(WHY[d.why])}</span></div>
        <ul className="divide-y divide-line">{d.items.map((i, k) => (
          <li key={i.id} className="flex flex-wrap items-center gap-x-4 gap-y-2 py-3 first:pt-0 last:pb-0"><Thumb k={i.cover} />
            <div className="min-w-0 flex-[1_1_16rem]"><Link to="/item/$id" params={{ id: String(i.id) }} className="font-semibold hover:text-accent">{i.file}</Link><p dir="ltr" className="text-start text-sm text-dim [overflow-wrap:anywhere]">{i.folder}</p>
              <p className="text-sm text-dim">{[i.library, weigh(i.size), i.pages ? tn('{n} page', '{n} pages', i.pages) : null, i.readers ? tn('ouvert par {n} personne', 'ouvert par {n} personnes', i.readers) : null].filter(Boolean).join(', ')}</p></div>
            {k === 0 && <span className="chip chip-accent">{t('Le meilleur')}</span>}
            <button className="btn btn-ghost h-9 px-3.5 text-sm" title={t('Les places, les notes et les listes de tous vont à celui-ci')} onClick={() => setAsked({ keep: i, others: d.items.filter(o => o.id !== i.id) })}><Merge size={15} />{t('Garder celui-ci')}</button></li>))}</ul></Card>))}
    {asked && <Confirm title={t('Réunir la lecture sur « {name} » ?', { name: asked.keep.file })} text={t('Les places, les lectures, les notes, les passages et les listes de tout le monde vont à ce livre. Les autres fichiers restent sur le disque : supprimez-les ensuite depuis leur page si vous voulez.')} yes={t('Réunir')} onYes={() => void merge()} onClose={() => setAsked(null)} />}
  </>
}

// ------------------------------------------------------------------ names

const FIELDS: [string, string][] = [['people', 'Personnes'], ['genres', 'Genres'], ['tags', 'Mots-clés'], ['publisher', 'Éditeurs']]
interface Named { names: { name: string; books: number }[]; rules: { field: string; from: string; to: string[] }[] }
/** "J.R.R. Tolkien" and "Tolkien, J. R. R." have the same letters: worth a look. */
const letters = (s: string) => s.normalize('NFD').replace(/[^\p{L}\p{N}]/gu, '').toLowerCase().split('').sort().join('')

function NamesPart({ flash }: { flash: Flash }) {
  const qc = useQueryClient(), [field, setField] = useState('people'), [q, setQ] = useState(''), [on, setOn] = useState<string[]>([]), [ask, setAsk] = useState<'one' | 'split' | 'never' | null>(null), [to, setTo] = useState(''), [most, setMost] = useState(80)
  const { data } = useQuery({ queryKey: ['care', 'names', field], queryFn: () => api.get<Named>(`api/admin/care/names/${field}`) })
  const alike = useMemo(() => { const by = new Map<string, string[]>(); for (const n of data?.names ?? []) { const k = letters(n.name); if (k.length > 3) by.set(k, [...(by.get(k) ?? []), n.name]) } return [...by.values()].filter(g => g.length > 1).slice(0, 12) }, [data])
  if (!data) return <Spinner />
  const change = async (from: string[], into: string[]) => { try { const r = await api.post<{ changed: number }>('api/admin/care/names', { field, from, to: into }); flash(tn('{n} fiche changée.', '{n} fiches changées.', r.changed)); setOn([]); setAsk(null); void qc.invalidateQueries({ queryKey: ['care'] }) } catch (e) { flash(why(e), 'error') } }
  const forget = async (from: string) => { await api.del(`api/admin/care/names?field=${field}&from=${encodeURIComponent(from)}`); void qc.invalidateQueries({ queryKey: ['care', 'names'] }) }
  const low = q.trim().toLowerCase(), list = data.names.filter(n => !low || n.name.toLowerCase().includes(low)), pick = (n: string) => setOn(o => o.includes(n) ? o.filter(x => x !== n) : [...o, n])
  return <>
    <div className="mb-4 flex flex-wrap gap-3"><div className="segments" role="tablist">{FIELDS.map(([k, n]) => <button key={k} role="tab" aria-selected={field === k} onClick={() => { setField(k); setOn([]); setMost(80) }}>{t(n)}</button>)}</div><input className="input h-11 max-w-xs flex-1" type="search" placeholder={t('Chercher')} aria-label={t('Chercher')} value={q} onChange={e => setQ(e.target.value)} /></div>
    {alike.length > 0 && !low && <Card title={t('Peut-être les mêmes')}><ul className="space-y-2">{alike.map(g => <li key={g.join()} className="flex flex-wrap items-center gap-2">{g.map(n => <button key={n} className="chip h-9 px-3" title={t('Tout écrire ainsi')} onClick={() => void change(g.filter(x => x !== n), [n])}><Check size={14} />{n}</button>)}</li>)}</ul><p className="mt-3 text-sm text-dim">{t('Touchez le nom à garder.')}</p></Card>}
    <Card><p className="-mt-1 mb-4 max-w-3xl text-sm text-dim">{t('Choisissez un ou plusieurs noms. Ce que vous décidez est retenu : les prochains livres suivront.')}</p>
      <div className="flex flex-wrap gap-2">{list.slice(0, most).map(n => <button key={n.name} className={`chip h-9 px-3 ${on.includes(n.name) ? 'chip-accent' : ''}`} aria-pressed={on.includes(n.name)} onClick={() => pick(n.name)}>{on.includes(n.name) && <Check size={14} />}{n.name}<span className="tabular-nums text-dim">{num(n.books)}</span></button>)}{list.length === 0 && <p className="text-dim">{t('Aucun nom.')}</p>}</div>
      {list.length > most && <button className="btn btn-ghost mt-4" onClick={() => setMost(m => m + 200)}>{t('Voir plus')}</button>}</Card>
    {data.rules.length > 0 && <Card title={t('Ce qui est retenu')}><ul className="divide-y divide-line">{data.rules.map(r => <li key={r.from} className="flex items-center gap-3 py-2"><span className="min-w-0 flex-1"><b className="font-semibold">{r.from}</b> <span className="text-dim">{r.to.length ? t('devient {names}', { names: r.to.join(', ') }) : t('n\'est jamais pris')}</span></span><button className="btn btn-icon h-9 w-9 hover:bg-fg/10" title={t('Oublier')} aria-label={t('Oublier')} onClick={() => void forget(r.from)}><X size={16} /></button></li>)}</ul></Card>}
    {on.length > 0 && <div className="pick-bar" role="toolbar"><b className="tabular-nums">{num(on.length)}</b><button className="btn btn-primary h-10" onClick={() => { setTo(on[0]); setAsk('one') }}>{on.length > 1 ? <Merge size={16} /> : <Type size={16} />}{on.length > 1 ? t('Réunir') : t('Renommer')}</button>{on.length === 1 && <button className="btn btn-ghost h-10" onClick={() => { setTo(on[0]); setAsk('split') }}><Scissors size={16} />{t('Séparer')}</button>}<button className="btn btn-ghost h-10" onClick={() => setAsk('never')}><Trash2 size={16} />{t('Ne jamais prendre')}</button><button className="btn btn-icon h-10 w-10 hover:bg-fg/10" aria-label={t('Annuler')} onClick={() => setOn([])}><X size={18} /></button></div>}
    {ask && ask !== 'never' && <Modal title={ask === 'split' ? t('Séparer « {name} »', { name: on[0] }) : on.length > 1 ? t('Réunir {n} noms', { n: on.length }) : t('Renommer « {name} »', { name: on[0] })} onClose={() => setAsk(null)} footer={<><button className="btn btn-ghost" onClick={() => setAsk(null)}>{t('Annuler')}</button><button className="btn btn-primary" disabled={!to.trim()} onClick={() => void change(on.filter(n => n !== to.trim() || ask === 'split'), ask === 'split' ? to.split(',') : [to])}>{t('Enregistrer')}</button></>}>
      <label className="label" htmlFor="to-name">{ask === 'split' ? t('Les vrais noms, avec des virgules') : t('Le bon nom')}</label><input id="to-name" className="input" autoFocus value={to} onChange={e => setTo(e.target.value)} />
      {ask === 'one' && on.length > 1 && <div className="mt-3 flex flex-wrap gap-2">{on.map(n => <button key={n} className="chip h-9 px-3" onClick={() => setTo(n)}>{n}</button>)}</div>}</Modal>}
    {ask === 'never' && <Confirm title={t('Ne jamais prendre {n} nom(s) ?', { n: on.length })} text={t('Ils sont retirés des fiches, et les sources ne les remettront pas : {names}.', { names: on.join(', ') })} yes={t('Retirer')} onYes={() => void change(on, [])} onClose={() => setAsk(null)} />}
  </>
}

// ------------------------------------------------------------------ chapters

const DOUBT: Record<string, string> = { none: 'Aucun chapitre', few: 'Trop peu de chapitres', many: 'Trop de chapitres', long: 'Un chapitre de plus de 3 heures', even: 'Coupé à la montre, pas par l\'auteur', names: 'Des numéros, pas de noms' }
function ChaptersPart() {
  const { data } = useQuery({ queryKey: ['care', 'chapters'], queryFn: () => api.get<{ id: number; title: string; series: string; duration: number; cover: string | null; chapters: number; why: string }[]>('api/admin/care/chapters') })
  if (!data) return <Spinner />
  return <Card title={t('Livres audio aux chapitres douteux')}><p className="-mt-3 mb-4 max-w-3xl text-sm text-dim">{t('Ouvrez-en un pour déplacer ses chapitres en écoutant, ou prendre leurs noms dans le livre.')}</p>
    {data.length === 0 ? <p className="flex items-center gap-2 text-dim"><Check size={18} className="text-accent" />{t('Rien à faire ici.')}</p> : <ul className="grid gap-x-6 md:grid-cols-2">{data.map(i => <li key={i.id}><Link to="/chapters/$id" params={{ id: String(i.id) }} className="flex items-center gap-3 rounded-lg px-1.5 py-1.5 hover:bg-fg/5"><Thumb k={i.cover} /><span className="min-w-0"><b className="line-clamp-1 font-semibold">{i.title}</b><span className="line-clamp-1 text-sm text-dim">{t(DOUBT[i.why] ?? i.why)}, {formatHours(i.duration)}</span></span></Link></li>)}</ul>}</Card>
}

// ------------------------------------------------------------------ the fields of the house

export interface OwnField { key: string; name: string; type: 'text' | 'number' | 'date' | 'yes' | 'choice'; choices?: string[] | null; kinds?: LibraryKind[] | null }
const TYPES: [OwnField['type'], string][] = [['text', 'Texte'], ['choice', 'Choix'], ['yes', 'Oui ou non'], ['date', 'Date'], ['number', 'Nombre']]
const KIND: [LibraryKind, string][] = [['book', 'Livres'], ['audiobook', 'Livres audio'], ['comic', 'BD'], ['manga', 'Mangas'], ['podcast', 'Podcasts']]
function Fields({ flash }: { flash: Flash }) {
  const qc = useQueryClient(), { data } = useQuery({ queryKey: ['fields'], queryFn: () => api.get<OwnField[]>('api/fields') }), [draft, setDraft] = useState<OwnField[] | null>(null), all = draft ?? data
  if (!all) return <Spinner />
  const set = (i: number, c: Partial<OwnField>) => setDraft(all.map((f, k) => k === i ? { ...f, ...c } : f))
  const add = () => { let n = 1; while (all.some(f => f.key === `f${n}`)) n++; setDraft([...all, { key: `f${n}`, name: '', type: 'text' }]) }
  const save = async () => { try { await api.put('api/admin/fields', all.filter(f => f.name.trim())); setDraft(null); await qc.invalidateQueries({ queryKey: ['fields'] }); flash(t('Enregistré.')) } catch (e) { flash(why(e), 'error') } }
  return <Card title={t('Mes champs')} actions={<>{draft && <button className="btn btn-primary h-9" onClick={() => void save()}><Check size={16} />{t('Enregistrer')}</button>}<button className="btn btn-ghost h-9" onClick={add}><Plus size={16} />{t('Ajouter')}</button></>}>
    <p className="-mt-3 mb-4 max-w-3xl text-sm text-dim">{t('Prêté à, étagère, dédicacé, prix d\'achat… Ils apparaissent sur la page de chaque livre, dans la vue tableau, dans les filtres et dans l\'export.')}</p>
    {all.length === 0 ? <button className="btn btn-ghost" onClick={() => setDraft([{ key: 'lent', name: t('Prêté à'), type: 'text' }, { key: 'shelf', name: t('Étagère'), type: 'text' }, { key: 'signed', name: t('Dédicacé'), type: 'yes' }])}><Tags size={16} />{t('Commencer par ces trois : prêté à, étagère, dédicacé')}</button> : <ul className="space-y-3">{all.map((f, i) => (
      <li key={f.key} className="flex flex-wrap items-center gap-2"><input className="input h-10 min-w-0 flex-[1_1_12rem]" placeholder={t('Nom')} aria-label={t('Nom')} value={f.name} onChange={e => set(i, { name: e.target.value })} />
        <select className="input h-10 w-auto" aria-label={t('Type')} value={f.type} onChange={e => set(i, { type: e.target.value as OwnField['type'] })}>{TYPES.map(([k, n]) => <option key={k} value={k}>{t(n)}</option>)}</select>
        {f.type === 'choice' && <input className="input h-10 flex-[1_1_14rem]" placeholder={t('Rouge, Vert, Bleu')} aria-label={t('Les choix, avec des virgules')} defaultValue={(f.choices ?? []).join(', ')} onBlur={e => set(i, { choices: e.target.value.split(',').map(x => x.trim()).filter(Boolean) })} />}
        <select className="input h-10 w-auto" aria-label={t('Pour')} value={f.kinds?.[0] ?? ''} onChange={e => set(i, { kinds: e.target.value ? [e.target.value as LibraryKind] : null })}><option value="">{t('Pour tout')}</option>{KIND.map(([k, n]) => <option key={k} value={k}>{t(n)}</option>)}</select>
        <button className="btn btn-icon h-10 w-10 hover:bg-fg/10" title={t('Retirer')} aria-label={t('Retirer')} onClick={() => setDraft(all.filter((_, k) => k !== i))}><Trash2 size={16} /></button></li>))}</ul>}
  </Card>
}

// ------------------------------------------------------------------ files

interface Checked { books: number; away: { name: string; folders: string[] }[]; gone: Some; dead: Some; covers: Some; left: { n: number; bytes: number } }
interface Some { n: number; some: { id: number; title: string; series: string; file: string }[] }
interface Tools { on: boolean; words: string[]; models: Record<string, { now: string; usual: string }>; batches: { batch: string; at: string; by: string; kind: 'move' | 'write'; files: number; undone: number; errors: number; first: string }[] }
interface Look { root: string; total: number; ready: number; problems: number; seal: string; steps: { itemId: number; title: string; from: string; to: string; problem: string | null; beside: string[] }[] }
interface Inside { total: number; ready: number; some: { itemId: number; title: string; file: string; says: Record<string, string> }[]; others: { ext: string; n: number }[] }

function Files({ flash }: { flash: Flash }) {
  const qc = useQueryClient(), check = useMutation({ mutationFn: () => api.post<Checked>('api/admin/care/check') }), clean = useMutation({ mutationFn: () => api.post<{ files: number; bytes: number }>('api/admin/care/check/clean'), onSuccess: r => { flash(t('{n} de libérés.', { n: weigh(r.bytes) })); check.mutate() } })
  const tools = useQuery({ queryKey: ['care', 'tools'], queryFn: () => api.get<Tools>('api/admin/files') }).data, c = check.data
  const again = () => void qc.invalidateQueries({ queryKey: ['care', 'tools'] })
  const line = (Icon: LucideIcon, n: number, text: string, some?: Some['some']) => n > 0 && <li className="py-3"><p className="flex items-center gap-2.5"><Icon size={18} className="shrink-0 text-accent" />{text}</p>{some && <ul className="mt-1.5 ps-7 text-sm">{some.slice(0, 20).map(i => <li key={i.id} className="py-0.5"><Link to="/item/$id" params={{ id: String(i.id) }} className="hover:text-accent">{i.title}</Link> <span dir="ltr" className="text-dim [overflow-wrap:anywhere]">{i.file}</span></li>)}</ul>}</li>
  return <>
    <Card title={t('Vérifier')} actions={<button className="btn btn-ghost h-9" disabled={check.isPending} onClick={() => check.mutate()}><FileSearch size={16} />{check.isPending ? t('On regarde…') : t('Vérifier maintenant')}</button>}>
      <p className="-mt-3 text-sm text-dim">{t('Fichiers disparus, livres illisibles, couvertures brisées, et ce qui reste dans le cache sans servir.')}</p>
      {c && (c.gone.n + c.dead.n + c.covers.n + c.left.n + c.away.length === 0 ? <p className="mt-4 flex items-center gap-2"><Check size={18} className="text-accent" />{tn('Tout va bien, pour {n} livre.', 'Tout va bien, pour {n} livres.', c.books)}</p> : <ul className="mt-3 divide-y divide-line">
        {c.away.map(a => <li key={a.name} className="py-3"><p className="flex items-center gap-2.5"><HardDriveDownload size={18} className="shrink-0 text-accent" />{t('{name} : un dossier ne répond pas. Ses livres ne sont pas comptés comme disparus.', { name: a.name })}</p></li>)}
        {line(FileWarning, c.gone.n, tn('{n} fichier a disparu. Le prochain scan enlèvera sa fiche.', '{n} fichiers ont disparu. Le prochain scan enlèvera leurs fiches.', c.gone.n), c.gone.some)}{line(FileWarning, c.dead.n, tn('{n} livre ne s\'ouvre pas : son fichier est vide ou abîmé.', '{n} livres ne s\'ouvrent pas : leurs fichiers sont vides ou abîmés.', c.dead.n), c.dead.some)}{line(ImageOff, c.covers.n, tn('{n} couverture manque dans le cache.', '{n} couvertures manquent dans le cache.', c.covers.n), c.covers.some)}
        {c.left.n > 0 && <li className="flex flex-wrap items-center gap-3 py-3"><span className="flex flex-1 items-center gap-2.5"><Trash2 size={18} className="shrink-0 text-accent" />{t('{n} d\'images qui ne servent plus.', { n: weigh(c.left.bytes) })}</span><button className="btn btn-ghost h-9" disabled={clean.isPending} onClick={() => clean.mutate()}>{t('Les enlever')}</button></li>}</ul>)}
    </Card>
    {tools && <Card title={t('Outils qui changent les fichiers')}>
      <Toggle checked={tools.on} onChange={v => void api.put('api/admin/settings', { 'tools.files': String(v) }).then(again)} label={t('Autoriser ces outils')} help={t('Éteints, le serveur ne renomme et n\'écrit jamais rien dans vos fichiers. Allumés, il le fait seulement ici, après un aperçu, et tout peut être annulé.')} />
      {tools.on && <div className="mt-5 grid gap-5 border-t border-line pt-5 lg:grid-cols-2"><Renaming tools={tools} flash={flash} onDone={again} /><Writing flash={flash} onDone={again} /></div>}
      {tools.batches.length > 0 && <><h3 className="label mt-6">{t('Ce qui a été fait')}</h3><ul className="divide-y divide-line">{tools.batches.map(b => <li key={b.batch} className="flex flex-wrap items-center gap-3 py-2.5"><span className="min-w-0 flex-1"><b className="font-semibold">{b.kind === 'move' ? tn('{n} fichier renommé', '{n} fichiers renommés', b.files) : tn('{n} fichier écrit', '{n} fichiers écrits', b.files)}</b><span className="block text-sm text-dim">{new Date(b.at).toLocaleString(locale(), { dateStyle: 'medium', timeStyle: 'short' })}, {b.by}{b.errors > 0 && `, ${tn('{n} erreur', '{n} erreurs', b.errors)}`}</span></span>{b.undone >= b.files - b.errors ? <span className="text-sm text-dim">{t('Annulé')}</span> : <button className="btn btn-ghost h-9 px-3.5 text-sm" onClick={() => void api.post<{ done: number; failed: number }>(`api/admin/files/undo/${b.batch}`).then(r => { flash(r.failed ? t('{n} n\'ont pas pu revenir.', { n: r.failed }) : t('Tout est revenu comme avant.'), r.failed ? 'error' : 'ok'); again() })}><Undo2 size={15} />{t('Annuler')}</button>}</li>)}</ul></>}
    </Card>}
  </>
}

const Tool = ({ Icon, name, text, children }: { Icon: LucideIcon; name: string; text: string; children: ReactNode }) => <section><h3 className="flex items-center gap-2 font-bold"><Icon size={18} className="text-accent" />{name}</h3><p className="mb-3 mt-1 text-sm text-dim">{text}</p>{children}</section>

function Renaming({ tools, flash, onDone }: { tools: Tools; flash: Flash; onDone: () => void }) {
  const libs = useLibs(), [lib, setLib] = useState<number | null>(null), kind = libs.find(l => l.id === lib)?.kind ?? 'book', [model, setModel] = useState<string | null>(null), said = model ?? tools.models[kind]?.now ?? '', [look, setLook] = useState<Look | null>(null), [busy, setBusy] = useState(false)
  const see = async () => { setBusy(true); try { setLook(await api.post<Look>('api/admin/files/names/look', { libraryId: lib, model: said })) } catch (e) { flash(why(e), 'error') } finally { setBusy(false) } }
  const run = async () => { setBusy(true); try { const r = await api.post<{ done: number; failed: number }>('api/admin/files/names/do', { libraryId: lib, model: said, seal: look!.seal }); await api.put('api/admin/settings', { [`names.pattern.${kind}`]: said }); setLook(null); flash(tn('{n} livre renommé.', '{n} livres renommés.', r.done)); onDone() } catch (e) { flash(why(e), 'error') } finally { setBusy(false) } }
  const cut = (p: string) => look && look.root && p.startsWith(look.root) ? p.slice(look.root.length + 1) : p
  return <Tool Icon={FolderPen} name={t('Renommer selon un modèle')} text={t('Ce qui est entre < et > disparaît quand un mot n\'est pas connu.')}>
    <div className="space-y-3"><PickLibrary all={false} value={lib} onChange={v => { setLib(v); setModel(null) }} /><input className="input font-mono text-sm" dir="ltr" aria-label={t('Modèle')} value={said} onChange={e => setModel(e.target.value)} />
      <div className="flex flex-wrap gap-1.5">{tools.words.map(w => <button key={w} className="chip font-mono" onClick={() => setModel(`${said}{${w}}`)}>{`{${w}}`}</button>)}<button className="chip" onClick={() => setModel(tools.models[kind]?.usual ?? '')}><RotateCcw size={13} />{t('D\'origine')}</button></div>
      <button className="btn btn-primary" disabled={!lib || busy} onClick={() => void see()}><FileSearch size={16} />{t('Voir ce qui changerait')}</button></div>
    {look && <Modal wide title={look.total ? tn('{n} livre changerait de nom', '{n} livres changeraient de nom', look.ready) : t('Tout porte déjà le bon nom')} onClose={() => setLook(null)} footer={<><button className="btn btn-ghost" onClick={() => setLook(null)}>{t('Fermer')}</button>{look.ready > 0 && <button className="btn btn-primary" disabled={busy} onClick={() => void run()}>{busy ? t('En cours…') : t('Renommer')}</button>}</>}>
      {look.problems > 0 && <p className="mb-3 flex items-center gap-2 text-sm"><FileWarning size={17} className="text-amber-500" />{tn('{n} livre ne bougera pas.', '{n} livres ne bougeront pas.', look.problems)}</p>}
      <ul className="divide-y divide-line text-sm">{look.steps.map(s => <li key={s.itemId} className="py-2.5" dir="ltr"><p className="text-dim line-through decoration-1 [overflow-wrap:anywhere]">{cut(s.from)}</p><p className="mt-0.5 font-medium [overflow-wrap:anywhere]">{s.problem ? <span className="text-amber-500">{t(s.problem)}</span> : cut(s.to)}{s.beside.length > 0 && <span className="ms-2 text-xs text-dim">+ {s.beside.length}</span>}</p></li>)}</ul></Modal>}
  </Tool>
}

function Writing({ flash, onDone }: { flash: Flash; onDone: () => void }) {
  const [lib, setLib] = useState<number | null>(null), [look, setLook] = useState<Inside | null>(null), [busy, setBusy] = useState(false)
  const see = async () => { setBusy(true); try { setLook(await api.post<Inside>('api/admin/files/inside/look', { libraryId: lib })) } catch (e) { flash(why(e), 'error') } finally { setBusy(false) } }
  const run = async () => { setBusy(true); try { const ids = (await api.get<{ items: { id: number; format: string }[]; total: number }>(`api/find/table?lib=${lib}&limit=300`)), all = [...ids.items]; for (let o = 300; o < Math.min(ids.total, 2000); o += 300) all.push(...(await api.get<{ items: { id: number; format: string }[] }>(`api/find/table?lib=${lib}&limit=300&offset=${o}`)).items); const r = await api.post<{ done: number; failed: number }>('api/admin/files/inside/do', { libraryId: lib, items: all.slice(0, 2000).map(i => i.id) }); setLook(null); flash(tn('{n} livre écrit.', '{n} livres écrits.', r.done)); onDone() } catch (e) { flash(why(e), 'error') } finally { setBusy(false) } }
  return <Tool Icon={HardDriveDownload} name={t('Écrire les fiches dans les fichiers')} text={t('Titre, auteurs, série, genres et résumé, dans les EPUB, les CBZ et les livres audio. Les liseuses qui ont déjà ces livres gardent leur copie.')}>
    <div className="space-y-3"><PickLibrary all={false} value={lib} onChange={setLib} /><button className="btn btn-primary" disabled={!lib || busy} onClick={() => void see()}><FileSearch size={16} />{t('Voir ce qui serait écrit')}</button></div>
    {look && <Modal wide title={tn('{n} livre peut être écrit', '{n} livres peuvent être écrits', look.ready)} onClose={() => setLook(null)} footer={<><button className="btn btn-ghost" onClick={() => setLook(null)}>{t('Fermer')}</button>{look.ready > 0 && <button className="btn btn-primary" disabled={busy} onClick={() => void run()}>{busy ? t('En cours…') : t('Écrire')}</button>}</>}>
      {look.others.length > 0 && <p className="mb-3 text-sm text-dim">{t('Laissés comme ils sont : {what}', { what: look.others.map(o => `${o.n} ${o.ext || t('dossiers')}`).join(', ') })}</p>}
      <ul className="divide-y divide-line text-sm">{look.some.map(s => <li key={s.itemId} className="py-2.5"><b className="font-semibold">{s.title}</b><p className="line-clamp-2 text-dim">{Object.entries(s.says).filter(([k]) => k !== 'title').map(([, v]) => v).join(', ')}</p></li>)}</ul></Modal>}
  </Tool>
}
