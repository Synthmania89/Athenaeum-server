import { ext, homeOrder, useExt } from '../ext'
import { VersionState } from './UpdateNotice'
import { Owl } from '../components/Logo'
import { useQuery, useQueryClient } from '@tanstack/react-query'
import { ArrowDown, ArrowUp, Database, FolderOpen, HardDrive, Paintbrush, Power, RotateCcw, Save } from 'lucide-react'
import { useEffect, useState } from 'react'
import { api, ApiError } from '../api'
import { useLibraries } from '../components/Layout'
import { Modal } from '../components/Modal'
import { t } from '../i18n'
import { Card, FolderPicker, Toggle } from './ui'

export interface SystemInfo { version: string; os: string; runtime: string; service: boolean; mode: 'windows-service' | 'systemd' | 'container' | 'process'; startedAt: string; restartRequired: boolean; port: number; baseUrl: string; dataDir: string; configFile: string; machine: string }
export const useSystemInfo = () => useQuery({ queryKey: ['admin', 'system'], queryFn: () => api.get<SystemInfo>('api/admin/system/info'), staleTime: 10_000 })

// ------------------------------------------------------------------ restart / shutdown

/** How to start the server again after "Stop", for each way it can run. */
function startHint(mode: SystemInfo['mode'] | undefined) {
  switch (mode) {
    case 'windows-service': return t('Pour le relancer : Services Windows (services.msc) › Athenaeum Server › Démarrer, ou « sc start AthenaeumServer » dans une invite de commandes administrateur.')
    case 'systemd': return t('Pour le relancer : sudo systemctl start athenaeum')
    case 'container': return t('Pour le relancer : docker start avec le nom du conteneur.')
    default: return t('Pour le relancer : lancez AthenaeumServer de nouveau.')
  }
}

/** Restart and Stop: waits for the server to come back, then reloads the page. */
export function useRestart() {
  const [state, setState] = useState<'idle' | 'waiting' | 'stopped' | 'shutdown' | 'late'>('idle')
  const [mode, setMode] = useState<SystemInfo['mode']>()
  const restart = async () => {
    if (!confirm(t('Redémarrer le serveur ? La lecture en cours sera interrompue quelques secondes.'))) return
    const before = await api.get<SystemInfo>('api/admin/system/info').catch(() => null)
    const r = await api.post<{ service: boolean; mode: SystemInfo['mode'] }>('api/admin/system/restart', {})
    setMode(r.mode)
    setState('waiting')
    const started = Date.now()
    const poll = async () => {
      try {
        const now = await api.get<SystemInfo>('api/admin/system/info')
        if (now.startedAt !== before?.startedAt) { location.reload(); return }
      } catch { /* still down */ }
      if (Date.now() - started > 90_000) { setState('late'); return }
      setTimeout(() => void poll(), 2000)
    }
    setTimeout(() => void poll(), 2500)
  }
  const shutdown = async () => {
    if (!confirm(t('Arrêter le serveur ? Plus personne ne pourra lire ni écouter jusqu\'à ce qu\'il soit relancé.'))) return
    const r = await api.post<{ mode: SystemInfo['mode'] }>('api/admin/system/shutdown', {})
    setMode(r.mode)
    setState('shutdown')
  }
  const overlay = state === 'idle' ? null : (
    <div className="fixed inset-0 z-[90] grid place-items-center bg-black/80 p-6 text-center">
      <div className="surface max-w-md p-8">
        <Owl pose={state === 'waiting' ? 'searching' : state === 'shutdown' ? 'asleep' : 'oops'} size={190} className={`mb-4 ${state === 'waiting' ? 'owl-float' : ''}`} />
        <p className="font-semibold">{state === 'waiting' ? t('Redémarrage du serveur…') : state === 'late' ? t('Le serveur ne revient pas.') : t('Le serveur est arrêté.')}</p>
        <p className="mt-2 text-sm text-dim">{state === 'waiting' ? t('La page se rechargera toute seule.') : startHint(mode)}</p>
        {state !== 'waiting' && <button className="btn btn-ghost mt-5" onClick={() => location.reload()}>{t('Recharger la page')}</button>}
      </div>
    </div>
  )
  return { restart, shutdown, overlay }
}

const MODE_LABEL: Record<SystemInfo['mode'], string> = {
  'windows-service': 'Service Windows', systemd: 'Service systemd', container: 'Conteneur', process: 'Programme (console)',
}

/** Dashboard › Server: what runs where, with Restart and Stop. */
export function ServerCard() {
  const info = useSystemInfo()
  const { restart, shutdown, overlay } = useRestart()
  const i = info.data
  const rows: [string, string][] = i ? [
    [t('Version'), `Athenaeum Server ${i.version}`],
    [t('Fonctionne comme'), t(MODE_LABEL[i.mode] ?? i.mode)],
    [t('Machine'), `${i.machine}, ${i.os}`],
    [t('Adresse locale'), `http://localhost:${i.port}${i.baseUrl || ''}`],
    [t('Dossier de données'), i.dataDir],
    [t('Fichier de configuration'), i.configFile],
  ] : []
  return (
    <Card title={t('Serveur')} actions={<>
      <button className="btn btn-ghost h-9" onClick={() => void restart()} disabled={!i}><RotateCcw size={15} />{t('Redémarrer')}</button>
      {/* In Docker, a server that stops by itself is started again: "docker stop" is the way. */}
      {i?.mode !== 'container' && <button className="btn btn-ghost h-9 text-red-300 hover:text-red-200" onClick={() => void shutdown()} disabled={!i}><Power size={15} />{t('Arrêter')}</button>}
    </>}>
      <div className="grid gap-x-8 gap-y-4 sm:grid-cols-2 xl:grid-cols-3">
        {rows.map(([label, value]) => (
          <div key={label} className="min-w-0"><div className="text-sm text-dim">{label}</div><div className="truncate font-medium" title={value}>{value}</div>{label === t('Version') && <div className="text-sm"><VersionState /></div>}</div>
        ))}
      </div>
      {overlay}
    </Card>
  )
}

export function RestartBanner() {
  const info = useSystemInfo()
  const { restart, overlay } = useRestart()
  if (!info.data?.restartRequired) return overlay
  return (
    <div className="mb-5 flex flex-wrap items-center gap-3 rounded-[1.1rem] border border-amber-400/40 bg-amber-400/10 px-5 py-3.5">
      <Power size={18} className="text-amber-300" />
      <span className="flex-1">{t('Des changements prendront effet au prochain redémarrage du serveur.')}</span>
      <button className="btn btn-primary h-9" onClick={() => void restart()}>{t('Redémarrer maintenant')}</button>
      {overlay}
    </div>
  )
}

// ------------------------------------------------------------------ custom CSS

/** Dashboard › General › Custom CSS: applied to every page, the login page too. */
export function CustomCss({ values, onSaved }: { values: Record<string, string>; onSaved: () => void }) {
  const qc = useQueryClient()
  const [css, setCss] = useState(values['ui.customCss'] ?? '')
  const [busy, setBusy] = useState(false)
  const save = async () => {
    setBusy(true)
    try { await api.put('api/admin/settings', { 'ui.customCss': css }); void qc.invalidateQueries({ queryKey: ['auth'] }); void qc.invalidateQueries({ queryKey: ['admin', 'settings'] }); onSaved() }
    finally { setBusy(false) }
  }
  const examples: [string, string][] = [
    [t('Coins carrés'), ':root { --radius: 4px; }\n.rounded-xl, .rounded-2xl { border-radius: 6px !important; }'],
    [t('Thème externe (@import)'), '@import url("https://example.com/theme.css");'],
    [t('Masquer le carrousel'), '.hero { display: none; }'],
  ]
  return (
    <Card title={t('CSS personnalisé')} actions={<button className="btn btn-primary h-9" disabled={busy} onClick={() => void save()}><Save size={15} />{t('Enregistrer')}</button>}>
      <p className="-mt-2 mb-3 text-sm text-dim">{t('Ajouté à toutes les pages pour tous les utilisateurs, page de connexion comprise. Les @import de thèmes externes fonctionnent.')}</p>
      <textarea className="input min-h-[12rem] font-mono text-xs leading-relaxed" spellCheck={false} value={css} onChange={e => setCss(e.target.value)}
        placeholder={'/* ' + t('Votre CSS ici') + ' */\n:root { --accent: #e5a00d; }'} />
      <div className="mt-2 flex flex-wrap items-center gap-1.5 text-xs text-dim">
        <Paintbrush size={13} />{t('Exemples :')}
        {examples.map(([label, code]) => <button key={label} className="chip" onClick={() => setCss(c => (c.trim() ? c.trimEnd() + '\n\n' : '') + code)}>{label}</button>)}
      </div>
    </Card>
  )
}

// ------------------------------------------------------------------ home

const SECTIONS: [string, string][] = [
  ['continue', 'Continuer'], ['upNext', 'À suivre'], ['recentlyAdded', 'Ajouts récents (par bibliothèque)'], ['recentlyUpdated', 'Nouvelles sorties (par bibliothèque)'],
]
export const SPOTLIGHT_SOURCES: [string, string][] = [
  ['random', 'Au hasard'], ['recent', 'Récemment ajoutés'], ['updated', 'Nouvelles sorties'], ['topRated', 'Les mieux notés'],
  ['continue', 'En cours de lecture'], ['unread', 'Pas encore commencés'], ['off', 'Masqué'],
]

export const NEWEST = 'Ce qui est paru en dernier, du plus récent au plus ancien : le dernier épisode d\'un podcast, le dernier tome d\'une série.'
export const ADDED = 'Ce qui vient d\'arriver sur le serveur. Ce qui est arrivé le même jour suit la date de parution.'

/** What the home page shows: the hero at the top and the rows under it, in order. */
export function HomeSettings({ values, onSaved }: { values: Record<string, string>; onSaved: () => void }) {
  const qc = useQueryClient()
  const libs = useLibraries()
  const [source, setSource] = useState(values['home.spotlight'] ?? 'random')
  const [count, setCount] = useState(values['home.spotlightCount'] ?? '8')
  const [banner, setBanner] = useState(values['home.spotlightRequireBanner'] !== 'false')
  const [pool, setPool] = useState<number[]>(() => (values['home.spotlightLibraries'] ?? '').split(',').filter(Boolean).map(Number))
  const initial = (values['home.sections'] ?? 'continue,upNext,recentlyAdded,recentlyUpdated').split(',').filter(Boolean)
  // Those of plugins too, where they stand until somebody moves them. Their scripts may come after this page.
  const told = useExt()
  const shown = homeOrder(initial), rowNames = new Map([...SECTIONS.map(([k, n]) => [k, t(n)] as const), ...ext.home().map(s => [s.id, s.title] as const)])
  const [sections, setSections] = useState<string[]>(() => [...shown, ...[...rowNames.keys()].filter(k => !shown.includes(k))].filter(k => rowNames.has(k)))
  const [on, setOn] = useState<Set<string>>(() => new Set(shown))
  useEffect(() => {
    const late = homeOrder(initial).filter(k => k.startsWith('plugin:') && !sections.includes(k))
    if (late.length === 0) return
    setSections(l => { const n = [...l]; for (const k of late) n.splice(homeOrder(initial).indexOf(k), 0, k); return n })
    setOn(s => new Set([...s, ...late]))
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [told])
  const move = (i: number, d: number) => { const n = [...sections]; const j = i + d; if (j < 0 || j >= n.length) return; [n[i], n[j]] = [n[j], n[i]]; setSections(n) }
  const save = async () => {
    await api.put('api/admin/settings', {
      'home.spotlight': source, 'home.spotlightCount': count, 'home.spotlightRequireBanner': String(banner),
      'home.spotlightLibraries': pool.join(','), 'home.sections': sections.filter(s => on.has(s) || s.startsWith('plugin:')).map(s => (on.has(s) ? s : `-${s}`)).join(','),
    })
    void qc.invalidateQueries({ queryKey: ['home'] }); void qc.invalidateQueries({ queryKey: ['admin', 'settings'] }); onSaved()
  }
  return (
    <Card title={t('Page d\'accueil')} actions={<button className="btn btn-primary h-9" onClick={() => void save()}><Save size={15} />{t('Enregistrer')}</button>}>
      <p className="-mt-2 mb-4 text-sm text-dim">{t('Réglage par défaut pour tout le monde ; chacun peut choisir autre chose dans son profil.')}</p>
      <div className="grid gap-5 md:grid-cols-2">
        <div className="space-y-3">
          <div><label className="label">{t('En tête de l\'accueil (carrousel)')}</label>
            <select className="input" value={source} onChange={e => setSource(e.target.value)}>{SPOTLIGHT_SOURCES.map(([k, l]) => <option key={k} value={k}>{t(l)}</option>)}</select>
            {(source === 'updated' || source === 'recent') && <p className="mt-1.5 text-sm text-dim">{t(source === 'updated' ? NEWEST : ADDED)}</p>}</div>
          <div><label className="label">{t('Nombre de séries')}</label><input className="input w-28" type="number" min={1} max={20} value={count} onChange={e => setCount(e.target.value)} /></div>
          {!['updated', 'recent', 'continue'].includes(source) && <Toggle checked={banner} onChange={setBanner} label={t('Les séries avec une bannière d\'abord')} help={t('Chaque bibliothèque en donne une à tour de rôle. Sans bannière, la couverture floutée sert de fond.')} />}
          <div>
            <label className="label">{t('Bibliothèques du carrousel')}</label>
            <div className="flex flex-wrap gap-1.5">
              <button className={`chip ${pool.length === 0 ? 'chip-accent' : ''}`} onClick={() => setPool([])}>{t('Toutes')}</button>
              {libs.data?.map(({ library: l }) => (
                <button key={l.id} className={`chip ${pool.includes(l.id) ? 'chip-accent' : ''}`} onClick={() => setPool(p => p.includes(l.id) ? p.filter(x => x !== l.id) : [...p, l.id])}>{l.name}</button>
              ))}
            </div>
          </div>
        </div>
        <div>
          <label className="label">{t('Rangées, dans l\'ordre')}</label>
          {sections.map((k, i) => (
            <div key={k} className="mb-1 flex items-center gap-2 rounded-lg bg-well px-2 py-1.5 text-sm">
              <input type="checkbox" className="accent-[var(--accent)]" checked={on.has(k)} onChange={e => setOn(s => { const n = new Set(s); if (e.target.checked) n.add(k); else n.delete(k); return n })} />
              <span className={`flex-1 ${on.has(k) ? '' : 'text-dim line-through'}`}>{rowNames.get(k) ?? k}</span>
              <button className="text-dim hover:text-accent disabled:opacity-20" disabled={i === 0} onClick={() => move(i, -1)}><ArrowUp size={14} /></button>
              <button className="text-dim hover:text-accent disabled:opacity-20" disabled={i === sections.length - 1} onClick={() => move(i, 1)}><ArrowDown size={14} /></button>
            </div>
          ))}
        </div>
      </div>
    </Card>
  )
}

// ------------------------------------------------------------------ paths

interface Paths { dataDir: string; metadataDir: string; cacheDir: string; metadataCustom: boolean; cacheCustom: boolean; logDir: string; pluginsDir: string; database: string; configFile: string; configWritable: boolean; pending: { from: string; to: string }[] }

/** Administration › Paths: where the server keeps its data, images and cache. */
export function ServerPaths({ onSaved }: { onSaved: () => void }) {
  const qc = useQueryClient()
  const paths = useQuery({ queryKey: ['admin', 'paths'], queryFn: () => api.get<Paths>('api/admin/system/paths') })
  const [edit, setEdit] = useState(false)
  const { restart, overlay } = useRestart()
  const p = paths.data
  return (
    <Card title={t('Dossiers du serveur')} actions={<>
      <button className="btn btn-ghost h-9" onClick={() => setEdit(true)} disabled={!p}><FolderOpen size={15} />{t('Changer…')}</button>
      <button className="btn btn-ghost h-9" onClick={() => void restart()}><Power size={15} />{t('Redémarrer')}</button>
    </>}>
      <p className="-mt-2 mb-4 text-sm text-dim">{t('Base de données, réglages, plugins et journaux dans le dossier de données ; couvertures et bannières dans le dossier des métadonnées ; pages extraites dans le cache.')}</p>
      {p && (
        <div className="grid gap-x-6 gap-y-2 text-sm md:grid-cols-2">
          {([
            [t('Données (base, réglages, plugins)'), p.dataDir], [t('Métadonnées (images)'), p.metadataDir], [t('Cache'), p.cacheDir],
            [t('Plugins'), p.pluginsDir], [t('Journaux'), p.logDir], [t('Base de données'), p.database], [t('Fichier de configuration'), p.configFile],
          ] as [string, string][]).map(([label, value]) => (
            <div key={label} className="min-w-0"><div className="text-xs text-dim">{label}</div><div className="truncate font-mono text-xs" title={value}>{value}</div></div>
          ))}
        </div>
      )}
      {p && p.pending.length > 0 && (
        <div className="mt-4 rounded-lg bg-amber-400/10 p-3 text-xs">
          <div className="mb-1 font-semibold text-amber-300">{t('Déplacement prévu au prochain démarrage :')}</div>
          {p.pending.map(m => <div key={m.from + m.to} className="truncate font-mono">{m.from} → {m.to}</div>)}
        </div>
      )}
      {edit && p && <PathsDialog p={p} onClose={() => setEdit(false)} onSaved={() => { void qc.invalidateQueries({ queryKey: ['admin'] }); onSaved() }} />}
      {overlay}
    </Card>
  )
}

interface FolderInfo { exists: boolean; hasDatabase: boolean; libraries?: number; users?: number; plugins?: number; databaseBytes?: number; lastWrite?: string; current: boolean }

function PathsDialog({ p, onClose, onSaved }: { p: Paths; onClose: () => void; onSaved: () => void }) {
  const [data, setData] = useState(p.dataDir)
  const [meta, setMeta] = useState(p.metadataCustom ? p.metadataDir : '')
  const [cache, setCache] = useState(p.cacheCustom ? p.cacheDir : '')
  const [move, setMove] = useState(true)
  const [existing, setExisting] = useState<'use' | 'replace'>('use')
  const [found, setFound] = useState<FolderInfo | null>(null)
  const [browse, setBrowse] = useState<null | ((v: string) => void)>(null)
  const [error, setError] = useState<string | null>(null)
  const [busy, setBusy] = useState(false)
  // Look into the chosen data folder: an older Athenaeum folder is reused as it is (libraries, settings, plugins).
  useEffect(() => {
    const dir = data.trim()
    if (!dir) { setFound(null); return }
    const timer = setTimeout(() => {
      api.get<FolderInfo>(`api/admin/system/paths/inspect?dir=${encodeURIComponent(dir)}`).then(setFound).catch(() => setFound(null))
    }, 350)
    return () => clearTimeout(timer)
  }, [data])
  const other = !!found?.hasDatabase && !found.current
  const save = async () => {
    if (other && existing === 'replace' && !confirm(t('Les données de ce dossier seront mises de côté dans un sous-dossier backup-… et remplacées par celles du serveur actuel. Continuer ?'))) return
    setBusy(true); setError(null)
    try { await api.put('api/admin/system/paths', { dataDir: data, metadataDir: meta, cacheDir: cache, move, existing: other ? existing : undefined }); onSaved(); onClose() }
    catch (e) { setError(e instanceof ApiError ? e.message : t('Erreur')) }
    finally { setBusy(false) }
  }
  const field = (label: string, value: string, set: (v: string) => void, placeholder: string, help: string) => (
    <div>
      <label className="label">{label}</label>
      <div className="flex gap-2">
        <input className="input flex-1 font-mono text-xs" value={value} placeholder={placeholder} onChange={e => set(e.target.value)} />
        <button className="btn btn-ghost btn-icon" onClick={() => setBrowse(() => set)} title={t('Parcourir…')}><HardDrive size={16} /></button>
      </div>
      <p className="mt-1 text-xs text-dim">{help}</p>
    </div>
  )
  const existingNote = other && found && (
    <div className="rounded-xl border border-accent/40 bg-accent-soft p-3 text-sm">
      <div className="mb-1 flex items-center gap-2 font-semibold"><Database size={15} className="text-accent" />{t('Ce dossier contient déjà un serveur Athenaeum')}</div>
      <p className="text-xs text-dim">{t('{l} bibliothèque(s), {u} utilisateur(s), {p} plugin(s) · base modifiée le {d}', { l: found.libraries ?? 0, u: found.users ?? 0, p: found.plugins ?? 0, d: found.lastWrite ? new Date(found.lastWrite).toLocaleString() : '?' })}</p>
      <div className="mt-2 space-y-1.5">
        <label className="flex cursor-pointer items-start gap-2"><input type="radio" className="mt-1" checked={existing === 'use'} onChange={() => setExisting('use')} />
          <span><span className="font-medium">{t('Utiliser ces données')}</span> <span className="text-xs text-dim">{t('(recommandé) : ses bibliothèques, comptes, réglages et plugins reviennent après le redémarrage. Les données actuelles restent où elles sont.')}</span></span></label>
        <label className="flex cursor-pointer items-start gap-2"><input type="radio" className="mt-1" checked={existing === 'replace'} onChange={() => setExisting('replace')} />
          <span><span className="font-medium">{t('Remplacer par les données actuelles')}</span> <span className="text-xs text-dim">{t(': les anciennes sont mises de côté dans un sous-dossier backup-…')}</span></span></label>
      </div>
    </div>
  )
  return (
    <Modal title={t('Dossiers du serveur')} onClose={onClose}
      footer={<><button className="btn btn-ghost" onClick={onClose}>{t('Annuler')}</button><button className="btn btn-primary" disabled={busy || !data.trim() || !p.configWritable} onClick={() => void save()}><Save size={16} />{t('Enregistrer')}</button></>}>
      <div className="space-y-4">
        {field(t('Dossier de données'), data, setData, '', t('Base de données, réglages, plugins, journaux. Un disque local rapide (SSD) de préférence.'))}
        {field(t('Dossier des métadonnées'), meta, setMeta, t('Vide = dans le dossier de données'), t('Couvertures, bannières et avatars ; peut aller sur un autre disque.'))}
        {field(t('Dossier du cache'), cache, setCache, t('Vide = cache dans le dossier de données'), t('Pages extraites des RAR/7z et PDF ; peut être effacé sans risque.'))}
        {existingNote}
        {!(other && existing === 'use') && <Toggle checked={move} onChange={setMove} label={t('Déplacer les fichiers existants')} help={t('Fait au prochain démarrage, avant d\'ouvrir la base. Sinon, le serveur repart de dossiers vides.')} />}
        {!p.configWritable && <p className="text-sm text-red-400">{t('Le fichier de configuration n\'est pas modifiable par le serveur : {f}', { f: p.configFile })}</p>}
        <p className="text-xs text-dim">{t('Les nouveaux dossiers sont enregistrés dans {f} et utilisés après un redémarrage.', { f: p.configFile })}</p>
        {error && <p className="text-sm text-red-400">{error}</p>}
      </div>
      {browse && <FolderPicker onClose={() => setBrowse(null)} onPick={v => { browse(v); setBrowse(null) }} />}
    </Modal>
  )
}
