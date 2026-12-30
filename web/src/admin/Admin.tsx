import { useQuery, useQueryClient } from '@tanstack/react-query'
import { Link, useNavigate, useRouterState } from '@tanstack/react-router'
import { ArrowDown, ArrowUp, Check, Plus, RefreshCw, Save, ShieldAlert, Wand2, Anchor, CirclePause, CircleAlert, Waypoints } from 'lucide-react'
import { Fold } from '../components/Fold'
import { HouseMap } from './House'
import { FONTS } from '../fonts'
import { UpdateNotice } from './UpdateNotice'
import { Coffee } from '../components/Coffee'
import { type LogoStyle, Owl } from '../components/Logo'
import { LogoPicker } from '../components/LogoPicker'
import { ThemeSelect } from '../components/ThemePicker'
import { useEffect, useState } from 'react'
import { api, type LibraryKind } from '../api'
import { Title } from '../components/Title'
import { setTitleOrder, TITLE_ORDER, titleParts, type Titled, type TitlePart } from '../titles'
import { kindIcon } from '../components/Layout'
import { Spinner } from '../components/Modal'
import { locale, t, tn } from '../i18n'
import { ago, Card, CoreSettings, Page, useFlash, type AdminLibrary } from './ui'
import { METADATA_FIELDS, SETTINGS } from './fields'
import { BannersCard, EngineCard, PictureOrders, RatingsCard, UsageCard, CustomProviders, KindOrders, SourceCards } from './Sources'
import { alertCount, useSecurity } from './Security'
import { MailTry } from './Users'
import { CustomCss, HomeSettings, RestartBanner, ServerCard, ServerPaths } from './System'

interface ScanResult { libraryId: number; libraryName: string; startedAt: string; seconds: number; found: number; added: number; updated: number; removed: number; unchanged: number; errors: number; message: string | null }
interface ScanState { round: { all: boolean; asked: number[]; done: number[] }; status: { running: boolean; libraryId: number | null; startedAt: string | null; libraryName: string | null; phase: string; done: number; total: number; currentPath: string | null; last: ScanResult[]; errors: string[] }; queued: number[] }
interface MetaJob { running: boolean; libraryName: string; mode: string; total: number; done: number; matched: number; errors: number; current: string | null; startedAt: string; finishedAt: string | null; unmatched: { id: number; name: string; type: 'series' | 'item' }[] }
interface MetaState { current: MetaJob | null; pending: number[]; history: MetaJob[] }

/** What waits for somebody, each with the way to its page. Nothing waits: nothing is said. */
function Waiting() {
  const { data } = useQuery({ queryKey: ['admin', 'waiting'], queryFn: () => api.get<{ quay: number; paused: number; failed: number }>('api/admin/tasks/waiting'), refetchInterval: 60_000 })
  if (!data || !data.quay && !data.paused && !data.failed) return null
  return (
    <div className="mb-5 flex flex-wrap gap-2">
      {data.quay > 0 && <Link to="/admin/quay" className="chip chip-accent h-9 px-4 text-sm"><Anchor size={15} />{tn('{n} fichier attend sur le quai', '{n} fichiers attendent sur le quai', data.quay)}</Link>}
      {data.paused > 0 && <Link to="/admin/tasks" className="chip h-9 px-4 text-sm"><CirclePause size={15} />{tn('{n} tâche en pause', '{n} tâches en pause', data.paused)}</Link>}
      {data.failed > 0 && <Link to="/admin/tasks" className="chip h-9 px-4 text-sm"><CircleAlert size={15} />{tn('{n} essai raté', '{n} essais ratés', data.failed)}</Link>}
    </div>
  )
}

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
      <Waiting />
      <ServerCard />
      <div className="mb-5"><Fold id="house" icon={<Waypoints size={19} />} title={t('Le trajet des livres')}><HouseMap /></Fold></div>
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
              const Icon = kindIcon(l.kind, l.category, l.rules.icon)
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

// ------------------------------------------------------------------ metadata


type MetaTab = 'sources' | 'pictures' | 'people' | 'rules'

export function AdminMetadata() {
  const qc = useQueryClient()
  const hash = useRouterState({ select: x => x.location.hash }), asked = (['pictures', 'people', 'rules'] as const).find(x => x === hash) ?? 'sources'
  const go = useNavigate(), tab: MetaTab = asked, show = (k: MetaTab) => void go({ to: '/admin/metadata', hash: k, replace: true, resetScroll: false })
  const { flash, node } = useFlash()
  const settings = useQuery({ queryKey: ['admin', 'settings'], queryFn: () => api.get<Record<string, string>>('api/admin/settings') })
  return (
    <Page title={t('Métadonnées')} subtitle={t('Des sources par type, dans l\'ordre choisi, avec leurs clés API. Les sources de secours complètent ce que la principale n\'a pas trouvé.')}>
      <div className="segments mb-6" role="tablist" aria-label={t('Métadonnées')}>
        {([['sources', t('Sources')], ['pictures', t('Droits et images')], ['people', t('Auteurs et œuvres')], ['rules', t('Comportement')]] as const).map(([k, name]) => <button key={k} role="tab" aria-selected={tab === k} onClick={() => show(k)}>{name}</button>)}
      </div>
      {!settings.data ? <Spinner /> : tab === 'sources' ? <>
        <KindOrders flash={flash} />
        <div id="keys"><SourceCards flash={flash} /></div>
        <CustomProviders raw={settings.data['metadata.custom'] ?? '[]'} onSaved={() => { void qc.invalidateQueries({ queryKey: ['admin'] }); flash(t('Enregistré.')) }} />
      </> : tab === 'pictures' ? <>
        <PictureOrders flash={flash} />
        <UsageCard values={settings.data} flash={flash} />
        <BannersCard values={settings.data} flash={flash} />
      </> : tab === 'people' ? <>
        <EngineCard values={settings.data} flash={flash} />
        <RatingsCard values={settings.data} flash={flash} />
      </> : (
        <>
        <TitleOrder value={settings.data[TITLES] ?? ''} flash={flash} />
        <CoreSettings title="Comportement" values={settings.data} onSaved={() => flash(t('Réglages enregistrés.'))} fields={METADATA_FIELDS} />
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

// ------------------------------------------------------------------ settings

export function AdminSettings() {
  const { flash, node } = useFlash()
  const settings = useQuery({ queryKey: ['admin', 'settings'], queryFn: () => api.get<Record<string, string>>('api/admin/settings') })
  const saved = () => flash(t('Enregistré.'))
  return (
    <Page title={t('Réglages')} subtitle={t('Le port et la Base URL se changent avec l\'installateur, ou dans le fichier de configuration.')}>
      <RestartBanner />
      {!settings.data ? <Spinner /> : <>
        {SETTINGS.map(c => <CoreSettings key={c.id} id={c.id} title={c.title} values={settings.data} onSaved={saved} fields={c.fields}>{c.id === 'mail' && <MailTry flash={flash} />}</CoreSettings>)}
        <div id="folders"><ServerPaths onSaved={() => flash(t('Dossiers enregistrés : redémarrez le serveur pour les utiliser.'))} /></div>
      </>}
      {node}
    </Page>
  )
}

/** How the server looks to whoever has chosen nothing: its theme, its logo, its first page, and the style sheet of the house. */
export function AdminLook() {
  const { flash, node } = useFlash()
  const settings = useQuery({ queryKey: ['admin', 'settings'], queryFn: () => api.get<Record<string, string>>('api/admin/settings') })
  const saved = () => flash(t('Enregistré.'))
  return (
    <Page title={t('Apparence')} subtitle={t('Ce que voit quelqu\'un qui n\'a encore rien choisi. Chacun garde ses propres goûts dans son profil.')}>
      {!settings.data ? <Spinner /> : <>
        <div id="default"><Appearance values={settings.data} onSaved={saved} /></div>
        <div id="home"><HomeSettings values={settings.data} onSaved={saved} /></div>
        <CoreSettings title="Taille des rangées" values={settings.data} onSaved={saved} fields={[['home.rowSize', 'Éléments par rangée d\u2019accueil', 'number']]} />
        <div id="css"><CustomCss values={settings.data} onSaved={() => flash(t('CSS enregistré : rechargez la page pour le voir partout.'))} /></div>
      </>}
      {node}
    </Page>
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

