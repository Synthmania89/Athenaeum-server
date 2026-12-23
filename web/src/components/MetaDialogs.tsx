import { useQuery, useQueryClient } from '@tanstack/react-query'
import { ExternalLink as LinkIcon, Image as ImageIcon, Lock, LockOpen, RefreshCw, Search, Tag, Upload, Wand2, Pencil, Trash2, MoreVertical, Sparkles } from 'lucide-react'
import { useMemo, useState, type ReactNode } from 'react'
import { api, ApiError, type Candidate, type ItemDetail, type LibraryKind, type RemoteImage, type SeriesDetail } from '../api'
import { Modal, Spinner, Toast } from './Modal'
import { t } from '../i18n'

export type Target = { type: 'series'; data: SeriesDetail } | { type: 'item'; data: ItemDetail }

interface ProvidersInfo {
  providers: { key: string; name: string; idLabel: string; supports: LibraryKind[]; configured: boolean }[]
  order: Record<string, string[]>
  extraIds: { key: string; label: string }[]
}

const base = (t: Target) => `api/admin/${t.type === 'series' ? 'series' : 'items'}/${t.type === 'series' ? t.data.id : t.data.card.id}`
const kindOf = (t: Target) => (t.type === 'series' ? t.data.kind : t.data.kind)
const parseIds = (json: string): Record<string, string> => { try { return JSON.parse(json) ?? {} } catch { return {} } }

function useProviders() {
  return useQuery({ queryKey: ['admin', 'providers'], queryFn: () => api.get<ProvidersInfo>('api/admin/metadata/providers'), staleTime: 300_000 })
}

function useRefresh(t: Target) {
  const qc = useQueryClient()
  return () => {
    void qc.invalidateQueries({ queryKey: t.type === 'series' ? ['series', t.data.id] : ['item', t.data.card.id] })
    if (t.type === 'item') void qc.invalidateQueries({ queryKey: ['series', t.data.card.seriesId] })
    void qc.invalidateQueries({ queryKey: ['home'] })
    void qc.invalidateQueries({ queryKey: ['series-list'] })
  }
}

/** The "⋮" menu of a detail page: edit, identify, images, ids, refresh. */
export function AdminMenu({ target }: { target: Target }) {
  const [open, setOpen] = useState(false)
  const [dialog, setDialog] = useState<null | 'edit' | 'identify' | 'images' | 'ids'>(null)
  const [toast, setToast] = useState<{ text: string; tone?: 'ok' | 'error' } | null>(null)
  const refreshQueries = useRefresh(target)
  const flash = (text: string, tone?: 'ok' | 'error') => { setToast({ text, tone }); setTimeout(() => setToast(null), 3500) }

  const refresh = async (mode: 'missing' | 'replaceAll', images: boolean) => {
    setOpen(false)
    flash(t('Actualisation en cours…'))
    try {
      const r = await api.post<{ matched?: boolean } | undefined>(`${base(target)}/metadata/refresh?mode=${mode}&images=${images}`)
      flash(r && r.matched === false ? t('Aucune correspondance sûre : utilisez « Identifier ».') : t('Métadonnées actualisées.'), r && r.matched === false ? 'error' : 'ok')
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
            {entry(<ImageIcon size={17} />, t('Images'), () => { setOpen(false); setDialog('images') })}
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
      {dialog === 'images' && <ImagesDialog target={target} onClose={() => setDialog(null)} onSet={() => { refreshQueries(); flash(t('Image appliquée.')) }} />}
      {dialog === 'ids' && <IdsDialog target={target} onClose={() => setDialog(null)} onSaved={() => { refreshQueries(); flash(t('Identifiants enregistrés.')) }} />}
      {toast && <Toast text={toast.text} tone={toast.tone} />}
    </div>
  )
}

// ------------------------------------------------------------------ edit

const SERIES_FIELDS: [string, string, 'text' | 'area' | 'number'][] = [
  ['name', 'Nom', 'text'], ['originalName', 'Titre original', 'text'], ['summary', 'Résumé', 'area'], ['authors', 'Auteurs', 'text'],
  ['narrators', 'Narrateurs', 'text'], ['genres', 'Genres', 'text'], ['tags', 'Étiquettes', 'text'], ['publisher', 'Éditeur', 'text'],
  ['language', 'Langue', 'text'], ['year', 'Année', 'number'], ['status', 'Statut', 'text'], ['ageRating', 'Classification', 'text'],
]
const ITEM_FIELDS: [string, string, 'text' | 'area' | 'number'][] = [
  ['title', 'Titre', 'text'], ['number', 'Numéro', 'number'], ['summary', 'Résumé', 'area'], ['authors', 'Auteurs', 'text'], ['narrators', 'Narrateurs', 'text'],
  ['genres', 'Genres', 'text'], ['publisher', 'Éditeur', 'text'], ['language', 'Langue', 'text'], ['isbn', 'ISBN', 'text'], ['year', 'Année', 'number'],
]

function EditDialog({ target, onClose, onSaved }: { target: Target; onClose: () => void; onSaved: () => void }) {
  const fields = target.type === 'series' ? SERIES_FIELDS : ITEM_FIELDS
  const source: Record<string, unknown> = target.type === 'series' ? (target.data as unknown as Record<string, unknown>)
    : { ...(target.data as unknown as Record<string, unknown>), title: target.data.card.title, number: target.data.card.number, year: target.data.card.year }
  const [values, setValues] = useState<Record<string, string>>(() => Object.fromEntries(fields.map(([k]) => [k, source[k] == null ? '' : String(source[k])])))
  const [locks, setLocks] = useState<Set<string>>(() => new Set((target.data.lockedFields ?? '').split(',').map(s => s.trim()).filter(Boolean)))
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<string | null>(null)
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
      body[k] = type === 'number' ? (values[k] === '' ? (k === 'number' ? -1 : 0) : Number(values[k])) : values[k]
      locks.add(k); body.lockedFields = [...locks]
    }
    if (drawn && origin !== (drawn.origin ? COUNTRY[drawn.origin] : '')) body.origin = origin
    if (drawn && way !== (drawn.readingMode ?? '')) body.readingMode = way
    try { await api.put(base(target), body); onSaved(); onClose() }
    catch (e) { setError(e instanceof ApiError ? e.message : t('Erreur')) }
    finally { setBusy(false) }
  }
  const toggle = (k: string) => setLocks(prev => { const n = new Set(prev); if (n.has(k)) n.delete(k); else n.add(k); return n })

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
        {fields.map(([k, label, type]) => (
          <div key={k} className={type === 'area' ? 'sm:col-span-2' : ''}>
            <div className="mb-1.5 flex items-center justify-between">
              <label className="label mb-0">{t(label)}</label>
              <button onClick={() => toggle(k)} className={`text-xs ${locks.has(k) ? 'text-accent' : 'text-muted hover:text-dim'}`} title={locks.has(k) ? t('Verrouillé') : t('Libre')}>
                {locks.has(k) ? <Lock size={14} /> : <LockOpen size={14} />}
              </button>
            </div>
            {type === 'area'
              ? <textarea className="input" rows={7} value={values[k]} onChange={e => setValues(v => ({ ...v, [k]: e.target.value }))} />
              : <input className="input" type={type === 'number' ? 'number' : 'text'} step="any" value={values[k]} onChange={e => setValues(v => ({ ...v, [k]: e.target.value }))} />}
          </div>
        ))}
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

function IdentifyDialog({ target, onClose, onApplied }: { target: Target; onClose: () => void; onApplied: () => void }) {
  const kind = kindOf(target)
  const providers = useProviders()
  const known = parseIds(target.data.providerIds)
  const initialName = target.type === 'series' ? target.data.name : (target.data.card.title ?? target.data.seriesName)
  const [name, setName] = useState(initialName)
  const [year, setYear] = useState(String((target.type === 'series' ? target.data.year : target.data.card.year) ?? ''))
  const [author, setAuthor] = useState((target.data.authors ?? '').split(',')[0]?.trim() ?? '')
  const [provider, setProvider] = useState('')
  const [ids, setIds] = useState<Record<string, string>>({})
  const [results, setResults] = useState<Candidate[] | null>(null)
  const [busy, setBusy] = useState(false)
  const [applying, setApplying] = useState<string | null>(null)
  const [error, setError] = useState<string | null>(null)

  const list = useMemo(() => (providers.data?.providers ?? []).filter(p => p.supports.includes(kind)), [providers.data, kind])
  const idFields = useMemo(() => [
    ...list.map(p => ({ key: p.key, label: p.idLabel, configured: p.configured })),
    ...(kind === 'book' || kind === 'audiobook' ? [{ key: 'isbn', label: 'ISBN', configured: true }] : []),
  ], [list, kind])

  const search = async () => {
    setBusy(true); setError(null)
    try {
      const body = { name, year: year ? Number(year) : null, author: author || null, provider: provider || null, ids: Object.fromEntries(Object.entries(ids).filter(([, v]) => v.trim())) }
      setResults(await api.post<Candidate[]>(`${base(target)}/identify`, body))
    } catch (e) { setError(e instanceof ApiError ? e.message : t('Erreur')) }
    finally { setBusy(false) }
  }
  const apply = async (c: Candidate) => {
    setApplying(`${c.provider}:${c.externalId}`)
    try { await api.post(`${base(target)}/metadata/apply`, { provider: c.provider, externalId: c.externalId }); onApplied(); onClose() }
    catch (e) { setError(e instanceof ApiError ? e.message : t('Erreur')); setApplying(null) }
  }
  const pname = (k: string) => list.find(p => p.key === k)?.name ?? k

  return (
    <Modal title={t('Identifier')} onClose={onClose} wide>
      <form onSubmit={e => { e.preventDefault(); void search() }} className="grid gap-3 sm:grid-cols-6">
        <div className="sm:col-span-3"><label className="label">{t('Nom')}</label><input className="input" value={name} onChange={e => setName(e.target.value)} /></div>
        <div className="sm:col-span-1"><label className="label">{t('Année')}</label><input className="input" inputMode="numeric" value={year} onChange={e => setYear(e.target.value)} /></div>
        <div className="sm:col-span-2"><label className="label">{t('Auteur')}</label><input className="input" value={author} onChange={e => setAuthor(e.target.value)} /></div>
        <div className="sm:col-span-2">
          <label className="label">{t('Fournisseur')}</label>
          <select className="input" value={provider} onChange={e => setProvider(e.target.value)}>
            <option value="">{t('Tous (dans l\'ordre choisi)')}</option>
            {list.map(p => <option key={p.key} value={p.key} disabled={!p.configured}>{p.name}{p.configured ? '' : ` ${t('(clé manquante)')}`}</option>)}
          </select>
        </div>
        <details className="sm:col-span-4">
          <summary className="label mt-6 cursor-pointer select-none">{t('Identifiants connus (facultatif)')}</summary>
          <div className="mt-2 grid gap-2 sm:grid-cols-2">
            {idFields.map(f => (
              <div key={f.key}><label className="text-xs text-dim">{f.label}</label>
                <input className="input h-9" placeholder={known[f.key] ?? ''} value={ids[f.key] ?? ''} onChange={e => setIds(v => ({ ...v, [f.key]: e.target.value }))} /></div>
            ))}
          </div>
        </details>
        <div className="sm:col-span-6 flex justify-end"><button className="btn btn-primary" disabled={busy}><Search size={17} />{t('Rechercher')}</button></div>
      </form>
      {error && <p className="mt-3 text-sm text-red-400">{error}</p>}
      {busy && <Spinner label={t('Recherche chez les fournisseurs…')} />}
      {results && !busy && (
        results.length === 0 ? <p className="py-10 text-center text-dim">{t('Aucun résultat. Essayez un autre nom, l\'année, ou un identifiant.')}</p> : (
          <div className="mt-5 grid gap-3 sm:grid-cols-2 lg:grid-cols-3">
            {results.map(c => (
              <div key={`${c.provider}:${c.externalId}`} className="surface flex gap-3 rounded-xl p-3">
                <div className="h-36 w-24 shrink-0 overflow-hidden rounded-md bg-well">
                  {c.coverUrl && <img src={c.coverUrl} alt="" loading="lazy" referrerPolicy="no-referrer" className="h-full w-full object-cover" />}
                </div>
                <div className="flex min-w-0 flex-1 flex-col">
                  <div className="flex items-center gap-1.5">
                    <span className="chip h-5 px-2 text-[10px]">{pname(c.provider)}</span>
                    <span className={`text-xs font-bold ${c.score >= 0.85 ? 'text-accent' : 'text-dim'}`}>{Math.round(c.score * 100)} %</span>
                  </div>
                  <div className="mt-1 line-clamp-2 text-sm font-semibold">{c.title}</div>
                  <div className="text-xs text-dim">{[c.year, c.author].filter(Boolean).join(' · ')}</div>
                  {c.description && <p className="mt-1 line-clamp-3 text-xs text-dim">{c.description}</p>}
                  <div className="mt-auto flex items-center gap-2 pt-2">
                    <button className="btn btn-primary h-8 px-3 text-xs" disabled={!!applying} onClick={() => void apply(c)}>{applying === `${c.provider}:${c.externalId}` ? '…' : 'Choisir'}</button>
                    {c.url && <a href={c.url} target="_blank" rel="noreferrer" className="text-dim hover:text-accent" title={t('Voir la fiche')}><LinkIcon size={15} /></a>}
                  </div>
                </div>
              </div>
            ))}
          </div>
        ))}
    </Modal>
  )
}

// ------------------------------------------------------------------ images

function ImagesDialog({ target, onClose, onSet }: { target: Target; onClose: () => void; onSet: () => void }) {
  const [type, setType] = useState<'cover' | 'backdrop'>('cover')
  const [busy, setBusy] = useState<string | null>(null)
  const [link, setLink] = useState('')
  const { data, isLoading } = useQuery({ queryKey: ['remote-images', target.type, base(target)], queryFn: () => api.get<RemoteImage[]>(`${base(target)}/images/remote`) })
  const list = (data ?? []).filter(i => i.kind === type)
  const pick = async (url: string) => {
    setBusy(url)
    try { await api.post(`${base(target)}/images/remote`, { url, kind: type }); onSet(); onClose() } finally { setBusy(null) }
  }
  const upload = async (file: File) => {
    if (target.type !== 'series') return
    const form = new FormData(); form.append('file', file)
    setBusy('upload')
    try { await api.post(`api/admin/series/${target.data.id}/${type}`, form); onSet(); onClose() } finally { setBusy(null) }
  }
  /** Back to the window of glass, until a source has something better. */
  const glass = async () => { setBusy('glass'); try { await api.del(`${base(target)}/backdrop`); onSet(); onClose() } finally { setBusy(null) } }
  return (
    <Modal title={t('Images')} onClose={onClose} wide>
      <div className="mb-4 flex flex-wrap items-center gap-2">
        <button className={`chip ${type === 'cover' ? 'chip-accent' : ''}`} onClick={() => setType('cover')}>{t('Couvertures')}</button>
        {target.type === 'series' && <button className={`chip ${type === 'backdrop' ? 'chip-accent' : ''}`} onClick={() => setType('backdrop')}>{t('Bannières')}</button>}
        <div className="flex-1" />
        {target.type === 'series' && type === 'backdrop' && <button className="btn btn-ghost h-9 text-sm" disabled={!!busy} onClick={() => void glass()}><Sparkles size={16} />{t('Vitrail de la couverture')}</button>}
        {target.type === 'series' && (
          <label className="btn btn-ghost h-9 cursor-pointer text-sm"><Upload size={16} />{t('Envoyer une image')}
            <input type="file" accept="image/*" className="hidden" onChange={e => { const f = e.target.files?.[0]; if (f) void upload(f) }} />
          </label>
        )}
      </div>
      <form className="mb-4 flex gap-2" onSubmit={e => { e.preventDefault(); if (/^https?:\/\//.test(link.trim())) void pick(link.trim()) }}>
        <input className="input h-9" value={link} onChange={e => setLink(e.target.value)} placeholder={t('Ou collez l\'adresse d\'une image')} />
        <button className="btn btn-ghost h-9 text-sm" disabled={!!busy || !/^https?:\/\//.test(link.trim())}>{t('Utiliser')}</button>
      </form>
      {isLoading ? <Spinner label={t('Recherche d\'images…')} /> : list.length === 0 ? <p className="py-10 text-center text-dim">{t('Aucune image. Identifiez d\'abord l\'entrée pour voir celles du fournisseur.')}</p> : (
        <div className={`grid gap-3 ${type === 'cover' ? 'grid-cols-3 sm:grid-cols-5 lg:grid-cols-6' : 'grid-cols-1 sm:grid-cols-2'}`}>
          {list.map(i => (
            <button key={i.url} onClick={() => void pick(i.url)} disabled={!!busy} className="card text-start">
              <div className="card-img" style={{ aspectRatio: type === 'cover' ? '2 / 3' : '16 / 5' }}>
                <img src={i.url} alt="" loading="lazy" referrerPolicy="no-referrer" className={`h-full w-full object-cover ${busy === i.url ? 'opacity-40' : ''}`} />
              </div>
              <div className="mt-1 truncate text-xs text-dim">{i.providerName}{i.label ? ` · ${i.label}` : ''}{i.language ? ` · ${i.language}` : ''}</div>
            </button>
          ))}
        </div>
      )}
    </Modal>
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
