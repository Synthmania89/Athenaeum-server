import { useQuery, useQueryClient } from '@tanstack/react-query'
import { useNavigate } from '@tanstack/react-router'
import { AudioLines, Languages, Library, BookImage, Combine, Music4, Users, ExternalLink as LinkIcon, Globe, Image as ImageIcon, Lock, LockOpen, RefreshCw, Search, Tag, Upload, Wand2, Pencil, RotateCcw, Trash2, MoreVertical, Sparkles, BellOff, ListPlus, Rss, Settings2 } from 'lucide-react'
import { useEffect, useLayoutEffect, useMemo, useRef, useState, type ReactNode } from 'react'
import { useMay, useMe } from '../auth'
import { api, ApiError, isSquare, type About, type Candidate, type ItemDetail, type LibraryKind, type RemoteImage, type SeriesDetail } from '../api'
import { FeedDialogs, useShowFeed } from '../podcasts/Podcasts'
import { FromBooks, type ArtKind } from './BookPictures'
import { Compare, ForgetDialog, PersonOut } from './Corrections'
import { base, scopesOf, type Target } from './target'
import { DeleteDialog } from './DeleteDialog'
import { MergeDialog } from './MergeDialog'
import { FamilyDialog } from './Ways'
import { ExtMenuLines, useExtMenu } from './ExtSlots'
import { Modal, Spinner, Toast } from './Modal'
import { OnlinePictures } from './OnlinePictures'
import { namedOf, partName, partsOf, PeopleDialog, PeopleField, sameNames, savePeople, type Named, type Part } from './PeopleEditor'
import { FORM_NAMES } from './Shelf'
import { SagaField } from './SagaField'
import { SagaSorter } from './SagaSorter'
import { ThemeDialog } from './ThemeSong'
import { Title } from './Title'
import { titleParts } from '../titles'
import { Toggle } from '../admin/ui'
import { LANGUAGES, t } from '../i18n'

interface ProvidersInfo {
  providers: { key: string; name: string; idLabel: string; supports: LibraryKind[]; configured: boolean; sagas: boolean }[]
  order: Record<string, string[]>
  extraIds: { key: string; label: string }[]
}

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
    void qc.invalidateQueries({ queryKey: ['shelves'] })
    void qc.invalidateQueries({ queryKey: ['group'] })
  }
}

/** The "⋮" menu of a detail page: edit, identify, images, ids, refresh. */
export function AdminMenu({ target }: { target: Target }) {
  const [open, setOpen] = useState(false)
  const [dialog, setDialog] = useState<null | 'delete' | 'merge' | 'family' | 'sagas' | 'reset' | 'edit' | 'people' | 'identify' | 'images' | 'ids' | 'theme'>(null)
  const [toast, setToast] = useState<{ text: string; tone?: 'ok' | 'error' } | null>(null)
  const refreshQueries = useRefresh(target)
  const extra = useExtMenu({ ...target.data, type: target.type })
  // Somebody who was given the right to correct entries, or to delete them, sees that and no more.
  const admin = useMe().isAdmin, may = useMay()
  const navigate = useNavigate()
  // Under its button when there is room; otherwise it moves up, so that its last line is on the screen too.
  const menu = useRef<HTMLDivElement>(null)
  const [up, setUp] = useState(0)
  useLayoutEffect(() => {
    if (!open || !menu.current || innerWidth < 640) { setUp(0); return }
    const fit = () => { const m = menu.current; if (!m) return; const r = m.parentElement!.getBoundingClientRect(); setUp(Math.max(0, Math.min(r.top + 48 + m.offsetHeight - innerHeight + 12, r.top + 48 - 84))) }
    fit()
    const o = new ResizeObserver(fit); o.observe(menu.current)
    return () => o.disconnect()
  }, [open])
  const flash = (text: string, tone?: 'ok' | 'error') => { setToast({ text, tone }); setTimeout(() => setToast(null), 3500) }

  // The books of a saga have a page together: this one may not be there any more.
  const follow = (went?: number) => {
    if (target.type !== 'series' || went == null || went === target.data.id) { refreshQueries(); return false }
    // This page is gone: the other one first, then everything is read again.
    void navigate({ to: '/series/$id', params: { id: String(went) }, replace: true }).then(refreshQueries)
    return true
  }

  // A podcast has a subscription, or could have one.
  const cast = target.type === 'series' && target.data.kind === 'podcast' ? target.data : null
  const recording = target.data.kind !== 'audiobook' ? null : target.type === 'item' ? target.data.card.id : target.data.items.length === 1 ? target.data.items[0].id : null
  const feed = useShowFeed(cast?.id ?? 0, cast != null && open)
  const [about, setAbout] = useState<Parameters<typeof FeedDialogs>[0]['open']>(null)

  const refresh = async (mode: 'missing' | 'replaceAll', images: boolean) => {
    setOpen(false)
    flash(t('Actualisation en cours…'))
    try {
      const r = await api.post<{ matched?: boolean; running?: boolean } | undefined>(`${base(target)}/metadata/refresh?mode=${mode}&images=${images}`)
      flash(r?.running ? t('Les sources sont encore interrogées : la page se met à jour toute seule.') : r && r.matched === false ? t('Aucune correspondance sûre : utilisez « Identifier ».') : t('Métadonnées actualisées.'), r && r.matched === false ? 'error' : 'ok')
      refreshQueries()
    } catch (e) { flash(e instanceof ApiError ? e.message : t('Erreur'), 'error') }
  }
  const reset = () => {
    setOpen(false)
    setDialog('reset')
  }

  const entry = (icon: ReactNode, label: string, onClick: () => void, danger?: boolean) => (
    <button onClick={onClick} className={`flex w-full items-center gap-3 rounded-lg px-3 py-2 text-start text-sm hover:bg-fg/10 ${danger ? 'text-red-300' : ''}`}>{icon}{label}</button>
  )

  return (
    <div className="relative">
      <button className="btn btn-ghost btn-icon" onClick={() => setOpen(v => !v)} title={t('Plus')} aria-label={t('Plus')} aria-expanded={open}><MoreVertical size={20} /></button>
      {open && (
        <>
          <div className="fixed inset-0 z-40 max-sm:bg-black/50" onClick={() => setOpen(false)} />
          {/* On a phone, from edge to edge at the foot of the screen; elsewhere under its button. */}
          <div ref={menu} style={up ? { marginTop: -up } : undefined} className="glass fixed inset-x-3 bottom-[calc(env(safe-area-inset-bottom)+.75rem)] z-50 max-h-[75svh] overflow-y-auto rounded-xl border border-line-dark p-2 text-start shadow-2xl fade-in sm:absolute sm:inset-x-auto sm:bottom-auto sm:end-0 sm:top-12 sm:max-h-[calc(100svh-6rem)] sm:w-72">
            {extra.length > 0 && <><ExtMenuLines list={extra} onPick={() => setOpen(false)} /><div className="my-1 border-t border-line-dark" /></>}
            {may('edit') && <>
            {entry(<Pencil size={17} />, t('Modifier les métadonnées'), () => { setOpen(false); setDialog('edit') })}
            {admin && (target.data.kind === 'book' || target.data.kind === 'audiobook' || (target.type === 'series' && target.data.kind !== 'podcast' && target.data.items.length > 1)) && entry(<Library size={17} />, t('Saga ou trilogie'), () => { setOpen(false); setDialog('sagas') })}
            {admin && target.type === 'series' && (target.data.kind === 'book' || target.data.kind === 'audiobook') && target.data.items.length > 1 && entry(<Combine size={17} />, t('Réunir avec une autre page'), () => { setOpen(false); setDialog('merge') })}
            {admin && target.type === 'series' && target.data.kind !== 'podcast' && entry(<Languages size={17} />, t('Autres langues'), () => { setOpen(false); setDialog('family') })}
            {entry(<Wand2 size={17} />, t('Identifier et comparer'), () => { setOpen(false); setDialog('identify') })}
            {entry(<Users size={17} />, target.data.kind === 'podcast' ? t('Animateurs et invités') : target.data.kind === 'audiobook' ? t('Auteurs et narrateurs') : t('Auteurs et artistes'), () => { setOpen(false); setDialog('people') })}
            {entry(<ImageIcon size={17} />, t('Images'), () => { setOpen(false); setDialog('images') })}
            {recording && entry(<AudioLines size={17} />, t('Corriger les chapitres'), () => { setOpen(false); void navigate({ to: '/chapters/$id', params: { id: String(recording) } }) })}
            {admin && entry(<Music4 size={17} />, target.data.theme ? t('Thème musical') : t('Ajouter un thème musical'), () => { setOpen(false); setDialog('theme') })}
            {entry(<Tag size={17} />, t('Identifiants externes'), () => { setOpen(false); setDialog('ids') })}
            {admin && cast && (feed.data || feed.error) && <>
              <div className="my-1 border-t border-line-dark" />
              <div className="label px-3 pt-1">{t('Abonnement')}</div>
              {feed.data ? <>
                {entry(<ListPlus size={17} />, t('Ajouter des épisodes'), () => { setOpen(false); setAbout('find') })}
                {entry(<Settings2 size={17} />, t('Réglages'), () => { setOpen(false); setAbout('settings') })}
                {entry(<BellOff size={17} />, t('Se désabonner'), () => { setOpen(false); setAbout('leave') })}
              </> : entry(<Rss size={17} />, t('Relier à un abonnement'), () => { setOpen(false); setAbout('link') })}
            </>}
            <div className="my-1 border-t border-line-dark" />
            <div className="label px-3 pt-1">{t('Actualiser les métadonnées')}</div>
            {entry(<RefreshCw size={17} />, t('Chercher les manquantes'), () => void refresh('missing', false))}
            {entry(<RefreshCw size={17} />, t('Tout remplacer'), () => void refresh('replaceAll', false))}
            {entry(<RefreshCw size={17} />, t('Tout remplacer + images'), () => void refresh('replaceAll', true))}
            </>}
            {may('edit') && may('delete') && <div className="my-1 border-t border-line-dark" />}
            {admin && entry(<RotateCcw size={17} />, t('Remettre à zéro…'), reset)}
            {may('delete') && entry(<Trash2 size={17} />, target.type === 'series' ? t(target.data.alone ? 'Supprimer' : 'Supprimer la série') : t('Supprimer'), () => { setOpen(false); setDialog('delete') }, true)}
          </div>
        </>
      )}
      {dialog === 'edit' && <EditDialog target={target} onClose={() => setDialog(null)} onSaved={went => { follow(went); flash(t('Enregistré.')) }} />}
      {dialog === 'sagas' && <SagaSorter id={target.type === 'series' ? target.data.id : target.data.card.seriesId} onClose={() => setDialog(null)} onSaved={(went, pages) => { if (follow(went) || pages > 0) setDialog(null); flash(pages > 0 ? t('La saga a sa page.') : t('Enregistré.')) }} />}
      {dialog === 'reset' && <ForgetDialog target={target} onClose={() => setDialog(null)} onDone={again => { refreshQueries(); flash(again ? t('Les fichiers sont relus et les sources interrogées de nouveau.') : t('Enregistré.')) }} />}
      {dialog === 'merge' && target.type === 'series' && <MergeDialog s={target.data} onClose={() => setDialog(null)} onDone={into => { follow(into); flash(t('Pages réunies.')) }} />}
      {dialog === 'family' && target.type === 'series' && <FamilyDialog s={target.data} onClose={() => setDialog(null)} onDone={said => { refreshQueries(); flash(said) }} />}
      {dialog === 'identify' && <IdentifyDialog target={target} onClose={() => setDialog(null)} onApplied={() => { refreshQueries(); flash(t('Identifié.')) }} />}
      {dialog === 'people' && <PeopleDialog target={target} onClose={() => setDialog(null)} onSaved={() => { refreshQueries(); flash(t('Enregistré.')) }} />}
      {dialog === 'theme' && <ThemeDialog target={target} onClose={() => setDialog(null)} onSaved={text => { refreshQueries(); flash(text) }} />}
      {dialog === 'images' && <ImagesDialog target={target} onClose={() => setDialog(null)} onSet={() => { refreshQueries(); flash(t('Image appliquée.')) }} />}
      {dialog === 'ids' && <IdsDialog target={target} onClose={() => setDialog(null)} onSaved={() => { refreshQueries(); flash(t('Identifiants enregistrés.')) }} />}
      {dialog === 'delete' && <DeleteDialog target={target} onClose={() => setDialog(null)} />}
      {cast && <FeedDialogs open={about} setOpen={setAbout} feed={feed.data?.feed} series={{ id: cast.id, name: cast.name }} library={cast.libraryId} rss={parseIds(cast.providerIds).rss} say={flash} />}
      {toast && <Toast text={toast.text} tone={toast.tone} />}
    </div>
  )
}

// ------------------------------------------------------------------ edit

const SERIES_FIELDS: [string, string, 'text' | 'area' | 'number'][] = [
  ['name', 'Nom', 'text'], ['originalName', 'Titre original', 'text'], ['summary', 'Résumé', 'area'], ['studios', 'Studios', 'text'], ['genres', 'Genres', 'text'], ['tags', 'Étiquettes', 'text'], ['publisher', 'Éditeur', 'text'],
  ['language', 'Langue', 'text'], ['year', 'Année', 'number'], ['status', 'Statut', 'text'], ['ageRating', 'Classification', 'text'],
  ['rating', 'Note (sur 10)', 'number'],
]
const ITEM_FIELDS: [string, string, 'text' | 'area' | 'number'][] = [
  ['title', 'Titre', 'text'], ['summary', 'Résumé', 'area'],
  ['genres', 'Genres', 'text'], ['tags', 'Étiquettes', 'text'], ['publisher', 'Éditeur', 'text'], ['language', 'Langue', 'text'], ['isbn', 'ISBN', 'text'], ['year', 'Année', 'number'],
  ['ageRating', 'Classification', 'text'], ['rating', 'Note (sur 10)', 'number'],
]
const text = (v: unknown) => (v == null ? '' : String(v))


/** A book that is alone in its folder has one page: its own, with its trilogy, its volume and its title. */
function EditDialog(p: { target: Target; onClose: () => void; onSaved: (went?: number) => void }) {
  const only = p.target.type === 'series' && (p.target.data.kind === 'book' || p.target.data.kind === 'audiobook') && p.target.data.items.length === 1 ? p.target.data.items[0].id : null
  const item = useQuery({ queryKey: ['item', only, 'edit'], queryFn: () => api.get<ItemDetail>(`api/items/${only}`), enabled: only != null, gcTime: 0 })
  if (only == null) return <EditForm {...p} />
  return item.data ? <EditForm {...p} target={{ type: 'item', data: item.data }} /> : <Modal title={t('Modifier les métadonnées')} onClose={p.onClose} wide>{item.isError ? <p className="py-10 text-center text-dim">{t('Erreur')}</p> : <Spinner />}</Modal>
}

function EditForm({ target, onClose, onSaved }: { target: Target; onClose: () => void; onSaved: (went?: number) => void }) {
  const kind = target.data.kind
  const fields = target.type === 'series' ? SERIES_FIELDS.filter(([k]) => k !== 'studios' || kind === 'comic' || kind === 'manga') : kind === 'podcast' ? ITEM_FIELDS.filter(([k]) => k !== 'isbn') : ITEM_FIELDS
  // Its place among the books: of the page that is open, or of the only book of the series that is.
  const card = target.type === 'item' ? target.data.card : target.data.items.length === 1 ? target.data.items[0] : null
  const alone = target.type === 'series' || target.data.alone
  const seriesName = target.type === 'item' ? target.data.seriesName : target.data.name
  const placed = card && kind !== 'podcast' ? card : null
  const wasSaga = placed?.saga ?? '', wasVolume = text(placed && placed.saga && placed.sagaNumber != null ? placed.sagaNumber : placed?.number)
  const [saga, setSaga] = useState(wasSaga)
  const [volume, setVolume] = useState(wasVolume)
  const [rank, setRank] = useState(text(placed?.number))
  const custom = target.data.custom
  const [keep, setKeep] = useState(custom)
  const source: Record<string, unknown> = target.type === 'series' ? (target.data as unknown as Record<string, unknown>)
    : { ...(target.data as unknown as Record<string, unknown>), title: target.data.card.title ?? (alone ? seriesName : null), year: target.data.card.year,
        // The text of the show is not that of the episode.
        ...(target.data.seriesSummary && target.data.kind === 'podcast' ? { summary: null } : {}) }
  const [values, setValues] = useState<Record<string, string>>(() => Object.fromEntries(fields.map(([k]) => [k, text(source[k])])))
  const [locks, setLocks] = useState<Set<string>>(() => new Set((target.data.lockedFields ?? '').split(',').map(s => s.trim()).filter(Boolean)))
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<string | null>(null)
  // People are not a line of text: each one is somebody, with a page.
  const parts = partsOf(target.data.kind, target.type === 'item')
  const qc = useQueryClient()
  const known = qc.getQueryData<About>([target.type, target.type === 'series' ? target.data.id : target.data.card.id, 'about'])?.people
  const [written, setWritten] = useState(() => Object.fromEntries(parts.map(p => [p, namedOf(source[p] as string | null, p, known)])) as Partial<Record<Part, Named[]>>)
  const [people, setPeople] = useState(written)
  /** Somebody taken out of the whole series at once, rather than of this page when it is saved. */
  const [out, setOut] = useState<{ part: Part; name: string } | null>(null)
  // Said by somebody, or as the name has it. A book that is alone can be the first of a series.
  const page = useQuery({ queryKey: ['series', card?.seriesId], queryFn: () => api.get<SeriesDetail>(`api/series/${card!.seriesId}`), enabled: target.type === 'item' && target.data.alone && kind !== 'podcast' }).data ?? (target.type === 'series' ? target.data : null)
  const [form, setForm] = useState<string | null>(null)
  const drawn = target.type === 'series' && (target.data.kind === 'manga' || target.data.kind === 'comic') ? target.data : null
  const COUNTRY = { manga: 'jp', manhwa: 'kr', manhua: 'cn' } as const
  const [origin, setOrigin] = useState<string>(drawn?.origin ? COUNTRY[drawn.origin] : '')
  const [way, setWay] = useState<string>(drawn?.readingMode ?? '')

  const save = async () => {
    setBusy(true); setError(null)
    const body: Record<string, unknown> = { lockedFields: [...locks] }
    for (const [k, , type] of fields) {
      const original = text(source[k])
      if (values[k] === original) continue
      body[k] = type === 'number' ? (values[k] === '' ? 0 : Number(values[k])) : values[k]
      locks.add(k); body.lockedFields = [...locks]
    }
    if (drawn && origin !== (drawn.origin ? COUNTRY[drawn.origin] : '')) body.origin = origin
    if (drawn && way !== (drawn.readingMode ?? '')) body.readingMode = way
    // The volume is the place in the trilogy when there is one, and the place in the folder when there is none.
    const place: Record<string, unknown> = {}, name = saga.trim(), digits = (v: string) => (v.trim() === '' || Number.isNaN(Number(v)) ? -1 : Number(v))
    if (placed) {
      if (name !== wasSaga) place.saga = name
      if (name === '' ? placed.sagaNumber != null : volume !== text(placed.sagaNumber)) place.sagaNumber = name === '' ? -1 : digits(volume)
      const number = name !== '' ? rank : alone || rank === text(placed.number) ? volume : rank
      if (number !== text(placed.number)) { place.number = digits(number); if (placed.numberKind === 'none') place.numberKind = 'volume' }
      if ('saga' in place || 'sagaNumber' in place) locks.add('saga')
      if ('number' in place) locks.add('number')
    }
    if (custom && !keep) body.custom = false
    if (target.type === 'item') Object.assign(body, place, { lockedFields: [...locks] })
    try {
      let went = (await api.put<{ series?: number } | undefined>(base(target), body))?.series
      if (page && form != null && form !== (page.formSaid ?? '')) await api.put(`api/admin/series/${page.id}`, { form })
      // The people first: the page itself may go with the saga.
      await savePeople(target, people, written)
      if (target.type === 'series' && card && Object.keys(place).length > 0) went = (await api.put<{ series?: number } | undefined>(`api/admin/items/${card.id}`, place))?.series
      void qc.invalidateQueries({ queryKey: ['admin', 'sagas'] }); onSaved(went); onClose()
    }
    catch (e) { setError(e instanceof ApiError ? e.message : t('Erreur')) }
    finally { setBusy(false) }
  }
  const toggle = (k: string) => setLocks(prev => { const n = new Set(prev); if (n.has(k)) n.delete(k); else n.add(k); return n })

  const padlock = (k: string) => (
    <button type="button" onClick={() => toggle(k)} className={`text-xs ${locks.has(k) ? 'text-accent' : 'text-muted hover:text-dim'}`} title={locks.has(k) ? t('Verrouillé') : t('Libre')} aria-label={locks.has(k) ? t('Verrouillé') : t('Libre')}>
      {locks.has(k) ? <Lock size={14} /> : <LockOpen size={14} />}
    </button>
  )
  // The name is at the top, with the trilogy and the volume.
  const rest = placed ? fields.filter(([k]) => k !== 'title' && k !== 'name') : fields
  // As it will be written on its page.
  const own = target.type === 'series' ? null : values.title.trim() || null
  const shown = Number.isNaN(Number(volume)) || volume.trim() === '' ? null : Number(volume)
  const preview = placed ? titleParts({ ...placed, title: own, saga: saga.trim() || null, sagaNumber: saga.trim() ? shown : null, number: saga.trim() ? null : shown, numberLabel: saga.trim() || volume !== wasVolume ? null : placed.numberLabel, numberKind: placed.numberKind === 'none' ? 'volume' : placed.numberKind },
    { series: target.type === 'series' ? values.name : seriesName, kind, alone }) : []

  const field = ([k, label, type]: (typeof fields)[number]) => (
          <div key={k} className={type === 'area' ? 'sm:col-span-2' : ''}>
            <div className="mb-1.5 flex items-center justify-between">
              <label className="label mb-0">{t(label)}</label>
              {padlock(k)}
            </div>
            {type === 'area'
              ? <textarea className="input" rows={7} value={values[k]} onChange={e => setValues(v => ({ ...v, [k]: e.target.value }))} />
              : <input className="input" type={type === 'number' ? 'number' : 'text'} step="any" value={values[k]} onChange={e => setValues(v => ({ ...v, [k]: e.target.value }))} />}
          </div>
  )

  return (
    <Modal title={t('Modifier les métadonnées')} onClose={onClose} wide
      footer={<><button className="btn btn-ghost" onClick={onClose}>{t('Annuler')}</button><button className="btn btn-primary" disabled={busy} onClick={() => void save()}>{t('Enregistrer')}</button></>}>
      <p className="mb-4 text-sm text-dim">{t('Dès que vous enregistrez, la fiche est personnalisée : les scans et les recherches automatiques ne la changent plus.')}</p>
      {placed && (
        <div className="mb-5 rounded-xl bg-well p-4">
          <div className="grid gap-4 sm:grid-cols-[minmax(0,1fr)_9rem]">
            <SagaField kind={kind} value={saga} onChange={v => { setSaga(v); setLocks(l => new Set(l).add('saga')) }} authors={target.data.authors} tool={padlock('saga')}
              hint={kind === 'comic' || kind === 'manga' ? t('Aucune : le nom de la série') : undefined} />
            <div>
              <label className="label" htmlFor="ed-volume">{placed.numberKind === 'chapter' && saga.trim() === '' ? t('Chapitre') : placed.numberKind === 'issue' && saga.trim() === '' ? t('Numéro') : t('Tome')}</label>
              <input id="ed-volume" className="input" type="number" step="any" min="0" value={volume} onChange={e => setVolume(e.target.value)} />
            </div>
          </div>
          <div className="mt-4">
            <div className="mb-1.5 flex items-center justify-between"><label className="label mb-0" htmlFor="ed-title">{t('Titre')}</label>{padlock(target.type === 'series' ? 'name' : 'title')}</div>
            <input id="ed-title" className="input" value={values[target.type === 'series' ? 'name' : 'title']} onChange={e => setValues(v => ({ ...v, [target.type === 'series' ? 'name' : 'title']: e.target.value }))} />
          </div>
          <p className="mt-4 text-[.95rem]"><span className="me-2 text-dim">{t('S\'affichera :')}</span><b className="font-semibold"><Title parts={preview} /></b></p>
        </div>
      )}
      {page && kind !== 'podcast' && (target.type === 'series' || alone) && (
        <div className="mb-5 flex flex-wrap items-center gap-x-4 gap-y-2 rounded-xl bg-well p-4">
          <label className="label mb-0" htmlFor="ed-form">{t('Cette page est')}</label>
          <select id="ed-form" className="input w-64" value={form ?? page.formSaid ?? ''} onChange={e => setForm(e.target.value)}>
            <option value="">{page.items.length === 1 ? t('Un livre seul') : t('Automatique')}</option><option value="series">{t('Une série')}</option><option value="saga">{t('Une saga')}</option><option value="trilogy">{t('Une trilogie')}</option>
          </select>
          {page.items.length > 1 && (form ?? page.formSaid ?? '') === '' && <span className="text-sm text-dim">{t('D\'après son nom : {form}', { form: t(FORM_NAMES[page.form]) })}</span>}
        </div>
      )}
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
        {rest.slice(0, 1).map(field)}
        {parts.map(p => (
          <div key={p} className="sm:col-span-2">
            <PeopleField label={partName(p, target.data.kind)} value={people[p] ?? []} onOut={target.type === 'series' && target.data.items.length > 1 ? name => setOut({ part: p, name }) : undefined} onChange={v => { setPeople(n => ({ ...n, [p]: v })); if (!sameNames(v, written[p] ?? [])) setLocks(l => new Set(l).add(p)) }}
              tool={<button onClick={() => toggle(p)} className={`text-xs ${locks.has(p) ? 'text-accent' : 'text-muted hover:text-dim'}`} title={locks.has(p) ? t('Verrouillé') : t('Libre')}>{locks.has(p) ? <Lock size={14} /> : <LockOpen size={14} />}</button>} />
          </div>
        ))}
        {rest.slice(1).map(field)}
        {placed && !alone && saga.trim() !== '' && (
          <div>
            <div className="mb-1.5 flex items-center justify-between"><label className="label mb-0" htmlFor="ed-rank">{t('Place dans « {name} »', { name: seriesName })}</label>{padlock('number')}</div>
            <input id="ed-rank" className="input" type="number" step="any" min="0" value={rank} onChange={e => setRank(e.target.value)} />
          </div>
        )}
      </div>
      <div className="mt-4 flex items-center justify-between rounded-lg bg-well px-3 py-2 text-sm">
        <span>{t('Couverture')}</span>
        <button onClick={() => toggle('cover')} className={locks.has('cover') ? 'text-accent' : 'text-muted'}>{locks.has('cover') ? <Lock size={15} /> : <LockOpen size={15} />}</button>
      </div>
      {custom && <div className="mt-4"><Toggle checked={keep} onChange={setKeep} label={t('Fiche personnalisée')} help={t('Ce qui est écrit, les identifiants et les images restent tels quels. Sans cela, la fiche suit de nouveau les sources, sauf les champs au cadenas fermé.')} /></div>}
      {error && <p className="mt-3 text-sm text-red-400">{error}</p>}
      {out && <PersonOut name={out.name} roles={[({ authors: kind === 'podcast' ? 'host' : 'author', artists: 'artist', narrators: 'narrator', guests: 'guest' } as const)[out.part]]} scopes={scopesOf(target)} onClose={() => setOut(null)} onDone={(_, by) => {
        // It is done already: the field follows, and saving does not send it again.
        const swap = (l: Named[] = []) => (by ? l.map(n => (n.name === out.name ? { name: by } : n)) : l.filter(n => n.name !== out.name))
        setPeople(n => ({ ...n, [out.part]: swap(n[out.part]) })); setWritten(n => ({ ...n, [out.part]: swap(n[out.part]) }))
        for (const k of [['series'], ['item'], ['person'], ['people'], ['shelves']]) void qc.invalidateQueries({ queryKey: k })
      }} />}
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

export function IdentifyDialog({ target, onClose, onApplied }: { target: Target; onClose: () => void; onApplied: () => void }) {
  const kind = kindOf(target)
  const providers = useProviders()
  const known = parseIds(target.data.providerIds)
  const initialName = withoutAuthor(target.type === 'series' ? target.data.name : (target.data.card.title ?? target.data.seriesName), target.data.authors)
  const [name, setName] = useState(initialName)
  const [year, setYear] = useState(String((target.type === 'series' ? target.data.year : target.data.card.year) ?? ''))
  const [author, setAuthor] = useState((target.data.authors ?? '').split(',')[0]?.trim() ?? '')
  const [provider, setProvider] = useState('')
  const [language, setLanguage] = useState('')
  const [ids, setIds] = useState<Record<string, string>>({})
  const [results, setResults] = useState<Candidate[] | null>(null)
  const [busy, setBusy] = useState(false)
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

  const search = async (whole = saga, by = { provider, language }) => {
    setBusy(true); setError(null)
    const from = { provider: by.provider || null, language: by.language || null }
    try {
      const body = whole ? { name, author: author || null, ...from, saga: true } : { name, year: year ? Number(year) : null, author: author || null, ...from, ids: Object.fromEntries(Object.entries(ids).filter(([, v]) => v.trim())) }
      setResults(await api.post<Candidate[]>(`${base(target)}/identify`, body))
    } catch (e) { setError(e instanceof ApiError ? e.message : t('Erreur')) }
    finally { setBusy(false) }
  }
  /** The entry that is looked at next to what is written now. */
  const [chosen, setChosen] = useState<Candidate | null>(null)
  const pname = (k: string) => all.find(p => p.key === k)?.name ?? k
  const choose = (whole: boolean) => { if (whole === saga) return; setSaga(whole); setProvider(''); setResults(null); setError(null); if (whole) void search(true, { provider: '', language }) }
  /** Another source or another language: what is shown is searched again. */
  const switchTo = (by: { provider: string; language: string }) => { setProvider(by.provider); setLanguage(by.language); if (results || busy) void search(saga, by) }
  // An episode and a saga have their name already: the list is there when the dialog opens.
  const episode = target.type === 'item' && kind === 'podcast'
  // eslint-disable-next-line react-hooks/exhaustive-deps
  useEffect(() => { if (episode || saga) void search() }, [])

  return (
    <Modal title={episode ? t('Identifier l\'épisode') : t('Identifier')} onClose={onClose} wide>
      {chosen ? <Compare target={target} c={chosen} saga={saga} language={language} name={[chosen.provider, ...(chosen.also ?? []).map(x => x.provider)].map(pname).join(', ')} onBack={() => setChosen(null)} onApplied={() => { onApplied(); onClose() }} /> : <>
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
          <select className="input" value={provider} onChange={e => switchTo({ provider: e.target.value, language })}>
            <option value="">{t('Tous (dans l\'ordre choisi)')}</option>
            {list.map(p => <option key={p.key} value={p.key} disabled={!p.configured}>{p.name}{p.configured ? '' : ` ${t('(clé manquante)')}`}</option>)}
          </select>
        </div>
        <div className={`sm:col-span-2 ${episode ? 'hidden' : ''}`}>
          <label className="label">{t('Langue')}</label>
          <select className="input" value={language} onChange={e => switchTo({ provider, language: e.target.value })}>
            <option value="">{t('Celle de la bibliothèque')}</option>{LANGUAGES.map(l => <option key={l.id} value={l.id}>{l.name}</option>)}
          </select>
        </div>
        <div className={`flex items-end justify-end ${episode ? 'sm:col-span-4' : 'sm:col-span-2'}`}><button className="btn btn-primary w-full sm:w-auto" disabled={busy}><Search size={17} />{t('Rechercher')}</button></div>
        {language && <p className="text-sm text-dim sm:col-span-6">{t('La fiche choisie garde son titre et son résumé dans cette langue : les deux sont verrouillés.')}</p>}
        <details className={`sm:col-span-6 ${episode || saga ? 'hidden' : ''}`}>
          <summary className="label cursor-pointer select-none">{t('Identifiants connus (facultatif)')}</summary>
          <div className="mt-2 grid gap-2 sm:grid-cols-2">
            {idFields.map(f => (
              <div key={f.key}><label className="text-xs text-dim">{f.label}</label>
                <input className="input h-9" placeholder={known[f.key] ?? ''} value={ids[f.key] ?? ''} onChange={e => setIds(v => ({ ...v, [f.key]: e.target.value }))} /></div>
            ))}
          </div>
        </details>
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
                    <button className="btn btn-primary h-8 px-3 text-xs" onClick={() => setChosen(c)}>{t('Comparer')}</button>
                    {c.url && <a href={c.url} target="_blank" rel="noreferrer" className="text-dim hover:text-accent" title={t('Voir la fiche')}><LinkIcon size={15} /></a>}
                  </div>
                </div>
              </div>
            ))}
          </div>
        </>))}
      </>}
    </Modal>
  )
}

// ------------------------------------------------------------------ images

const ART: { k: ArtKind; name: string; help: string; ratio: string }[] = [
  { k: 'cover', name: 'Couvertures', help: '', ratio: '2 / 3' },
  { k: 'backdrop', name: 'Fonds', help: 'L\u2019image large derrière la page et dans le carrousel.', ratio: '16 / 9' },
  { k: 'banner', name: 'Bandeaux', help: 'Une bande très large, prise à la place du fond sur les grands écrans larges.', ratio: '16 / 5' },
  { k: 'poster', name: 'Affiches', help: 'Une image haute, prise à la place du fond sur un téléphone.', ratio: '2 / 3' },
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
  const [place, setPlace] = useState<'online' | 'books'>('online')
  const books = series ? series.items : [(target.data as ItemDetail).card]
  const art = ART.find(x => x.k === type)!
  const run = async (what: string, act: () => Promise<unknown>) => {
    setBusy(what); setError(null)
    try { await act(); onSet(); onClose() } catch (e) { setError(e instanceof ApiError ? e.message : t('Erreur')) } finally { setBusy(null) }
  }
  const pick = (i: RemoteImage) => run(i.url, () => api.post(`${base(target)}/images/remote`, { url: i.url, kind: type, provider: i.provider, author: i.author, license: i.license, licenseUrl: i.licenseUrl, page: i.page, externalId: i.externalId }))
  const pickLink = () => run('link', () => api.post(`${base(target)}/images/remote`, { url: link.trim(), kind: type }))
  /** Back to what the server draws, until a source has something better. */
  const drawn = () => run('glass', () => api.del(`${base(target)}/backdrop`))
  const has = type === 'banner' ? !!series?.banner : type === 'poster' ? !!series?.poster : false
  return (
    <Modal title={t('Images')} onClose={onClose} wide>
      <div className="mb-3 flex flex-wrap items-center gap-2">
        {series && ART.map(x => <button key={x.k} className={`chip ${type === x.k ? 'chip-accent' : ''}`} aria-pressed={type === x.k} onClick={() => { setType(x.k); setFile(null) }}>{t(x.name)}</button>)}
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
            <button role="tab" aria-selected={place === 'online'} onClick={() => setPlace('online')}><Globe size={16} />{t('En ligne')}</button>
            <button role="tab" aria-selected={place === 'books'} onClick={() => setPlace('books')}><BookImage size={16} />{books.length > 1 ? t('Dans les livres') : t('Dans le livre')}</button>
          </div>
          {place === 'books' ? <FromBooks key={type} books={books} kind={kind} art={type} busy={!!busy} onUse={(itemId, p, crop) => void run('book', () => api.post(`${base(target)}/images/book`, { itemId, page: p.page, path: p.path, kind: type, crop }))} /> : <>
          <OnlinePictures url={base(target)} kind={kind} art={type} ratio={art.ratio} busy={busy} onPick={i => void pick(i)} />
          <form className="mt-6 flex gap-2 border-t border-[var(--hair)] pt-4" onSubmit={e => { e.preventDefault(); if (/^https?:\/\//.test(link.trim())) void pickLink() }}>
            <input className="input h-9" value={link} onChange={e => setLink(e.target.value)} placeholder={t('Ou collez l\'adresse d\'une image')} aria-label={t('Ou collez l\'adresse d\'une image')} />
            <button className="btn btn-ghost h-9 text-sm" disabled={!!busy || !/^https?:\/\//.test(link.trim())}>{t('Utiliser')}</button>
          </form>
          </>}
        </>
      )}
    </Modal>
  )
}

/** Before a picture is sent: who made it, and may it be shown? Both are written under it for everybody; neither is asked for. */
function SendPicture({ file, ratio, busy, onCancel, onSend }: { file: File; ratio: string; busy: boolean; onCancel: () => void; onSend: (form: FormData) => void }) {
  const seen = useRef<HTMLCanvasElement>(null)
  useEffect(() => {
    let gone = false
    createImageBitmap(file).then(b => {
      const c = seen.current
      if (c && !gone) { c.width = b.width; c.height = b.height; c.getContext('2d')?.drawImage(b, 0, 0) }
      b.close()
    }).catch(() => {})
    return () => { gone = true }
  }, [file])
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
      <div className="card-img self-start" style={{ aspectRatio: ratio, maxHeight: '26rem' }}><canvas ref={seen} className="h-full w-full object-cover" /></div>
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
