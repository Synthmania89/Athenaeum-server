import { useQuery, useQueryClient } from '@tanstack/react-query'
import { Link } from '@tanstack/react-router'
import { ArrowDown, ArrowUp, Pencil, Plus, SlidersHorizontal, RefreshCw, Save, Trash2, Wand2, KeyRound, Copy, Library as LibIcon, Check, Eye, EyeOff, X, ShieldAlert, ShieldCheck, LockOpen } from 'lucide-react'
import { FONTS } from '../fonts'
import { Avatar } from '../components/Avatar'
import { UpdateNotice } from './UpdateNotice'
import { Coffee } from '../components/Coffee'
import { OwlPicker } from '../components/OwlPicker'
import { LOGO_STYLES, logoUrl, type LogoStyle, Owl } from '../components/Logo'
import { getTheme, logoPalette } from '../theme'
import { ThemeSelect } from '../components/ThemePicker'
import { useEffect, useState } from 'react'
import { api, ApiError, kindLabel, type LibraryKind } from '../api'
import { Title } from '../components/Title'
import { setTitleOrder, TITLE_ORDER, titleParts, type Titled, type TitlePart } from '../titles'
import { kindIcon } from '../components/Layout'
import { countBooks } from '../components/Shelf'
import { ViewDialog } from '../components/ShelfDialogs'
import { FoldersButton } from './Folders'
import { ReviewButton } from './Review'
import { useMe } from '../auth'
import { Modal, Spinner } from '../components/Modal'
import { locale, t, tn } from '../i18n'
import { ago, Card, CoreSettings, Page, Toggle, useFlash, type AdminLibrary } from './ui'
import { emptyLib, LibraryDialog, type LibraryDraft } from './LibraryDialog'
import { BannersCard, DoublesCard, EngineCard, PictureOrders, RatingsCard, UsageCard, CustomProviders, KindOrders, SourceCards } from './Sources'
import { alertCount, SecurityCard, SecurityDialog, PasswordDialog, useSecurity } from './Security'
import { CustomCss, HomeSettings, RestartBanner, ServerCard, ServerPaths } from './System'

interface ScanResult { libraryId: number; libraryName: string; startedAt: string; seconds: number; found: number; added: number; updated: number; removed: number; unchanged: number; errors: number; message: string | null }
interface ScanState { round: { all: boolean; asked: number[]; done: number[] }; status: { running: boolean; libraryId: number | null; startedAt: string | null; libraryName: string | null; phase: string; done: number; total: number; currentPath: string | null; last: ScanResult[]; errors: string[] }; queued: number[] }
interface MetaJob { running: boolean; libraryName: string; mode: string; total: number; done: number; matched: number; errors: number; current: string | null; startedAt: string; finishedAt: string | null; unmatched: { id: number; name: string; type: 'series' | 'item' }[] }
interface MetaState { current: MetaJob | null; pending: number[]; history: MetaJob[] }

// ------------------------------------------------------------------ dashboard

export function AdminDashboard() {
  const qc = useQueryClient()
  const { flash, node } = useFlash()
  const health = useQuery({ queryKey: ['health'], queryFn: () => api.get<{ version: string; uptimeSeconds: number; os: string }>('api/health') })
  const libs = useQuery({ queryKey: ['admin', 'libraries'], queryFn: () => api.get<AdminLibrary[]>('api/admin/libraries') })
  const scan = useQuery({ queryKey: ['admin', 'scan'], queryFn: () => api.get<ScanState>('api/admin/scan/status'), refetchInterval: q => (q.state.data?.status.running || (q.state.data?.queued.length ?? 0) > 0 ? 1500 : 10000) })
  const meta = useQuery({ queryKey: ['admin', 'meta'], queryFn: () => api.get<MetaState>('api/admin/metadata/status'), refetchInterval: q => (q.state.data?.current ? 2000 : 15000) })
  useEffect(() => { if (!scan.data?.status.running) void qc.invalidateQueries({ queryKey: ['admin', 'libraries'] }) }, [scan.data?.status.running, qc])

  const scanLib = async (id: number | null, force: boolean) => {
    await api.post(id == null ? `api/admin/scan?force=${force}` : `api/admin/libraries/${id}/scan?force=${force}`)
    flash(force ? t('Scan complet lancé.') : t('Scan lancé.')); void scan.refetch()
  }
  const metaLib = async (id: number, mode: 'missing' | 'replaceAll') => {
    await api.post(`api/admin/libraries/${id}/metadata/refresh?mode=${mode}`)
    flash(t('Recherche de métadonnées lancée.')); void meta.refetch()
  }
  const st = scan.data?.status
  const job = meta.data?.current
  const round = scan.data?.round, busy = !!st?.running || (scan.data?.queued.length ?? 0) > 0

  return (
    <Page title={t('Tableau de bord')} subtitle={health.data ? t('Athenaeum Server {v} · en marche depuis {h} h {m} min · {os}', { v: health.data.version, h: Math.floor(health.data.uptimeSeconds / 3600), m: Math.floor((health.data.uptimeSeconds % 3600) / 60), os: health.data.os }) : undefined}
      actions={<><button className="btn btn-ghost" onClick={() => void scanLib(null, false)}><RefreshCw size={16} className={busy ? 'animate-spin' : ''} />{t('Scanner tout')}</button><Link to="/admin/libraries" className="btn btn-primary"><Plus size={16} />{t('Bibliothèque')}</Link></>}>
      <RestartBanner />
      <UpdateNotice />
      <SecurityNotice />
      <ServerCard />
      <div className="grid gap-5 md:grid-cols-2">
        <Card title={t('Scan')} actions={round && busy ? <span className="chip chip-accent h-7">{round.all ? t('Toutes les bibliothèques') : round.asked.length > 1 ? t('{n} bibliothèques', { n: round.asked.length }) : t('Une bibliothèque')}</span> : undefined}>
          {st?.running ? (
            <div>
              <div className="flex items-center gap-4">
                <Owl pose="searching" size={92} className="!mx-0 shrink-0" />
                <div className="min-w-0 flex-1">
                  <div className="truncate text-[1.15rem] font-bold">{st.libraryName}</div>
                  <div className="text-sm text-dim">{t(PHASES[st.phase] ?? st.phase)}{st.total > 0 && <span className="ms-2 tabular-nums">{st.done} / {st.total}</span>}</div>
                  <div className={`meter mt-2.5 ${st.total ? '' : 'meter-wait'}`}><span style={{ width: `${st.total ? (st.done / st.total) * 100 : 35}%` }} /></div>
                </div>
              </div>
              {st.currentPath && <div className="mt-3 truncate font-mono text-xs text-dim" title={st.currentPath} dir="ltr">{st.currentPath}</div>}
              {round && round.asked.length > 1 && <Round round={round} on={st.libraryId} libs={libs.data ?? []} part={st.total ? st.done / st.total : 0} />}
            </div>
          ) : <p className="text-sm text-dim">{scan.data?.queued.length ? t('{n} en attente', { n: scan.data.queued.length }) : t('Aucun scan en cours')}.</p>}
          {(st?.errors.length ?? 0) > 0 && (
            <details className="mt-3 text-xs"><summary className="cursor-pointer text-red-300">{t('Erreurs récentes : {n}', { n: st!.errors.length })}</summary>
              <div className="mt-2 max-h-40 space-y-1 overflow-y-auto font-mono text-dim">{st!.errors.map((e, n) => <div key={n}>{e}</div>)}</div></details>
          )}
        </Card>
        <Card title={t('Métadonnées en ligne')}>
          {job ? (
            <div>
              <div className="mb-2 flex justify-between text-sm"><span>{job.libraryName}</span><span className="tabular-nums text-dim">{job.done}/{job.total}, {t('{n} trouvées', { n: job.matched })}</span></div>
              <div className="meter"><span style={{ width: `${job.total ? (job.done / job.total) * 100 : 0}%` }} /></div>
              {job.current && <div className="mt-2 truncate text-xs text-dim">{job.current}</div>}
            </div>
          ) : <p className="text-sm text-dim">{t('Aucune recherche en cours.')}</p>}
          {meta.data?.history.slice(0, 3).map(h => (
            <details key={h.startedAt} className="mt-3 text-sm">
              <summary className="cursor-pointer">{t('{name} : {matched}/{total} identifiées', { name: h.libraryName, matched: h.matched, total: h.total })} <span className="text-xs text-dim">{ago(h.finishedAt)}</span></summary>
              {h.unmatched.length > 0 && <div className="mt-2 max-h-40 space-y-1 overflow-y-auto">{h.unmatched.map(u => (
                <Link key={`${u.type}${u.id}`} to={u.type === 'series' ? '/series/$id' : '/item/$id'} params={{ id: String(u.id) }} className="flex items-center gap-2 text-xs text-dim hover:text-accent"><Wand2 size={12} />{u.name}</Link>
              ))}</div>}
            </details>
          ))}
        </Card>
      </div>
      <Card title={t('Bibliothèques')}>
        {libs.isLoading ? <Spinner /> : (
          <div className="divide-y divide-[var(--hair)]">
            {libs.data?.map(l => {
              const Icon = kindIcon(l.kind, l.category)
              const last = st?.last.find(r => r.libraryId === l.id)
              const on = st?.running && st.libraryId === l.id, wait = scan.data?.queued.indexOf(l.id) ?? -1, just = !on && wait < 0 && busy && round?.done.includes(l.id)
              return (
                <div key={l.id} data-on={on} aria-busy={on} className={`lib-row flex flex-wrap items-center gap-x-4 gap-y-3 py-4 ${on ? '' : 'first:pt-0 last:pb-0'}`}>
                  <div className="relative grid h-12 w-12 shrink-0 place-items-center rounded-2xl bg-accent-soft text-accent"><Icon size={23} />{on && <span className="lib-ring" />}</div>
                  <div className="min-w-0 flex-[1_1_13rem]">
                    <div className="flex flex-wrap items-center gap-2 text-[1.05rem] font-semibold"><Link to="/library/$id" params={{ id: String(l.id) }} className="hover:text-accent">{l.name}</Link>{!l.visible && <span className="chip h-6 text-xs">{t('masquée')}</span>}{l.adult && <span className="chip h-6 text-xs">{t('adulte')}</span>}</div>
                    {on ? <div className="mt-1 max-w-md"><div className="flex justify-between gap-3 text-sm font-semibold text-accent"><span>{t(PHASES[st!.phase] ?? st!.phase)}</span>{st!.total > 0 && <span className="tabular-nums">{st!.done} / {st!.total}</span>}</div><div className={`meter mt-1.5 !h-[.3rem] ${st!.total ? '' : 'meter-wait'}`}><span style={{ width: `${st!.total ? st!.done / st!.total * 100 : 35}%` }} /></div></div>
                      : wait >= 0 ? <div className="text-sm font-semibold">{t('En attente')}{wait > 0 && <span className="ms-1.5 font-normal text-dim">{tn('après {n} autre', 'après {n} autres', wait)}</span>}</div>
                        : just ? <div className="flex items-center gap-1.5 text-sm text-accent"><Check size={15} />{t('Terminé')}<span className="text-dim">{last && changesOf(last)}</span></div>
                          : <div className="text-sm text-dim" title={last ? `${last.seconds.toFixed(1)} s, +${last.added} ~${last.updated} -${last.removed}` : undefined}>{t('scan {when}', { when: ago(l.lastScanAt) })}{last && last.errors > 0 && <span className="text-red-300">, {t('erreurs : {n}', { n: last.errors })}</span>}</div>}
                    {l.besideError && <div className="text-sm text-dim">{t('Fiches et images dans les dossiers :')} {t(l.besideError)}</div>}
                  </div>
                  <dl className="flex gap-6 text-sm"><Count n={l.items} what={l.kind === 'podcast' ? t('épisodes') : l.kind === 'comic' || l.kind === 'manga' ? t('tomes') : t('livres')} /></dl>
                  <div className="flex flex-wrap gap-2 max-sm:w-full">
                    <button className="btn btn-ghost h-9 px-3.5 text-sm" onClick={() => void scanLib(l.id, false)}>{t('Scanner')}</button>
                    <button className="btn btn-ghost h-9 px-3.5 text-sm" onClick={() => void scanLib(l.id, true)} title={t('Relit tous les fichiers')}>{t('Scan complet')}</button>
                    {l.fetchMetadata && <button className="btn btn-ghost h-9 px-3.5 text-sm" onClick={() => void metaLib(l.id, 'missing')}>{t('Métadonnées')}</button>}
                  </div>
                </div>
              )
            })}
          </div>
        )}
      </Card>
      <Coffee className="mt-14" />
      {node}
    </Page>
  )
}

const PHASES: Record<string, string> = { discovering: 'Lecture des dossiers', reading: 'Lecture des livres', finalizing: 'Rangement', idle: 'Aucun scan en cours' }
/** "3 new, 1 gone" */
const changesOf = (r: ScanResult) => [r.added > 0 && t('{n} de plus', { n: r.added }), r.updated > 0 && t('{n} relus', { n: r.updated }), r.removed > 0 && t('{n} de moins', { n: r.removed })].filter(Boolean).join(', ') || t('rien de nouveau')

/** The libraries of one scan, each with its part of the line. */
function Round({ round, on, libs, part }: { round: ScanState['round']; on: number | null; libs: AdminLibrary[]; part: number }) {
  return (
    <div className="mt-5">
      <p className="mb-2 text-sm font-semibold">{t('{n} sur {total} terminées', { n: round.done.length, total: round.asked.length })}</p>
      <ol className="round" style={{ gridTemplateColumns: `repeat(${round.asked.length}, minmax(0, 1fr))` }}>
        {round.asked.map(id => { const l = libs.find(x => x.id === id), done = round.done.includes(id); return <li key={id} title={l?.name} data-state={done ? 'done' : on === id ? 'on' : 'wait'}><i><b style={{ width: done ? '100%' : on === id ? `${Math.max(8, part * 100)}%` : 0 }} /></i><span>{l?.name}</span></li> })}
      </ol>
    </div>
  )
}

const Count = ({ n, what }: { n: number; what: string }) => <div className="min-w-14"><dd className="text-xl font-bold tabular-nums leading-tight">{n.toLocaleString(locale())}</dd><dt className="text-dim">{what}</dt></div>

// ------------------------------------------------------------------ libraries

export function AdminLibraries() {
  const qc = useQueryClient()
  const { flash, node } = useFlash()
  const libs = useQuery({ queryKey: ['admin', 'libraries'], queryFn: () => api.get<AdminLibrary[]>('api/admin/libraries') })
  const [editing, setEditing] = useState<LibraryDraft | null>(null)
  const [view, setView] = useState<number | null>(null)
  const reload = () => { void qc.invalidateQueries({ queryKey: ['admin', 'libraries'] }); void qc.invalidateQueries({ queryKey: ['libraries'] }); void qc.invalidateQueries({ queryKey: ['home'] }) }
  const move = async (index: number, dir: number) => {
    const ids = libs.data!.map(l => l.id); const j = index + dir
    if (j < 0 || j >= ids.length) return
    ;[ids[index], ids[j]] = [ids[j], ids[index]]
    await api.put('api/admin/libraries/order', ids); reload()
  }
  const remove = async (l: AdminLibrary) => {
    if (!confirm(t('Supprimer la bibliothèque « {name} » ? Les fichiers ne sont pas touchés ; la progression de lecture de cette bibliothèque est perdue.', { name: l.name }))) return
    await api.del(`api/admin/libraries/${l.id}`); reload(); flash(t('Bibliothèque supprimée.'))
  }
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
      {libs.isLoading ? <Spinner /> : libs.data?.map((l, n) => {
        const Icon = kindIcon(l.kind, l.category)
        return (
          <div key={l.id} className="surface mb-3 flex flex-wrap items-center gap-4 p-4">
            <div className="flex flex-col">
              <button className="text-dim hover:text-accent disabled:opacity-20" disabled={n === 0} title={t('Monter')} aria-label={t('Monter')} onClick={() => void move(n, -1)}><ArrowUp size={16} /></button>
              <button className="text-dim hover:text-accent disabled:opacity-20" disabled={n === libs.data.length - 1} title={t('Descendre')} aria-label={t('Descendre')} onClick={() => void move(n, 1)}><ArrowDown size={16} /></button>
            </div>
            <div className="grid h-12 w-12 place-items-center rounded-2xl bg-accent-soft text-accent"><Icon size={23} /></div>
            <div className="min-w-0 flex-[1_1_9rem]">
              <div className="flex flex-wrap items-center gap-2 text-[1.05rem] font-semibold">{l.name}{!l.visible && <span className="chip h-6 text-xs">{t('masquée')}</span>}</div>
              <div className="text-sm text-dim">{kindLabel(l.kind, l.category)}, {countBooks(l.items, l.kind)}</div>
              {l.paths.map(x => <div key={x} className="truncate font-mono text-xs text-dim" title={x}>{x}</div>)}
            </div>
            <div className="flex flex-wrap gap-2 max-sm:w-full max-sm:justify-end">
              {l.kind !== 'podcast' && <FoldersButton id={l.id} />}
              <ReviewButton id={l.id} />
              <button className="btn btn-ghost h-9" onClick={() => setView(l.id)}><SlidersHorizontal size={16} />{t('Présentation')}</button>
              <button className="btn btn-ghost h-9" onClick={() => setEditing({ ...l })}><Pencil size={16} />{t('Modifier')}</button>
              <button className="btn btn-danger btn-icon h-9 w-9" onClick={() => void remove(l)} title={t('Supprimer')} aria-label={t('Supprimer')}><Trash2 size={16} /></button>
            </div>
          </div>
        )
      })}
      {view != null && <ViewDialog id={view} onClose={() => setView(null)} />}
      {editing && <LibraryDialog lib={editing} onClose={() => setEditing(null)} onSaved={msg => { reload(); flash(msg) }} />}
      {node}
    </Page>
  )
}

// ------------------------------------------------------------------ metadata


type MetaTab = 'sources' | 'pictures' | 'people' | 'rules'

export function AdminMetadata() {
  const qc = useQueryClient()
  const asked = () => (['pictures', 'people', 'rules'] as const).find(x => location.hash === `#${x}`) ?? 'sources'
  const [tab, setTab] = useState<MetaTab>(asked)
  useEffect(() => { const go = () => setTab(asked()); window.addEventListener('hashchange', go); return () => window.removeEventListener('hashchange', go) }, [])
  const show = (k: MetaTab) => { setTab(k); history.replaceState(history.state, '', `${location.pathname}#${k}`) }
  const { flash, node } = useFlash()
  const settings = useQuery({ queryKey: ['admin', 'settings'], queryFn: () => api.get<Record<string, string>>('api/admin/settings') })
  return (
    <Page title={t('Métadonnées')} subtitle={t('Des sources par type, dans l\'ordre choisi, avec leurs clés API. Les sources de secours complètent ce que la principale n\'a pas trouvé.')}>
      <div className="segments mb-6" role="tablist" aria-label={t('Métadonnées')}>
        {([['sources', t('Sources')], ['pictures', t('Droits et images')], ['people', t('Auteurs et œuvres')], ['rules', t('Comportement')]] as const).map(([k, name]) => <button key={k} role="tab" aria-selected={tab === k} onClick={() => show(k)}>{name}</button>)}
      </div>
      {!settings.data ? <Spinner /> : tab === 'sources' ? <>
        <KindOrders flash={flash} />
        <SourceCards flash={flash} />
        <CustomProviders raw={settings.data['metadata.custom'] ?? '[]'} onSaved={() => { void qc.invalidateQueries({ queryKey: ['admin'] }); flash(t('Enregistré.')) }} />
      </> : tab === 'pictures' ? <>
        <PictureOrders flash={flash} />
        <UsageCard values={settings.data} flash={flash} />
        <BannersCard values={settings.data} flash={flash} />
      </> : tab === 'people' ? <>
        <EngineCard values={settings.data} flash={flash} />
        <RatingsCard values={settings.data} flash={flash} />
        <DoublesCard />
      </> : (
        <>
        <TitleOrder value={settings.data[TITLES] ?? ''} flash={flash} />
        <CoreSettings title={t('Comportement')} values={settings.data} onSaved={() => flash(t('Réglages enregistrés.'))} fields={[
          ['metadata.autoAfterScan', 'Chercher après chaque scan', 'bool', 'Les nouvelles séries et les nouveaux livres sont identifiés automatiquement.'],
          ['metadata.autoMatchScore', 'Score minimal de correspondance automatique (50-100)', 'number', 'En dessous, l\u2019entrée reste à identifier à la main.'],
          ['metadata.aggregate', 'Compléter avec les sources de secours', 'bool', 'MangaDex donne le résumé français, AniList ajoute la bannière et la note.'],
          ['metadata.replaceCovers', 'Remplacer les couvertures des fichiers', 'bool', 'Sinon, seules les séries sans couverture en reçoivent une.'],
          ['metadata.updateTitle', 'Renommer les séries avec le titre du fournisseur', 'bool'],
          ['metadata.retryDays', 'Réessayer les non-identifiées après (jours)', 'number'],
        ]} />
        </>
      )}
      {node}
    </Page>
  )
}

const TITLES = 'titles.order'
const PART_NAMES: Record<TitlePart, [string, string]> = { saga: ['Saga ou trilogie', 'À défaut, le nom de la série.'], volume: ['Tome', 'Sa place dans la saga.'], title: ['Titre', 'Le sien, sans le nom de la saga.'] }
const SAMPLES: { it: Titled; kind: LibraryKind; series: string }[] = [
  { it: { title: 'The Mysterious Island', saga: 'Captain Nemo', sagaNumber: 3, number: 7, numberKind: 'volume', numberLabel: null, fileName: '', isSpecial: false }, kind: 'book', series: 'Voyages extraordinaires' },
  { it: { title: 'Down the Rabbit-Hole', number: 1, numberKind: 'chapter', numberLabel: null, fileName: '', isSpecial: false }, kind: 'comic', series: 'Alice' },
]

/** What is read first in the name of a book, everywhere: its saga, its volume or its title. */
function TitleOrder({ value, flash }: { value: string; flash: (s: string) => void }) {
  const qc = useQueryClient()
  const saved = value.split(',').filter((x): x is TitlePart => x in PART_NAMES)
  const [order, setOrder] = useState<TitlePart[]>(saved.length === 3 ? saved : TITLE_ORDER)
  const [busy, setBusy] = useState(false)
  const move = (i: number, d: number) => setOrder(o => { const n = [...o]; [n[i], n[i + d]] = [n[i + d], n[i]]; return n })
  const save = async () => {
    setBusy(true)
    try { await api.put('api/admin/settings', { [TITLES]: order.join(',') }); setTitleOrder(order); await qc.invalidateQueries({ queryKey: ['auth'] }); void qc.invalidateQueries(); flash(t('Réglages enregistrés.')) }
    finally { setBusy(false) }
  }
  return (
    <Card title={t('Titres des livres')} actions={<button className="btn btn-primary h-9" disabled={busy} onClick={() => void save()}><Save size={15} />{t('Enregistrer')}</button>}>
      <p className="-mt-2 mb-4 max-w-[75ch] text-sm text-dim">{t('Ce qui se lit en premier, en deuxième et en troisième, pour les livres, les livres audio, les BD et les mangas. Les livres seuls dans leur dossier se rangent aussi dans cet ordre.')}</p>
      <div className="grid gap-5 lg:grid-cols-2">
        <ol className="grid content-start gap-1.5">
          {order.map((k, i) => (
            <li key={k} className="flex items-center gap-3 rounded-lg bg-well px-3 py-2">
              <span className="w-4 text-center font-semibold tabular-nums text-accent">{i + 1}</span>
              <span className="min-w-0 flex-1"><b className="block font-semibold">{t(PART_NAMES[k][0])}</b><span className="block text-[.84rem] text-dim">{t(PART_NAMES[k][1])}</span></span>
              <button className="btn btn-icon h-8 w-8 text-dim hover:text-accent disabled:opacity-20" disabled={i === 0} title={t('Monter')} aria-label={t('Monter')} onClick={() => move(i, -1)}><ArrowUp size={16} /></button>
              <button className="btn btn-icon h-8 w-8 text-dim hover:text-accent disabled:opacity-20" disabled={i === 2} title={t('Descendre')} aria-label={t('Descendre')} onClick={() => move(i, 1)}><ArrowDown size={16} /></button>
            </li>
          ))}
        </ol>
        <div className="rounded-lg bg-well p-4" aria-live="polite">
          <div className="label">{t('Aperçu')}</div>
          {SAMPLES.map(s => <p key={s.series} className="mt-2 text-lg font-bold leading-snug"><Title parts={titleParts(s.it, { series: s.series, kind: s.kind, order })} /></p>)}
        </div>
      </div>
    </Card>
  )
}

/** On the dashboard, only when somebody may be trying to get in. */
function SecurityNotice() {
  const { data } = useSecurity()
  if (!data?.alerts) return null
  return (
    <Link to="/admin/users" className="surface mb-5 flex items-center gap-3 p-4 ring-1 ring-amber-500/50 hover:ring-amber-500">
      <ShieldAlert size={22} className="shrink-0 text-amber-500" /><b className="min-w-0 flex-1">{t('Alertes de sécurité')}</b><span className="chip bg-amber-500/25">{alertCount(data.alerts)}</span>
    </Link>
  )
}

// ------------------------------------------------------------------ users

interface AdminUser { id: number; username: string; role: string; firstSeenAt: string; lastSeenAt: string; local: boolean; disabled: boolean; hiddenOnLogin: boolean; seesAdult: boolean; adultInBanner: boolean; avatar: string | null; lockedUntil: string | null; alerts: number; access: Record<string, boolean> }

export function AdminUsers() {
  const me = useMe()
  const qc = useQueryClient()
  const { flash, node } = useFlash()
  const users = useQuery({ queryKey: ['admin', 'users'], queryFn: () => api.get<AdminUser[]>('api/admin/users') })
  const libs = useQuery({ queryKey: ['admin', 'libraries'], queryFn: () => api.get<AdminLibrary[]>('api/admin/libraries') })
  const [adding, setAdding] = useState(false)
  const [picking, setPicking] = useState<AdminUser | null>(null)
  const reload = () => { void qc.invalidateQueries({ queryKey: ['admin', 'users'] }); void qc.invalidateQueries({ queryKey: ['me'] }) }
  const setAvatar = async (u: AdminUser, file: File) => {
    const form = new FormData(); form.append('file', file)
    try { await api.post(`api/admin/accounts/${u.id}/avatar`, form); reload(); flash(t('Avatar enregistré.')) } catch (e) { flash(e instanceof ApiError ? e.message : t('Erreur'), 'error') }
  }
  const setOwl = async (u: AdminUser, owl: string) => {
    try { await api.put(`api/admin/accounts/${u.id}/avatar`, { owl }); reload(); flash(t('Avatar enregistré.')) } catch (e) { flash(e instanceof ApiError ? e.message : t('Erreur'), 'error') }
  }
  const update = async (u: AdminUser, body: { role?: string; disabled?: boolean; hiddenOnLogin?: boolean; allowAdult?: boolean; adultInBanner?: boolean }) => {
    try { await api.put(`api/admin/accounts/${u.id}`, body); reload(); flash(t('Enregistré.')) } catch (e) { flash(e instanceof ApiError ? e.message : t('Erreur'), 'error') }
  }
  const setAccess = async (u: AdminUser, libId: number, value: boolean | null) => { await api.put(`api/admin/users/${u.id}/access`, { [libId]: value }); reload() }
  const [changing, setChanging] = useState<AdminUser | null>(null)
  const [watching, setWatching] = useState<AdminUser | null>(null)
  const unlock = async (u: AdminUser) => {
    try { await api.post(`api/admin/accounts/${u.id}/unlock`); reload(); void qc.invalidateQueries({ queryKey: ['admin', 'security'] }); flash(t('Compte débloqué.')) } catch (e) { flash(e instanceof ApiError ? e.message : t('Erreur'), 'error') }
  }
  const remove = async (u: AdminUser) => {
    if (!confirm(t('Supprimer le compte local « {name} » et sa progression ?', { name: u.username }))) return
    try { await api.del(`api/admin/accounts/${u.id}`); reload(); flash(t('Compte supprimé.')) } catch (e) { flash(e instanceof ApiError ? e.message : t('Erreur'), 'error') }
  }
  return (
    <Page title={t('Utilisateurs')} subtitle={t('Comptes de ce serveur et, si un portail est configuré, ceux qui s\'y connectent. Pour chacun : les bibliothèques ouvertes et le droit au contenu 18+.')}
      actions={<button className="btn btn-primary" onClick={() => setAdding(true)}><Plus size={16} />{t('Compte local')}</button>}>
      <SecurityCard onSeen={reload} />
      {users.isLoading || !libs.data ? <Spinner /> : users.data?.map(u => (
        <section key={u.id} className={`surface mb-4 p-5 sm:p-6 ${u.disabled ? 'opacity-70' : ''}`}>
          <div className="mb-5 flex flex-wrap items-center gap-x-4 gap-y-4">
            <button className="rounded-full ring-2 ring-transparent transition hover:ring-accent" title={t('Changer l\'avatar')} aria-label={t('Changer l\'avatar')} onClick={() => setPicking(u)}><Avatar name={u.username} k={u.avatar} size={60} /></button>
            <div className="min-w-0 flex-[1_1_12rem]">
              <h2 className="flex flex-wrap items-center gap-2 text-xl font-bold leading-tight">{u.username}{u.role === 'admin' && <span className="chip chip-accent h-6 text-xs">{t('Administrateur')}</span>}{u.disabled && <span className="chip h-6 text-xs">{t('désactivé')}</span>}
                {u.lockedUntil && <span className="chip h-6 bg-red-500/20 text-xs">{t('Bloqué jusqu\'à {time}', { time: new Date(u.lockedUntil).toLocaleTimeString(locale(), { hour: '2-digit', minute: '2-digit' }) })}</span>}
                {u.alerts > 0 && <button className="chip h-6 gap-1 bg-amber-500/25 text-xs hover:bg-amber-500/40" onClick={() => setWatching(u)}><ShieldAlert size={13} />{alertCount(u.alerts)}</button>}</h2>
              <p className="mt-0.5 text-sm text-dim">{u.local ? t('compte local') : t('portail')}, {t('vu {when}', { when: ago(u.lastSeenAt) })}</p>
            </div>
            <div className="flex flex-wrap gap-2">
              {u.id !== me.id && <button className="btn btn-ghost h-9 px-3.5 text-sm" onClick={() => void update(u, { role: u.role === 'admin' ? 'user' : 'admin' })}>{u.role === 'admin' ? t('Retirer admin') : t('Rendre admin')}</button>}
              <button className="btn btn-ghost h-9 px-3.5 text-sm" title={t('Sur la page de connexion')} onClick={() => void update(u, { hiddenOnLogin: !u.hiddenOnLogin })}>{u.hiddenOnLogin ? <EyeOff size={15} /> : <Eye size={15} />}{u.hiddenOnLogin ? t('Caché à la connexion') : t('Visible à la connexion')}</button>
              {u.id !== me.id && <button className="btn btn-ghost h-9 px-3.5 text-sm" onClick={() => void update(u, { disabled: !u.disabled })}>{u.disabled ? t('Activer') : t('Désactiver')}</button>}
              {u.lockedUntil && <button className="btn btn-primary h-9 px-3.5 text-sm" onClick={() => void unlock(u)}><LockOpen size={15} />{t('Débloquer')}</button>}
              <button className="btn btn-ghost h-9 px-3.5 text-sm" onClick={() => setWatching(u)}><ShieldCheck size={15} />{t('Sécurité')}</button>
              {u.local && <button className="btn btn-ghost h-9 px-3.5 text-sm" onClick={() => setChanging(u)}><KeyRound size={15} />{t('Mot de passe')}</button>}
              {u.local && u.id !== me.id && <button className="btn btn-danger btn-icon h-9 w-9" title={t('Supprimer')} aria-label={t('Supprimer')} onClick={() => void remove(u)}><Trash2 size={15} /></button>}
            </div>
          </div>
          <div className="space-y-4">
            <div>
            <Toggle checked={u.seesAdult} onChange={v => void update(u, { allowAdult: v })} label={t('Peut voir le contenu 18+')} help={t('Séries classées 18+ dans toutes les bibliothèques, et bibliothèques adultes. Sans ce droit, elles n\'apparaissent nulle part pour ce compte.')} />
              {u.seesAdult && <div className="ms-6"><Toggle checked={u.adultInBanner} onChange={v => void update(u, { adultInBanner: v })} label={t('Aussi dans le carrousel de l\'accueil')} /></div>}
            </div>
            <div>
              <div className="label">{t('Bibliothèques')}</div>
              <div className="flex flex-wrap gap-2">
                {libs.data.map(l => {
                  const usual = !l.adult || u.seesAdult
                  const rule = u.access[String(l.id)]
                  const allowed = rule ?? usual
                  return (
                    <button key={l.id} type="button" role="switch" aria-checked={allowed} onClick={() => void setAccess(u, l.id, !allowed === usual ? null : !allowed)}
                      className={`chip h-8 gap-1.5 px-3 ${allowed ? 'chip-accent' : 'text-dim line-through decoration-1 opacity-70'}`} title={allowed ? t('Ouverte : cliquez pour la fermer à ce compte') : t('Fermée : cliquez pour l\'ouvrir à ce compte')}>
                      {allowed ? <Check size={14} strokeWidth={3} /> : <X size={14} strokeWidth={3} />}{l.name}{l.adult && <span className="rounded bg-well px-1 text-[10px] font-bold no-underline">18+</span>}
                    </button>
                  )
                })}
              </div>
            </div>
          </div>
        </section>
      ))}
      {picking && <OwlPicker value={picking.avatar} onPick={owl => setOwl(picking, owl)} onPhoto={f => setAvatar(picking, f)} onClose={() => setPicking(null)} />}
      {changing && <PasswordDialog id={changing.id} name={changing.username} onClose={() => setChanging(null)} onSaved={() => { reload(); flash(t('Mot de passe changé.')) }} />}
      {watching && <SecurityDialog id={watching.id} name={watching.username} onClose={() => { setWatching(null); reload() }} />}
      {adding && <NewUserDialog onClose={() => setAdding(false)} onSaved={() => { reload(); flash(t('Compte créé.')) }} />}
      {node}
    </Page>
  )
}

function NewUserDialog({ onClose, onSaved }: { onClose: () => void; onSaved: () => void }) {
  const [username, setUsername] = useState('')
  const [password, setPassword] = useState('')
  const [admin, setAdmin] = useState(false)
  const [error, setError] = useState<string | null>(null)
  const save = async () => {
    try { await api.post('api/admin/accounts', { username, password, role: admin ? 'admin' : 'user' }); onSaved(); onClose() }
    catch (e) { setError(e instanceof ApiError ? e.message : t('Erreur')) }
  }
  return (
    <Modal title={t('Nouveau compte local')} onClose={onClose} footer={<><button className="btn btn-ghost" onClick={onClose}>{t('Annuler')}</button><button className="btn btn-primary" onClick={() => void save()}>{t('Créer')}</button></>}>
      <div className="space-y-4">
        <div><label className="label">{t('Nom d\'utilisateur')}</label><input className="input" value={username} onChange={e => setUsername(e.target.value)} /></div>
        <div><label className="label">{t('Mot de passe')}</label><input className="input" type="password" value={password} onChange={e => setPassword(e.target.value)} /></div>
        <Toggle checked={admin} onChange={setAdmin} label={t('Administrateur')} />
        {error && <p className="text-sm text-red-400">{error}</p>}
      </div>
    </Modal>
  )
}

// ------------------------------------------------------------------ settings

export function AdminSettings() {
  const { flash, node } = useFlash()
  const settings = useQuery({ queryKey: ['admin', 'settings'], queryFn: () => api.get<Record<string, string>>('api/admin/settings') })
  if (!settings.data) return <Page title={t('Réglages')}><Spinner /></Page>
  return (
    <Page title={t('Réglages')} subtitle={t('Le port et la Base URL se changent avec l\'installateur, ou dans le fichier de configuration.')}>
      <RestartBanner />
      <CoreSettings title={t('Général')} values={settings.data} onSaved={() => flash(t('Enregistré.'))} fields={[
        ['site.name', 'Nom du serveur', 'text', 'Affiché sur la page de connexion et dans l\u2019onglet du navigateur.'], ['home.rowSize', 'Éléments par rangée d\u2019accueil', 'number'],
        ['updates.check', 'Dire quand une nouvelle version du serveur est sortie', 'bool', 'Le tableau de bord le demande à GitHub, deux fois par jour au plus. Rien n\u2019est envoyé, rien ne s\u2019installe tout seul.'],
        ['login.quick', 'Connexion rapide avec un code', 'bool', 'Un appareil déjà connecté donne un code à taper sur le nouveau. Un code sert une fois et dure quelques minutes.'],
        ['login.showProfiles', 'Montrer les membres sur la page de connexion', 'bool', 'Chacun choisit son nom puis tape son mot de passe. Toute personne qui ouvre l\u2019adresse du serveur voit alors les noms et les photos.'],
        ['apps.others', 'Ouvrir la bibliothèque aux autres applications', 'bool', 'Mihon, KOReader et les lecteurs OPDS se connectent avec le nom et le mot de passe de chacun. Les adresses sont dans le profil.'],
        ['podcasts.hours', 'Chercher les nouveaux épisodes de podcasts toutes les (heures)', 'number'],
        ['auth.portalUrl', 'Adresse d\u2019un portail de connexion (facultatif)', 'text', 'Ajoute un bouton « Se connecter par… » sur la page de connexion (authentification unique).'],
        ['auth.portalName', 'Nom du portail', 'text'],
      ]} />
      <Appearance values={settings.data} onSaved={() => flash(t('Enregistré.'))} />
      <CustomCss values={settings.data} onSaved={() => flash(t('CSS enregistré : rechargez la page pour le voir partout.'))} />
      <HomeSettings values={settings.data} onSaved={() => flash(t('Enregistré.'))} />
      <CoreSettings title={t('Scan')} values={settings.data} onSaved={() => flash(t('Enregistré.'))} fields={[
        ['scan.intervalHours', 'Scan automatique toutes les (heures)', 'number'], ['scan.threads', 'Fichiers lus en parallèle', 'number'],
        ['scan.watchFolders', 'Surveiller les dossiers', 'bool', 'Un ajout ou une suppression déclenche un scan 60 s plus tard.'],
      ]} />
      <CoreSettings title={t('Images et lecture')} values={settings.data} onSaved={() => flash(t('Enregistré.'))} fields={[
        ['thumb.widths', 'Largeurs des vignettes (px)', 'text', 'Générées au scan, servies avec un cache d\u2019un an.'], ['thumb.quality', 'Qualité WebP des vignettes', 'number'],
        ['reader.pageQuality', 'Qualité des pages redimensionnées', 'number'], ['cache.pagesMaxGb', 'Cache des pages (Go)', 'number', 'Pages déjà prêtes : à la taille des écrans, ou sorties des archives et des PDF.'],
      ]} />
      <ServerPaths onSaved={() => flash(t('Dossiers enregistrés : redémarrez le serveur pour les utiliser.'))} />
      {node}
    </Page>
  )
}

/** The three logos, in the colours of a theme. */
export function LogoPicker({ theme, value, onPick }: { theme: string; value: LogoStyle; onPick: (s: LogoStyle) => void }) {
  const bg = getTheme(theme).bg, palette = logoPalette(theme)
  return (
    <div className="grid gap-2 sm:grid-cols-3">
      {LOGO_STYLES.map(s => (
        <button key={s.id} onClick={() => onPick(s.id)} className={`choice !p-2.5 !text-center text-sm ${value === s.id ? 'choice-on' : ''}`}>
          <span className="mb-1.5 flex h-16 items-center justify-center rounded-lg" style={{ background: bg }}>
            <img src={logoUrl(palette, s.id, 'mark')} alt="" className="h-12 w-12" /><img src={logoUrl(palette, s.id, 'small')} alt="" className="h-9 min-w-0 object-contain" />
          </span>{t(s.name)}
        </button>
      ))}
    </div>
  )
}

function Appearance({ values, onSaved }: { values: Record<string, string>; onSaved: () => void }) {
  const qc = useQueryClient()
  const [font, setFont] = useState(values['ui.font'] ?? 'Outfit')
  const [theme, setTheme] = useState(values['ui.theme'] ?? 'dark-cinema')
  const [logo, setLogo] = useState<LogoStyle>((values['ui.logo'] as LogoStyle) ?? 'rainbow')
  const save = async () => { await api.put('api/admin/settings', { 'ui.font': font, 'ui.theme': theme, 'ui.logo': logo }); void qc.invalidateQueries({ queryKey: ['auth'] }); onSaved() }
  return (
    <Card title={t('Apparence par défaut')} actions={<button className="btn btn-primary h-9" onClick={() => void save()}><Save size={15} />{t('Enregistrer')}</button>}>
      <p className="-mt-2 mb-4 text-sm text-dim">{t('Police et thème des nouveaux visiteurs et de la page de connexion ; chacun peut changer les siens dans son profil.')}</p>
      <div className="grid gap-4 md:grid-cols-2">
        <div><label className="label">{t('Police')}</label>
          <select className="input" value={font} onChange={e => setFont(e.target.value)}>{FONTS.map(f => <option key={f.id} value={f.id}>{f.name}{f.note ? ` (${t(f.note)})` : ''}</option>)}</select>
          <p className="mt-2 text-lg leading-snug" style={{ fontFamily: FONTS.find(f => f.id === font)?.family }}>{t('Il était une fois une chouette qui lisait toute la nuit.')}</p></div>
        <div><label className="label">{t('Thème')}</label>
          <ThemeSelect value={theme} onChange={setTheme} /></div>
      </div>
      <label className="label mt-4">{t('Logo')}</label>
      <LogoPicker theme={theme} value={logo} onPick={setLogo} />
    </Card>
  )
}

// ------------------------------------------------------------------ API keys

interface ApiKeyRow { id: number; name: string; prefix: string; createdAt: string; lastUsedAt: string | null; owner: string | null }

/** Dashboard → API Keys. A key acts as the admin who created it. */
export function AdminApiKeys() {
  const qc = useQueryClient()
  const { flash, node } = useFlash()
  const keys = useQuery({ queryKey: ['admin', 'apikeys'], queryFn: () => api.get<ApiKeyRow[]>('api/admin/apikeys') })
  const [name, setName] = useState('')
  const [created, setCreated] = useState<{ name: string; key: string } | null>(null)
  const create = async () => {
    const r = await api.post<{ name: string; key: string }>('api/admin/apikeys', { name })
    setCreated(r); setName(''); void qc.invalidateQueries({ queryKey: ['admin', 'apikeys'] })
  }
  const revoke = async (k: ApiKeyRow) => {
    if (!confirm(t('Révoquer la clé « {name} » ? Les applications qui l\'utilisent n\'auront plus accès.', { name: k.name }))) return
    await api.del(`api/admin/apikeys/${k.id}`); void qc.invalidateQueries({ queryKey: ['admin', 'apikeys'] }); flash(t('Clé révoquée.'))
  }
  const base = new URL(document.baseURI)
  return (
    <Page title={t('Clés API')} subtitle={t('Pour les applications et les scripts : en-tête X-Api-Key, ou ?api_key= dans l\'adresse. Une clé agit avec les droits de l\'administrateur qui l\'a créée.')}>
      <Card title={t('Nouvelle clé')}>
        <div className="flex flex-wrap gap-2">
          <input className="input h-10 flex-1" placeholder={t('Nom de l\'application')} value={name} onChange={e => setName(e.target.value)} />
          <button className="btn btn-primary" disabled={!name.trim()} onClick={() => void create()}><Plus size={16} />{t('Créer')}</button>
        </div>
        <p className="mt-3 font-mono text-xs text-dim">curl -H "X-Api-Key: …" {base.origin}{base.pathname}api/libraries</p>
      </Card>
      {keys.isLoading ? <Spinner /> : (keys.data?.length ?? 0) === 0 ? <p className="py-8 text-center text-dim">{t('Aucune clé.')}</p> : keys.data!.map(k => (
        <div key={k.id} className="surface mb-3 flex flex-wrap items-center gap-4 p-4">
          <KeyRound size={18} className="text-accent" />
          <div className="min-w-0 flex-1">
            <div className="font-semibold">{k.name}</div>
            <div className="text-xs text-dim"><span className="font-mono">{k.prefix}…</span> · {k.owner} · {t('utilisée {when}', { when: ago(k.lastUsedAt) })}</div>
          </div>
          <button className="btn btn-danger h-8 px-3 text-xs" onClick={() => void revoke(k)}>{t('Révoquer')}</button>
        </div>
      ))}
      {created && (
        <Modal title={t('Clé créée : {name}', { name: created.name })} onClose={() => setCreated(null)} footer={<button className="btn btn-primary" onClick={() => setCreated(null)}>{t('Terminé')}</button>}>
          <p className="mb-3 text-sm text-dim">{t('Copiez-la maintenant : elle ne sera plus affichée.')}</p>
          <div className="flex items-center gap-2 rounded-lg bg-well p-3">
            <code className="flex-1 break-all text-sm">{created.key}</code>
            <button className="btn btn-ghost btn-icon h-9 w-9" onClick={() => { void navigator.clipboard?.writeText(created.key); flash(t('Copiée.')) }}><Copy size={16} /></button>
          </div>
        </Modal>
      )}
      {node}
    </Page>
  )
}
