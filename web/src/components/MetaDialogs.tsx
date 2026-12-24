import { useQuery, useQueryClient } from '@tanstack/react-query'
import { BookImage, Music4, Users, ExternalLink as LinkIcon, Globe, Image as ImageIcon, Lock, LockOpen, RefreshCw, Search, Tag, Upload, Wand2, Pencil, Trash2, MoreVertical, Sparkles } from 'lucide-react'
import { useEffect, useMemo, useState, type ReactNode } from 'react'
import { api, ApiError, isSquare, type About, type Candidate, type ItemDetail, type LibraryKind, type RemoteImage, type SeriesDetail } from '../api'
import { FromBooks, type ArtKind } from './BookPictures'
import { Modal, Spinner, Toast } from './Modal'
import { namedOf, partName, partsOf, PeopleDialog, PeopleField, sameNames, savePeople, type Named, type Part } from './PeopleEditor'
import { ThemeDialog } from './ThemeSong'
import { t } from '../i18n'

export type Target = { type: 'series'; data: SeriesDetail } | { type: 'item'; data: ItemDetail }

interface ProvidersInfo {
  providers: { key: string; name: string; idLabel: string; supports: LibraryKind[]; configured: boolean; sagas: boolean }[]
  order: Record<string, string[]>
  extraIds: { key: string; label: string }[]
}

export const base = (t: Target) => `api/admin/${t.type === 'series' ? 'series' : 'items'}/${t.type === 'series' ? t.data.id : t.data.card.id}`
const kindOf = (t: Target) => (t.type === 'series' ? t.data.kind : t.data.kind)
const parseIds = (json: string): Record<string, string> => { try { return JSON.parse(json) ?? {} } catch { return {} } }

function useProviders() {
  return useQuery({ queryKey: ['admin', 'providers'], queryFn: () => api.get<ProvidersInfo>('api/admin/metadata/providers'), staleTime: 300_000 })
}

export function useRefresh(t: Target) {
  const qc = useQueryClient()
  return () => {
    void qc.invalidateQueries({ queryKey: t.type === 'series' ? ['series', t.data.id] : ['item', t.data.card.id] })
    // A book alone in its series is on both pages.
    void qc.invalidateQueries({ queryKey: t.type === 'item' ? ['series', t.data.card.seriesId] : ['item'] })
    void qc.invalidateQueries({ queryKey: ['person'] })
    void qc.invalidateQueries({ queryKey: ['people'] })
    void qc.invalidateQueries({ queryKey: ['home'] })
    void qc.invalidateQueries({ queryKey: ['series-list'] })
  }
}

/** The "⋮" menu of a detail page: edit, identify, images, ids, refresh. */
export function AdminMenu({ target }: { target: Target }) {
  const [open, setOpen] = useState(false)
  const [dialog, setDialog] = useState<null | 'edit' | 'people' | 'identify' | 'images' | 'ids' | 'theme'>(null)
  const [toast, setToast] = useState<{ text: string; tone?: 'ok' | 'error' } | null>(null)
  const refreshQueries = useRefresh(target)
  const flash = (text: string, tone?: 'ok' | 'error') => { setToast({ text, tone }); setTimeout(() => setToast(null), 3500) }

  const refresh = async (mode: 'missing' | 'replaceAll', images: boolean) => {
    setOpen(false)
    flash(t('Actualisation en cours…'))
    try {
      const r = await api.post<{ matched?: boolean; running?: boolean } | undefined>(`${base(target)}/metadata/refresh?mode=${mode}&images=${images}`)
      flash(r?.running ? t('Les sources sont encore interrogées : la page se met à jour toute seule.') : r && r.matched === false ? t('Aucune correspondance sûre : utilisez « Identifier ».') : t('Métadonnées actualisées.'), r && r.matched === false ? 'error' : 'ok')
      refreshQueries()
    } catch (e) { flash(e instanceof ApiError ? e.message : t('Erreur'), 'error') }
  }
  const reset = async () => {
    setOpen(false)
    if (!confirm(t('Oublier les données en ligne (résumé, ids, couverture choisie) ? Le prochain scan reprendra celles des fichiers.'))) return
    await api.del(`${base(target)}/metadata`); refreshQueries(); flash(t('Données en ligne oubliées.'))
  }

  const entry = (icon: ReactNode, label: string, onClick: () => void, danger?: boolean) => (
    <button onClick={onClick} className={`flex w-full items-center gap-3 rounded-lg px-3 py-2 text-start text-sm hover:bg-fg/10 ${danger ? 'text-red-300' : ''}`}>{icon}{label}</button>
  )

  return (
    <div className="relative">
      <button className="btn btn-ghost btn-icon" onClick={() => setOpen(v => !v)} title={t('Plus')}><MoreVertical size={20} /></button>
      {open && (
        <>
          <div className="fixed inset-0 z-40" onClick={() => setOpen(false)} />
          <div className="glass absolute start-0 top-12 z-50 w-72 rounded-xl border border-line-dark p-2 shadow-2xl fade-in sm:left-auto sm:end-0">
            {entry(<Pencil size={17} />, t('Modifier les métadonnées'), () => { setOpen(false); setDialog('edit') })}
            {entry(<Wand2 size={17} />, t('Identifier'), () => { setOpen(false); setDialog('identify') })}
            {entry(<Users size={17} />, target.data.kind === 'podcast' ? t('Animateurs et invités') : target.data.kind === 'audiobook' ? t('Auteurs et narrateurs') : t('Auteurs et artistes'), () => { setOpen(false); setDialog('people') })}
            {entry(<ImageIcon size={17} />, t('Images'), () => { setOpen(false); setDialog('images') })}
            {entry(<Music4 size={17} />, target.data.theme ? t('Thème musical') : t('Ajouter un thème musical'), () => { setOpen(false); setDialog('theme') })}
            {entry(<Tag size={17} />, t('Identifiants externes'), () => { setOpen(false); setDialog('ids') })}
            <div className="my-1 border-t border-line-dark" />
            <div className="label px-3 pt-1">{t('Actualiser les métadonnées')}</div>
            {entry(<RefreshCw size={17} />, t('Chercher les manquantes'), () => void refresh('missing', false))}
            {entry(<RefreshCw size={17} />, t('Tout remplacer'), () => void refresh('replaceAll', false))}
            {entry(<RefreshCw size={17} />, t('Tout remplacer + images'), () => void refresh('replaceAll', true))}
            <div className="my-1 border-t border-line-dark" />
            {entry(<Trash2 size={17} />, t('Oublier les données en ligne'), () => void reset(), true)}
          </div>
        </>
      )}
      {dialog === 'edit' && <EditDialog target={target} onClose={() => setDialog(null)} onSaved={() => { refreshQueries(); flash(t('Enregistré.')) }} />}
      {dialog === 'identify' && <IdentifyDialog target={target} onClose={() => setDialog(null)} onApplied={() => { refreshQueries(); flash(t('Identifié.')) }} />}
      {dialog === 'people' && <PeopleDialog target={target} onClose={() => setDialog(null)} onSaved={() => { refreshQueries(); flash(t('Enregistré.')) }} />}
      {dialog === 'theme' && <ThemeDialog target={target} onClose={() => setDialog(null)} onSaved={text => { refreshQueries(); flash(text) }} />}
      {dialog === 'images' && <ImagesDialog target={target} onClose={() => setDialog(null)} onSet={() => { refreshQueries(); flash(t('Image appliquée.')) }} />}
      {dialog === 'ids' && <IdsDialog target={target} onClose={() => setDialog(null)} onSaved={() => { refreshQueries(); flash(t('Identifiants enregistrés.')) }} />}
      {toast && <Toast text={toast.text} tone={toast.tone} />}
    </div>
  )
}

// ------------------------------------------------------------------ edit

const SERIES_FIELDS: [string, string, 'text' | 'area' | 'number'][] = [
  ['name', 'Nom', 'text'], ['originalName', 'Titre original', 'text'], ['summary', 'Résumé', 'area'], ['genres', 'Genres', 'text'], ['tags', 'Étiquettes', 'text'], ['publisher', 'Éditeur', 'text'],
  ['language', 'Langue', 'text'], ['year', 'Année', 'number'], ['status', 'Statut', 'text'], ['ageRating', 'Classification', 'text'],
  ['rating', 'Note (sur 10)', 'number'],
]
const ITEM_FIELDS: [string, string, 'text' | 'area' | 'number'][] = [
  ['title', 'Titre', 'text'], ['number', 'Numéro', 'number'], ['summary', 'Résumé', 'area'],
  ['genres', 'Genres', 'text'], ['publisher', 'Éditeur', 'text'], ['language', 'Langue', 'text'], ['isbn', 'ISBN', 'text'], ['year', 'Année', 'number'],
  ['saga', 'Série de livres', 'text'], ['sagaNumber', 'Place dans la série', 'number'], ['rating', 'Note (sur 10)', 'number'],
]

function EditDialog({ target, onClose, onSaved }: { target: Target; onClose: () => void; onSaved: () => void }) {
  const fields = target.type === 'series' ? SERIES_FIELDS : ITEM_FIELDS
  const source: Record<string, unknown> = target.type === 'series' ? (target.data as unknown as Record<string, unknown>)
    : { ...(target.data as unknown as Record<string, unknown>), title: target.data.card.title, number: target.data.card.number, year: target.data.card.year,
        // The text of the show is not that of the episode.
        ...(target.data.seriesSummary && target.data.kind === 'podcast' ? { summary: null } : {}) }
  const [values, setValues] = useState<Record<string, string>>(() => Object.fromEntries(fields.map(([k]) => [k, source[k] == null ? '' : String(source[k])])))
  const [locks, setLocks] = useState<Set<string>>(() => new Set((target.data.lockedFields ?? '').split(',').map(s => s.trim()).filter(Boolean)))
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<string | null>(null)
  // People are not a line of text: each one is somebody, with a page.
  const parts = partsOf(target.data.kind, target.type === 'item')
  const known = useQueryClient().getQueryData<About>([target.type, target.type === 'series' ? target.data.id : target.data.card.id, 'about'])?.people
  const [written] = useState(() => Object.fromEntries(parts.map(p => [p, namedOf(source[p] as string | null, p, known)])) as Partial<Record<Part, Named[]>>)
  const [people, setPeople] = useState(written)
  const drawn = target.type === 'series' && (target.data.kind === 'manga' || target.data.kind === 'comic') ? target.data : null
  const COUNTRY = { manga: 'jp', manhwa: 'kr', manhua: 'cn' } as const
  const [origin, setOrigin] = useState<string>(drawn?.origin ? COUNTRY[drawn.origin] : '')
  const [way, setWay] = useState<string>(drawn?.readingMode ?? '')

  const save = async () => {
    setBusy(true); setError(null)
    const body: Record<string, unknown> = { lockedFields: [...locks] }
    for (const [k, , type] of fields) {
      const original = source[k] == null ? '' : String(source[k])
      if (values[k] === original) continue
      body[k] = type === 'number' ? (values[k] === '' ? (k === 'number' || k === 'sagaNumber' ? -1 : 0) : Number(values[k])) : values[k]
      locks.add(k === 'sagaNumber' ? 'saga' : k); body.lockedFields = [...locks]
    }
    if (drawn && origin !== (drawn.origin ? COUNTRY[drawn.origin] : '')) body.origin = origin
    if (drawn && way !== (drawn.readingMode ?? '')) body.readingMode = way
    try { await api.put(base(target), body); await savePeople(target, people, written); onSaved(); onClose() }
    catch (e) { setError(e instanceof ApiError ? e.message : t('Erreur')) }
    finally { setBusy(false) }
  }
  const toggle = (k: string) => setLocks(prev => { const n = new Set(prev); if (n.has(k)) n.delete(k); else n.add(k); return n })

  const field = ([k, label, type]: (typeof fields)[number]) => (
          <div key={k} className={type === 'area' ? 'sm:col-span-2' : ''}>
            <div className="mb-1.5 flex items-center justify-between">
              <label className="label mb-0">{t(label)}</label>
              {k !== 'sagaNumber' && <button onClick={() => toggle(k)} className={`text-xs ${locks.has(k) ? 'text-accent' : 'text-muted hover:text-dim'}`} title={locks.has(k) ? t('Verrouillé') : t('Libre')}>
                {locks.has(k) ? <Lock size={14} /> : <LockOpen size={14} />}
              </button>}
            </div>
            {type === 'area'
              ? <textarea className="input" rows={7} value={values[k]} onChange={e => setValues(v => ({ ...v, [k]: e.target.value }))} />
              : <input className="input" type={type === 'number' ? 'number' : 'text'} step="any" value={values[k]} onChange={e => setValues(v => ({ ...v, [k]: e.target.value }))} />}
          </div>
  )

  return (
    <Modal title={t('Modifier les métadonnées')} onClose={onClose} wide
      footer={<><button className="btn btn-ghost" onClick={onClose}>{t('Annuler')}</button><button className="btn btn-primary" disabled={busy} onClick={() => void save()}>{t('Enregistrer')}</button></>}>
      <p className="mb-4 text-sm text-dim">{t('Un champ modifié est verrouillé : ni le scan ni les fournisseurs ne le changeront. Le cadenas se retire à la main.')}</p>
      {drawn && (
        <div className="mb-5 grid gap-4 rounded-xl bg-well p-4 sm:grid-cols-2">
          <div><label className="label" htmlFor="ed-type">{t('Type')}</label>
            <select id="ed-type" className="input" value={origin} onChange={e => setOrigin(e.target.value)}>
              <option value="">{t('Automatique')}</option><option value="jp">{t('Manga (Japon)')}</option><option value="kr">{t('Manhwa (Corée)')}</option><option value="cn">{t('Manhua (Chine)')}</option>
            </select></div>
          <div><label className="label" htmlFor="ed-way">{t('Sens de lecture')}</label>
            <select id="ed-way" className="input" value={way} onChange={e => setWay(e.target.value)}>
              <option value="">{t('Automatique')}</option><option value="rtl">{t('Droite → gauche')}</option><option value="ltr">{t('Gauche → droite')}</option><option value="vertical">{t('Vers le bas, en continu')}</option>
            </select></div>
        </div>
      )}
      <div className="grid gap-4 sm:grid-cols-2">
        {/* What it is called, who made it, then the rest. */}
        {fields.slice(0, 2).map(field)}
        {parts.map(p => (
          <div key={p} className="sm:col-span-2">
            <PeopleField label={partName(p, target.data.kind)} value={people[p] ?? []} onChange={v => { setPeople(n => ({ ...n, [p]: v })); if (!sameNames(v, written[p] ?? [])) setLocks(l => new Set(l).add(p)) }}
              tool={<button onClick={() => toggle(p)} className={`text-xs ${locks.has(p) ? 'text-accent' : 'text-muted hover:text-dim'}`} title={locks.has(p) ? t('Verrouillé') : t('Libre')}>{locks.has(p) ? <Lock size={14} /> : <LockOpen size={14} />}</button>} />
          </div>
        ))}
        {fields.slice(2).map(field)}
      </div>
      <div className="mt-4 flex items-center justify-between rounded-lg bg-well px-3 py-2 text-sm">
        <span>{t('Couverture')}</span>
        <button onClick={() => toggle('cover')} className={locks.has('cover') ? 'text-accent' : 'text-muted'}>{locks.has('cover') ? <Lock size={15} /> : <LockOpen size={15} />}</button>
      </div>
      {error && <p className="mt-3 text-sm text-red-400">{error}</p>}
    </Modal>
  )
}

// ------------------------------------------------------------------ identify

/** "Andy Weir - Project Hail Mary" is the name of a folder: the book is the part that is not its author. */
function withoutAuthor(name: string, authors: string | null) {
  const words = (x: string) => x.normalize('NFD').toLowerCase().replace(/[^\p{L}\p{N} ]/gu, '').split(' ').filter(Boolean)
  const who = new Set(words((authors ?? '').split(',')[0]))
  const parts = name.split(/\s+[-–—]\s+/), rest = parts.filter(p => !words(p).every(w => who.has(w)))
  return who.size > 0 && rest.length > 0 ? rest.join(' - ') : name
}

function IdentifyDialog({ target, onClose, onApplied }: { target: Target; onClose: () => void; onApplied: () => void }) {
  const kind = kindOf(target)
  const providers = useProviders()
  const known = parseIds(target.data.providerIds)
  const initialName = withoutAuthor(target.type === 'series' ? target.data.name : (target.data.card.title ?? target.data.seriesName), target.data.authors)
  const [name, setName] = useState(initialName)
  const [year, setYear] = useState(String((target.type === 'series' ? target.data.year : target.data.card.year) ?? ''))
  const [author, setAuthor] = useState((target.data.authors ?? '').split(',')[0]?.trim() ?? '')
  const [provider, setProvider] = useState('')
  const [ids, setIds] = useState<Record<string, string>>({})
  const [results, setResults] = useState<Candidate[] | null>(null)
  const [busy, setBusy] = useState(false)
  const [applying, setApplying] = useState<string | null>(null)
  const [error, setError] = useState<string | null>(null)

  // A series of books has a page of its own, and is not the first of its books.
  const canBeSaga = target.type === 'series' && (kind === 'book' || kind === 'audiobook')
  const [saga, setSaga] = useState(canBeSaga && target.type === 'series' && target.data.items.length > 1)
  const all = useMemo(() => providers.data?.providers ?? [], [providers.data])
  const list = useMemo(() => all.filter(p => (saga ? p.sagas : p.supports.includes(kind))), [all, kind, saga])
  const idFields = useMemo(() => [
    ...list.map(p => ({ key: p.key, label: p.idLabel, configured: p.configured })),
    ...(kind === 'book' || kind === 'audiobook' ? [{ key: 'isbn', label: 'ISBN', configured: true }] : []),
  ], [list, kind])

  const search = async (whole = saga) => {
    setBusy(true); setError(null)
    try {
      const body = whole ? { name, author: author || null, provider: provider || null, saga: true } : { name, year: year ? Number(year) : null, author: author || null, provider: provider || null, ids: Object.fromEntries(Object.entries(ids).filter(([, v]) => v.trim())) }
      setResults(await api.post<Candidate[]>(`${base(target)}/identify`, body))
    } catch (e) { setError(e instanceof ApiError ? e.message : t('Erreur')) }
    finally { setBusy(false) }
  }
  const apply = async (c: Candidate) => {
    setApplying(`${c.provider}:${c.externalId}`)
    try { await api.post(`${base(target)}/metadata/apply`, { provider: c.provider, externalId: c.externalId, also: c.also ?? [], saga }); onApplied(); onClose() }
    catch (e) { setError(e instanceof ApiError ? e.message : t('Erreur')); setApplying(null) }
  }
  const pname = (k: string) => all.find(p => p.key === k)?.name ?? k
  const choose = (whole: boolean) => { if (whole === saga) return; setSaga(whole); setProvider(''); setResults(null); setError(null); if (whole) void search(true) }
  // An episode and a saga have their name already: the list is there when the dialog opens.
  const episode = target.type === 'item' && kind === 'podcast'
  // eslint-disable-next-line react-hooks/exhaustive-deps
  useEffect(() => { if (episode || saga) void search() }, [])

  return (
    <Modal title={episode ? t('Identifier l\'épisode') : t('Identifier')} onClose={onClose} wide>
      {canBeSaga && (
        <div className="mb-4">
          <div className="flex flex-wrap gap-2" role="group" aria-label={t('Que cherchez-vous ?')}>
            <button type="button" className={`chip ${saga ? 'chip-accent' : ''}`} aria-pressed={saga} onClick={() => choose(true)}>{t('La série ou la saga')}</button>
            <button type="button" className={`chip ${saga ? '' : 'chip-accent'}`} aria-pressed={!saga} onClick={() => choose(false)}>{t('Un livre')}</button>
          </div>
          <p className="mt-2 text-sm text-dim">{saga ? t('La fiche de la saga elle-même : résumé, auteurs, affiche et ordre des livres. Les livres gardent la leur.') : t('La fiche d\'un seul livre, pour toute la page.')}</p>
        </div>
      )}
      <form onSubmit={e => { e.preventDefault(); void search() }} className="grid gap-3 sm:grid-cols-6">
        <div className="sm:col-span-3"><label className="label">{t('Nom')}</label><input className="input" value={name} onChange={e => setName(e.target.value)} /></div>
        <div className={`sm:col-span-1 ${saga ? 'hidden' : ''}`}><label className="label">{t('Année')}</label><input className="input" inputMode="numeric" value={year} onChange={e => setYear(e.target.value)} /></div>
        <div className={`${saga ? 'sm:col-span-3' : 'sm:col-span-2'} ${episode ? 'hidden' : ''}`}><label className="label">{t('Auteur')}</label><input className="input" value={author} onChange={e => setAuthor(e.target.value)} /></div>
        <div className="sm:col-span-2">
          <label className="label">{t('Fournisseur')}</label>
          <select className="input" value={provider} onChange={e => setProvider(e.target.value)}>
            <option value="">{t('Tous (dans l\'ordre choisi)')}</option>
            {list.map(p => <option key={p.key} value={p.key} disabled={!p.configured}>{p.name}{p.configured ? '' : ` ${t('(clé manquante)')}`}</option>)}
          </select>
        </div>
        <details className={`sm:col-span-4 ${episode || saga ? 'hidden' : ''}`}>
          <summary className="label mt-6 cursor-pointer select-none">{t('Identifiants connus (facultatif)')}</summary>
          <div className="mt-2 grid gap-2 sm:grid-cols-2">
            {idFields.map(f => (
              <div key={f.key}><label className="text-xs text-dim">{f.label}</label>
                <input className="input h-9" placeholder={known[f.key] ?? ''} value={ids[f.key] ?? ''} onChange={e => setIds(v => ({ ...v, [f.key]: e.target.value }))} /></div>
            ))}
          </div>
        </details>
        <div className={`${saga ? 'sm:col-span-4' : 'sm:col-span-6'} flex items-end justify-end`}><button className="btn btn-primary" disabled={busy}><Search size={17} />{t('Rechercher')}</button></div>
      </form>
      {error && <p className="mt-3 text-sm text-red-400">{error}</p>}
      {busy && <Spinner label={t('Recherche chez les fournisseurs…')} />}
      {results && !busy && (
        results.length === 0 ? <p className="py-10 text-center text-dim">{saga ? t('Aucune saga à ce nom. Essayez son nom dans une autre langue.') : t('Aucun résultat. Essayez un autre nom, l\'année, ou un identifiant.')}</p> : (<>
          {saga && results[0].score < 0.8 && <p className="mt-5 text-sm text-dim">{t('Aucune saga à ce nom exact. Les plus proches, et les autres du même auteur :')}</p>}
          <div className="mt-5 grid gap-3 sm:grid-cols-2 lg:grid-cols-3">
            {results.map(c => (
              <div key={`${c.provider}:${c.externalId}`} className="surface flex gap-3 rounded-xl p-3">
                <div className={`${isSquare(kind) ? 'h-24' : 'h-36'} w-24 shrink-0 overflow-hidden rounded-md bg-well`}>
                  {c.coverUrl && <img src={c.coverUrl} alt="" loading="lazy" referrerPolicy="no-referrer" className="h-full w-full object-cover" />}
                </div>
                <div className="flex min-w-0 flex-1 flex-col">
                  <div className="flex items-start gap-1.5">
                    <span className="min-w-0 text-xs leading-relaxed text-dim">{[c.provider, ...(c.also ?? []).map(x => x.provider)].map((p, n) => <span key={p + n}>{n > 0 && ', '}{pname(p)}</span>)}</span>
                    <span className={`ms-auto shrink-0 text-xs font-bold leading-relaxed ${c.score >= 0.85 ? 'text-accent' : 'text-dim'}`}>{Math.round(c.score * 100)} %</span>
                  </div>
                  <div className="mt-1 line-clamp-2 text-sm font-semibold">{c.title}</div>
                  <div className="text-xs text-dim">{[c.year, c.author].filter(Boolean).join(' · ')}</div>
                  {c.description && <p className="mt-1 line-clamp-3 text-xs text-dim">{c.description}</p>}
                  <div className="mt-auto flex items-center gap-2 pt-2">
                    <button className="btn btn-primary h-8 px-3 text-xs" disabled={!!applying} onClick={() => void apply(c)}>{applying === `${c.provider}:${c.externalId}` ? '…' : t('Choisir')}</button>
                    {c.url && <a href={c.url} target="_blank" rel="noreferrer" className="text-dim hover:text-accent" title={t('Voir la fiche')}><LinkIcon size={15} /></a>}
                  </div>
                </div>
              </div>
            ))}
          </div>
        </>))}
    </Modal>
  )
}

// ------------------------------------------------------------------ images

const ART: { k: ArtKind; name: string; help: string; ratio: string; grid: string }[] = [
  { k: 'cover', name: 'Couvertures', help: '', ratio: '2 / 3', grid: 'grid-cols-3 sm:grid-cols-5 lg:grid-cols-6' },
  { k: 'backdrop', name: 'Fonds', help: 'L\u2019image large derrière la page et dans le carrousel.', ratio: '16 / 9', grid: 'grid-cols-1 sm:grid-cols-2 lg:grid-cols-3' },
  { k: 'banner', name: 'Bandeaux', help: 'Une bande très large, prise à la place du fond sur les grands écrans larges.', ratio: '16 / 5', grid: 'grid-cols-1 sm:grid-cols-2' },
  { k: 'poster', name: 'Affiches', help: 'Une image haute, prise à la place du fond sur un téléphone.', ratio: '2 / 3', grid: 'grid-cols-3 sm:grid-cols-5 lg:grid-cols-6' },
]
const LICENSES: [string, string][] = [
  ['Public domain', 'https://creativecommons.org/publicdomain/mark/1.0/'], ['CC0 1.0', 'https://creativecommons.org/publicdomain/zero/1.0/'],
  ['CC BY 4.0', 'https://creativecommons.org/licenses/by/4.0/'], ['CC BY-SA 4.0', 'https://creativecommons.org/licenses/by-sa/4.0/'],
]

function ImagesDialog({ target, onClose, onSet }: { target: Target; onClose: () => void; onSet: () => void }) {
  const kind = kindOf(target)
  const series = target.type === 'series' ? target.data : null
  const [type, setType] = useState<ArtKind>('cover')
  const [busy, setBusy] = useState<string | null>(null)
  const [error, setError] = useState<string | null>(null)
  const [link, setLink] = useState('')
  const [file, setFile] = useState<File | null>(null)
  const [where, setWhere] = useState<'online' | 'books' | null>(null)
  const books = series ? series.items : [(target.data as ItemDetail).card]
  const { data, isLoading } = useQuery({ queryKey: ['remote-images', target.type, base(target)], queryFn: () => api.get<RemoteImage[]>(`${base(target)}/images/remote`) })
  const of = (k: ArtKind) => (data ?? []).filter(i => i.kind === k || (k === 'cover' && i.kind === 'audiobookCover'))
  const art = ART.find(x => x.k === type)!
  const list = of(type)
  // Nothing online: the books are shown at once.
  const place = where ?? (data && list.length === 0 && kind !== 'podcast' ? 'books' : 'online')
  const run = async (what: string, act: () => Promise<unknown>) => {
    setBusy(what); setError(null)
    try { await act(); onSet(); onClose() } catch (e) { setError(e instanceof ApiError ? e.message : t('Erreur')) } finally { setBusy(null) }
  }
  const pick = (i: RemoteImage) => run(i.url, () => api.post(`${base(target)}/images/remote`, { url: i.url, kind: type, provider: i.provider, author: i.author, license: i.license, licenseUrl: i.licenseUrl, page: i.page }))
  const pickLink = () => run('link', () => api.post(`${base(target)}/images/remote`, { url: link.trim(), kind: type }))
  /** Back to what the server draws, until a source has something better. */
  const drawn = () => run('glass', () => api.del(`${base(target)}/backdrop`))
  const has = type === 'banner' ? !!series?.banner : type === 'poster' ? !!series?.poster : false
  return (
    <Modal title={t('Images')} onClose={onClose} wide>
      <div className="mb-3 flex flex-wrap items-center gap-2">
        {series && ART.map(x => <button key={x.k} className={`chip ${type === x.k ? 'chip-accent' : ''}`} aria-pressed={type === x.k} onClick={() => { setType(x.k); setFile(null); setWhere(null) }}>{t(x.name)}{data && <span className="opacity-60">{of(x.k).length}</span>}</button>)}
        <div className="flex-1" />
        {type === 'backdrop' && <button className="btn btn-ghost h-9 text-sm" disabled={!!busy} onClick={() => void drawn()}><Sparkles size={16} />{t('Dessiner depuis la couverture')}</button>}
        {has && <button className="btn btn-ghost h-9 text-sm" disabled={!!busy} onClick={() => void run('del', () => api.del(`api/admin/series/${series!.id}/art/${type}`))}><Trash2 size={16} />{t('Retirer')}</button>}
        <label className="btn btn-ghost h-9 cursor-pointer text-sm"><Upload size={16} />{t('Envoyer une image')}
          <input type="file" accept="image/*" className="hidden" onChange={e => { const f = e.target.files?.[0]; if (f) setFile(f); e.target.value = '' }} />
        </label>
      </div>
      {art.help && <p className="mb-3 text-sm text-dim">{t(art.help)}</p>}
      {error && <p className="mb-3 text-sm text-red-400">{error}</p>}
      {file ? <SendPicture file={file} ratio={type === 'cover' && isSquare(kind) ? '1 / 1' : art.ratio} busy={!!busy} onCancel={() => setFile(null)}
        onSend={form => void run('upload', () => api.post(`api/admin/${target.type === 'series' ? 'series' : 'items'}/${series ? series.id : (target.data as ItemDetail).card.id}/art/${type}`, form))} /> : (
        <>
          <div className="segments mb-4" role="tablist">
            <button role="tab" aria-selected={place === 'online'} onClick={() => setWhere('online')}><Globe size={16} />{t('En ligne')}{data && list.length > 0 && <span className="opacity-60">{list.length}</span>}</button>
            <button role="tab" aria-selected={place === 'books'} onClick={() => setWhere('books')}><BookImage size={16} />{books.length > 1 ? t('Dans les livres') : t('Dans le livre')}</button>
          </div>
          {place === 'books' ? <FromBooks key={type} books={books} kind={kind} art={type} busy={!!busy} onUse={(itemId, p, crop) => void run('book', () => api.post(`${base(target)}/images/book`, { itemId, page: p.page, path: p.path, kind: type, crop }))} /> : <>
          <form className="mb-4 flex gap-2" onSubmit={e => { e.preventDefault(); if (/^https?:\/\//.test(link.trim())) void pickLink() }}>
            <input className="input h-9" value={link} onChange={e => setLink(e.target.value)} placeholder={t('Ou collez l\'adresse d\'une image')} aria-label={t('Ou collez l\'adresse d\'une image')} />
            <button className="btn btn-ghost h-9 text-sm" disabled={!!busy || !/^https?:\/\//.test(link.trim())}>{t('Utiliser')}</button>
          </form>
          {isLoading ? <Spinner label={t('Recherche d\'images…')} /> : list.length === 0 ? <p className="py-10 text-center text-dim">{type === 'cover' || type === 'backdrop' ? t('Aucune image. Identifiez d\'abord l\'entrée pour voir celles du fournisseur.') : t('Aucune source n\'en a pour ce livre. Vous pouvez envoyer la vôtre.')}</p> : (
            <div className={`grid items-start gap-x-3 gap-y-4 ${art.grid}`}>
              {list.map(i => (
                <button key={i.url} onClick={() => void pick(i)} disabled={!!busy} className="card text-start">
                  <div className="card-img" style={{ aspectRatio: type === 'cover' && (i.kind === 'audiobookCover' || isSquare(kind)) ? '1 / 1' : art.ratio }}>
                    <img src={i.url} alt="" loading="lazy" referrerPolicy="no-referrer" className={`h-full w-full object-cover ${busy === i.url ? 'opacity-40' : ''}`} />
                  </div>
                  <span className="mt-1.5 block truncate text-xs font-semibold">{i.providerName}</span>
                  <span className="block truncate text-xs text-dim">{[i.width && i.height ? `${i.width} × ${i.height}` : null, i.language, i.author ?? i.label].filter(Boolean).join(', ')}</span>
                  {i.license && <span className={`mt-1 inline-block max-w-full truncate rounded px-1.5 py-px text-[11px] font-semibold ${i.free ? 'bg-emerald-500/15 text-emerald-300' : 'bg-fg/10 text-dim'}`}>{i.license}</span>}
                </button>
              ))}
            </div>
          )}
          </>}
        </>
      )}
    </Modal>
  )
}

/** Before a picture is sent: who made it, and may it be shown? Both are written under it for everybody; neither is asked for. */
function SendPicture({ file, ratio, busy, onCancel, onSend }: { file: File; ratio: string; busy: boolean; onCancel: () => void; onSend: (form: FormData) => void }) {
  const [url, setUrl] = useState('')
  useEffect(() => { const u = URL.createObjectURL(file); setUrl(u); return () => URL.revokeObjectURL(u) }, [file])
  const [author, setAuthor] = useState('')
  const [license, setLicense] = useState('')
  const [page, setPage] = useState('')
  const send = () => {
    const form = new FormData(); form.append('file', file)
    for (const [k, v] of [['author', author], ['license', license], ['licenseUrl', LICENSES.find(l => l[0] === license)?.[1] ?? ''], ['page', page]] as const) if (v.trim()) form.append(k, v.trim())
    onSend(form)
  }
  return (
    <div className="grid gap-6 sm:grid-cols-[minmax(0,1fr)_minmax(0,1.1fr)]">
      <div className="card-img self-start" style={{ aspectRatio: ratio, maxHeight: '26rem' }}>{url && <img src={url} alt="" className="h-full w-full object-cover" />}</div>
      <div className="space-y-4">
        <p className="text-sm text-dim">{t('Facultatif : ce que vous écrivez ici s\'affiche dans « Sources et crédits ».')}</p>
        <div><label className="label" htmlFor="up-author">{t('Auteur de l\'image')}</label><input id="up-author" className="input" value={author} onChange={e => setAuthor(e.target.value)} /></div>
        <div><label className="label" htmlFor="up-license">{t('Licence')}</label>
          <input id="up-license" className="input" list="up-licenses" value={license} onChange={e => setLicense(e.target.value)} placeholder="CC BY-SA 4.0" />
          <datalist id="up-licenses">{LICENSES.map(l => <option key={l[0]} value={l[0]} />)}</datalist></div>
        <div><label className="label" htmlFor="up-page">{t('Page d\'origine')}</label><input id="up-page" type="url" className="input" value={page} onChange={e => setPage(e.target.value)} placeholder="https://" /></div>
        <div className="flex flex-wrap justify-end gap-2 pt-1"><button className="btn btn-ghost" onClick={onCancel}>{t('Annuler')}</button><button className="btn btn-primary" disabled={busy} onClick={send}><Upload size={16} />{t('Envoyer')}</button></div>
      </div>
    </div>
  )
}

// ------------------------------------------------------------------ external ids

function IdsDialog({ target, onClose, onSaved }: { target: Target; onClose: () => void; onSaved: () => void }) {
  const kind = kindOf(target)
  const providers = useProviders()
  const current = parseIds(target.data.providerIds)
  const fields = useMemo(() => {
    const own = (providers.data?.providers ?? []).filter(p => p.supports.includes(kind)).map(p => ({ key: p.key, label: p.idLabel }))
    const extra = (providers.data?.extraIds ?? []).filter(x => x.key === 'isbn' ? kind === 'book' || kind === 'audiobook' : ['mal', 'mangaupdates'].includes(x.key) ? kind === 'manga' : ['goodreads', 'librarything', 'babelio'].includes(x.key) && (kind === 'book' || kind === 'audiobook'))
    const others = Object.keys(current).filter(k => !own.some(o => o.key === k) && !extra.some(e => e.key === k)).map(k => ({ key: k, label: providers.data?.extraIds?.find(x => x.key === k)?.label ?? providers.data?.providers.find(p => p.key === k)?.idLabel ?? k }))
    return [...own, ...extra, ...others]
  }, [providers.data, kind, current])
  const [values, setValues] = useState<Record<string, string>>(current)
  const [busy, setBusy] = useState(false)
  const save = async (thenRefresh: boolean) => {
    setBusy(true)
    try {
      await api.put(`${base(target)}/ids`, Object.fromEntries(fields.map(f => [f.key, values[f.key] ?? ''])))
      if (thenRefresh) await api.post(`${base(target)}/metadata/refresh?mode=replaceAll&images=false`)
      onSaved(); onClose()
    } finally { setBusy(false) }
  }
  return (
    <Modal title={t('Identifiants externes')} onClose={onClose}
      footer={<><button className="btn btn-ghost" onClick={onClose}>{t('Annuler')}</button><button className="btn btn-ghost" disabled={busy} onClick={() => void save(false)}>{t('Enregistrer')}</button><button className="btn btn-primary" disabled={busy} onClick={() => void save(true)}>{t('Enregistrer et actualiser')}</button></>}>
      <p className="mb-4 text-sm text-dim">{t('Avec un identifiant, l\'actualisation va directement à la bonne fiche, sans recherche. Laisser vide pour retirer.')}</p>
      {providers.isLoading ? <Spinner /> : (
        <div className="space-y-3">
          {fields.map(f => (
            <div key={f.key}><label className="label">{f.label}</label>
              <input className="input" value={values[f.key] ?? ''} onChange={e => setValues(v => ({ ...v, [f.key]: e.target.value }))} /></div>
          ))}
        </div>
      )}
    </Modal>
  )
}
