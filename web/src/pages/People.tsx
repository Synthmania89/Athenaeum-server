import { useQuery, useQueryClient } from '@tanstack/react-query'
import { Link, useParams } from '@tanstack/react-router'
import { Brush, Building2, ExternalLink, Feather, ImageUp, ListFilter, MessagesSquare, Mic2, MoreVertical, Pencil, RefreshCw, SlidersHorizontal, Trash2, UserSearch, UserX } from 'lucide-react'
import { useDeferredValue, useEffect, useState, type ReactNode } from 'react'
import { api, ApiError, isSquare, type PersonCard, type PersonPage as PersonData, type PersonShelf, type Role } from '../api'
import { useMe } from '../auth'
import { useCardSize } from '../cardSize'
import { PictureCreditLine } from '../components/About'
import { ItemPoster, SeriesPoster } from '../components/Cards'
import { kindIcon } from '../components/Layout'
import { Owl } from '../components/Logo'
import { Modal, Spinner, Toast } from '../components/Modal'
import { PersonPoster, Portrait } from '../components/People'
import { countBooks, ShelfParts } from '../components/Shelf'
import { MakerDialog } from '../components/ShelfDialogs'
import { IdentifyPerson } from '../components/PeopleEditor'
import { t } from '../i18n'
import { img } from '../api'

const TABS = { author: ['Auteurs', Feather], artist: ['Artistes', Brush], narrator: ['Narrateurs', Mic2], guest: ['Invités', MessagesSquare], studio: ['Studios', Building2] } as const
const DID: Record<Role, string> = { author: 'A écrit', artist: 'A dessiné', narrator: 'A lu', host: 'Anime', guest: 'Invité dans', studio: 'A produit' }

/** Everybody who made the books that are here. */
export function PeoplePage() {
  const [role, setRole] = useState<Role>(() => { const r = sessionStorage.getItem('ath.people.role') as Role | null; return r && r in TABS ? r : 'author' })
  const [sort, setSort] = useState<'name' | 'books'>(() => (sessionStorage.getItem('ath.people.sort') === 'books' ? 'books' : 'name'))
  const [filter, setFilter] = useState('')
  const [many, setMany] = useState(120)
  const q = useDeferredValue(filter.trim())
  const scale = useCardSize()
  useEffect(() => { sessionStorage.setItem('ath.people.role', role); sessionStorage.setItem('ath.people.sort', sort) }, [role, sort])
  useEffect(() => setMany(120), [role, sort, q])
  const { data, isLoading } = useQuery({
    queryKey: ['people', role, sort, q, many], queryFn: () => api.get<{ total: number; items: PersonCard[] }>(`api/people?${new URLSearchParams({ role, sort, limit: String(many), ...(q ? { q } : {}) })}`), placeholderData: p => p, staleTime: 30_000,
  })
  return (
    <div className="page max-w-[1900px]">
      <div className="mb-7 flex flex-wrap items-center gap-x-4 gap-y-4">
        <h1 className="page-title me-auto">{t('Auteurs, artistes et voix')}</h1>
        <div className="segments" role="tablist">
          {(Object.entries(TABS) as [Role, (typeof TABS)[keyof typeof TABS]][]).map(([k, [label, Icon]]) => <button key={k} role="tab" aria-selected={role === k} onClick={() => setRole(k)}><Icon size={16} />{t(label)}</button>)}
        </div>
        <div className="flex w-full gap-2 sm:w-auto">
          <div className="find min-w-0 flex-1 sm:w-56 sm:flex-none"><ListFilter size={16} /><input className="input" placeholder={t('Filtrer…')} aria-label={t('Filtrer…')} value={filter} onChange={e => setFilter(e.target.value)} /></div>
          <select className="input h-[2.35rem] w-40 shrink-0 rounded-full text-[.9rem]" value={sort} onChange={e => setSort(e.target.value as 'name' | 'books')} aria-label={t('Ordre')}>
            <option value="name">{t('Nom')}</option><option value="books">{t('Nombre de livres')}</option>
          </select>
        </div>
      </div>
      {isLoading && !data ? <Spinner /> : !data || data.items.length === 0 ? <div className="py-14 text-center text-dim"><Owl pose="searching" size={220} className="mb-3" />{q ? t('Rien trouvé.') : t('Personne pour l\'instant. Les noms arrivent avec les livres.')}</div> : (
        <>
          <div className="grid gap-x-6 gap-y-8" style={{ gridTemplateColumns: `repeat(auto-fill, minmax(min(100%, ${132 * scale}px), 1fr))` }}>{data.items.map(p => <PersonPoster key={p.id} p={p} />)}</div>
          {data.total > data.items.length && <div className="mt-9 text-center"><button className="btn btn-ghost" onClick={() => setMany(n => n + 240)}>{t('En voir plus')}</button></div>}
        </>
      )}
    </div>
  )
}

export function PersonPage() {
  const { id } = useParams({ strict: false }) as { id: string }
  const me = useMe()
  const { data: p, isLoading } = useQuery({ queryKey: ['person', Number(id)], queryFn: () => api.get<PersonData>(`api/people/${id}`), retry: false })
  const [more, setMore] = useState(true)
  // What they wrote, drew or produced, on their shelves: library by library, with the trilogies, the sagas, the series and what stands alone.
  const shelves = useQuery({ queryKey: ['person', Number(id), 'shelves'], queryFn: () => api.get<PersonShelf[]>(`api/people/${id}/shelves`) })
  const [arrange, setArrange] = useState<PersonShelf | null>(null)
  if (isLoading) return <div className="pt-24"><Spinner /></div>
  if (!p) return <div className="pt-28 text-center text-dim"><Owl pose="oops" size={260} className="mb-4" />{t('Page introuvable.')}</div>
  const years = p.born && p.died ? `${p.born} – ${p.died}` : p.born ? t('Naissance : {y}', { y: p.born }) : p.died ? `† ${p.died}` : null
  const long = (p.summary?.length ?? 0) > 420
  return (
    <div className="pb-12">
      <div className="melt relative h-[17rem] overflow-hidden" aria-hidden>
        {p.portrait ? <img src={img(p.portrait, 200)} alt="" className="absolute inset-0 h-full w-full scale-150 object-cover opacity-50 blur-3xl saturate-150" /> : <div className="absolute inset-0 bg-[radial-gradient(60%_90%_at_30%_0%,var(--accent-alpha),transparent)]" />}
      </div>
      <div className="relative mx-auto -mt-[10rem] max-w-[1600px] px-4 sm:px-8">
        <header className="flex flex-col items-center gap-x-9 gap-y-6 text-center md:flex-row md:items-start md:text-start">
          <Portrait name={p.name} k={p.portrait} hash={p.blurhash} size="clamp(9rem, 16vw, 13rem)" className="shrink-0 text-5xl shadow-2xl" />
          <div className="min-w-0 flex-1 md:pt-5">
            <div className="flex items-start justify-center gap-3 md:justify-start">
              <h1 className="min-w-0 text-[2rem] font-extrabold leading-[1.1] tracking-[-.025em] [overflow-wrap:anywhere] sm:text-5xl">{p.name}</h1>
              {me.isAdmin && <PersonMenu p={p} />}
            </div>
            {years && <p className="mt-2 text-dim">{years}</p>}
            {p.summary && (
              <div className="mt-5 max-w-4xl">
                <p className={`prose-summary ${more ? '' : 'line-clamp-5'}`}>{p.summary}</p>
                <div className="mt-2 flex flex-wrap items-center justify-center gap-x-4 gap-y-1 text-sm md:justify-start">
                  {long && <button className="text-[.95rem] font-semibold text-accent hover:underline" onClick={() => setMore(v => !v)}>{more ? t('Réduire') : t('Tout lire')}</button>}
                  {p.summaryCredit && (p.summaryUrl ? <a href={p.summaryUrl} target="_blank" rel="noreferrer" className="text-dim hover:text-accent">{p.summaryCredit}</a> : <span className="text-dim">{p.summaryCredit}</span>)}
                </div>
              </div>
            )}
            {p.links.length > 0 && <div className="mt-4 flex flex-wrap justify-center gap-1.5 md:justify-start">{p.links.map(l => <a key={l.provider} href={l.url} target="_blank" rel="noreferrer" className="chip"><ExternalLink size={12} />{l.name}</a>)}</div>}
          </div>
        </header>
        {shelves.data?.map(x => { const Icon = kindIcon(x.kind, x.category); return (
          <section key={x.library} className="lane-out mt-11">
            <div className="mb-3 flex items-center gap-3 px-[var(--edge)]">
              <h2 className="sect-title flex items-center gap-2.5"><Icon size={20} className="text-accent" /><Link to="/library/$id" params={{ id: String(x.library) }} className="hover:underline">{x.name}</Link><small className="!ms-0">{countBooks(x.block.books, x.kind)}</small></h2>
              {me.isAdmin && <button className="plate-tool !mt-0 !opacity-100" onClick={() => setArrange(x)} title={t('Ses étagères')} aria-label={`${t('Ses étagères')} : ${x.name}`}><SlidersHorizontal size={15} /></button>}
            </div>
            <ShelfParts parts={x.block.parts} kind={x.kind} rows={x.block.rows} maker label={x.name} />
          </section>
        ) })}
        {arrange && <MakerDialog library={arrange.library} b={arrange.block} kind={arrange.kind} onClose={() => setArrange(null)} />}
        {p.roles.filter(r => !shelves.data?.length || !['author', 'artist', 'studio'].includes(r.role)).map(r => {
          const n = r.books.length + r.series.length
          return (
            <section key={r.role} className="mt-12">
              <h2 className="sect-title mb-5">{t(DID[r.role])}<small>{n}</small></h2>
              <div className="flex flex-wrap gap-x-5 gap-y-7">
                {r.series.map(s => <SeriesPoster key={`s${s.id}`} s={s} square={!!s.kind && isSquare(s.kind)} kind={s.kind ?? undefined} />)}
                {r.books.map(b => <ItemPoster key={b.item.id} i={b.item} square={isSquare(b.kind)} kind={b.kind} seriesName={b.seriesName} />)}
              </div>
            </section>
          )
        })}
        {p.credit && <p className="mt-12 text-sm text-dim [&_span]:inline [&_.block]:ms-2 [&_.block]:inline">{t('Portrait')} : <PictureCreditLine c={p.credit} /></p>}
      </div>
    </div>
  )
}

/** For an administrator: correct the page, or say that it is somebody else. */
function PersonMenu({ p }: { p: PersonData }) {
  const qc = useQueryClient()
  const [open, setOpen] = useState(false)
  const [edit, setEdit] = useState(false)
  const [who, setWho] = useState(false)
  const [toast, setToast] = useState<{ text: string; tone?: 'ok' | 'error' } | null>(null)
  const flash = (text: string, tone?: 'ok' | 'error') => { setToast({ text, tone }); setTimeout(() => setToast(null), 3500) }
  // The badges on the pages of the books show the same face.
  const reload = () => { for (const k of ['person', 'people', 'series', 'item']) void qc.invalidateQueries({ queryKey: [k] }) }
  const run = async (what: () => Promise<unknown>, done: string) => { setOpen(false); try { await what(); reload(); flash(done) } catch (e) { flash(e instanceof ApiError ? e.message : t('Erreur'), 'error') } }
  const search = async (forget: boolean) => {
    setOpen(false); flash(t('Recherche…'))
    try { const r = await api.post<{ found: boolean }>(`api/admin/people/${p.id}/refresh?forget=${forget}`); reload(); flash(r.found ? t('Fiche actualisée.') : t('Aucune source n\'est sûre de qui il s\'agit.'), r.found ? 'ok' : 'error') } catch (e) { flash(e instanceof ApiError ? e.message : t('Erreur'), 'error') }
  }
  const upload = (f: File) => { const form = new FormData(); form.append('file', f); void run(() => api.post(`api/admin/people/${p.id}/portrait`, form), t('Image appliquée.')) }
  const entry = (icon: ReactNode, label: string, act: () => void) => <button className="flex w-full items-center gap-3 rounded-lg px-3 py-2 text-start text-sm hover:bg-fg/10" onClick={act}>{icon}{label}</button>
  return (
    <div className="relative shrink-0">
      <button className="btn btn-ghost btn-icon" onClick={() => setOpen(v => !v)} title={t('Plus')} aria-label={t('Plus')} aria-expanded={open}><MoreVertical size={20} /></button>
      {open && (
        <>
          <div className="fixed inset-0 z-40" onClick={() => setOpen(false)} />
          <div className="glass absolute end-0 top-12 z-50 w-72 rounded-xl border border-line-dark p-2 text-start shadow-2xl fade-in">
            {entry(<UserSearch size={17} />, t('Identifier'), () => { setOpen(false); setWho(true) })}
            {entry(<Pencil size={17} />, t('Modifier'), () => { setOpen(false); setEdit(true) })}
            <label className="flex w-full cursor-pointer items-center gap-3 rounded-lg px-3 py-2 text-sm hover:bg-fg/10"><ImageUp size={17} />{t('Envoyer un portrait')}<input type="file" accept="image/*" className="hidden" onChange={e => { const f = e.target.files?.[0]; if (f) upload(f) }} /></label>
            {p.portrait && entry(<Trash2 size={17} />, t('Retirer le portrait'), () => void run(() => api.del(`api/admin/people/${p.id}/portrait`), t('Enregistré.')))}
            <div className="my-1 border-t border-line-dark" />
            {entry(<RefreshCw size={17} />, t('Chercher de nouveau'), () => void search(false))}
            {entry(<UserX size={17} />, t('Ce n\'est pas la bonne personne'), () => void run(async () => { await api.put(`api/admin/people/${p.id}`, { summary: '', born: 0, died: 0, ids: {} }); if (p.portrait) await api.del(`api/admin/people/${p.id}/portrait`) }, t('Fiche vidée. « Identifier » permet de choisir la bonne.')))}
          </div>
        </>
      )}
      {who && <IdentifyPerson id={p.id} name={p.name} onClose={() => setWho(false)} onDone={found => { reload(); flash(found ? t('Fiche actualisée.') : t('Cette fiche n\'a ni photo ni biographie.'), found ? 'ok' : 'error') }} />}
      {edit && <PersonEdit p={p} onClose={() => setEdit(false)} onSaved={again => { setEdit(false); reload(); if (again) void search(false); else flash(t('Enregistré.')) }} />}
      {toast && <Toast text={toast.text} tone={toast.tone} />}
    </div>
  )
}

function PersonEdit({ p, onClose, onSaved }: { p: PersonData; onClose: () => void; onSaved: (search: boolean) => void }) {
  const ids = (() => { try { return JSON.parse(p.providerIds ?? '{}') as Record<string, string> } catch { return {} } })()
  const [v, setV] = useState({ name: p.name, summary: p.summary ?? '', born: String(p.born ?? ''), died: String(p.died ?? ''), wikidata: ids.wikidata ?? '', openlibrary: ids.openlibrary ?? '' })
  const [error, setError] = useState<string | null>(null)
  const field = (k: keyof typeof v, label: string, more?: object) => <div><label className="label" htmlFor={`pe-${k}`}>{label}</label><input id={`pe-${k}`} className="input" value={v[k]} onChange={e => setV(o => ({ ...o, [k]: e.target.value }))} {...more} /></div>
  const save = async () => {
    const next = { ...ids, wikidata: v.wikidata.trim(), openlibrary: v.openlibrary.trim() }
    const moved = next.wikidata !== (ids.wikidata ?? '') || next.openlibrary !== (ids.openlibrary ?? '')
    try { await api.put(`api/admin/people/${p.id}`, { name: v.name, summary: v.summary, born: Number(v.born) || 0, died: Number(v.died) || 0, ids: next }); onSaved(moved && !!(next.wikidata || next.openlibrary)) } catch (e) { setError(e instanceof ApiError ? e.message : t('Erreur')) }
  }
  return (
    <Modal title={t('Modifier')} onClose={onClose} footer={<><button className="btn btn-ghost" onClick={onClose}>{t('Annuler')}</button><button className="btn btn-primary" onClick={() => void save()}>{t('Enregistrer')}</button></>}>
      <div className="grid gap-4 sm:grid-cols-2">
        <div className="sm:col-span-2">{field('name', t('Nom'))}</div>
        <div className="sm:col-span-2"><label className="label" htmlFor="pe-text">{t('Biographie')}</label><textarea id="pe-text" className="input" rows={7} value={v.summary} onChange={e => setV(o => ({ ...o, summary: e.target.value }))} /></div>
        {field('born', t('Année de naissance'), { inputMode: 'numeric' })}{field('died', t('Année de décès'), { inputMode: 'numeric' })}
        {field('wikidata', 'Wikidata id (Q…)', { placeholder: 'Q46846' })}{field('openlibrary', 'Open Library id (OL…A)', { placeholder: 'OL20243A' })}
      </div>
      <p className="mt-3 text-sm text-dim">{t('Avec un nouveau numéro, la fiche et le portrait sont cherchés tout de suite.')}</p>
      {error && <p className="mt-3 text-sm text-red-400">{error}</p>}
    </Modal>
  )
}
