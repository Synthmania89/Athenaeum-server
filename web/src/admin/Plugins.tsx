import { useQuery, useQueryClient } from '@tanstack/react-query'
import { Link, useNavigate } from '@tanstack/react-router'
import { ArrowUpCircle, Copy, Download, Link as LinkIcon, Package, Plus, Power, RefreshCw, Settings2, Store, Trash2, Upload } from 'lucide-react'
import { useRef, useState } from 'react'
import type React from 'react'
import { api, ApiError } from '../api'
import { Modal, Spinner } from '../components/Modal'
import { ext, said, useExt } from '../ext'
import { getLang, t, tm } from '../i18n'
import { RestartBanner } from './System'
import { Page, PluginCard, useFlash, type PluginInfo } from './ui'

interface Installed { id: string; name: string; version: string; description: string | null; source: string; folder: string | null; builtIn: boolean; enabled: boolean; loaded: boolean; pendingRemoval: boolean; error: string | null; repository: string | null; hasSettings: boolean; pendingVersion: string | null; logo: string | null }
interface Update { id: string; name: string; installed: string; version: string; repository: string; changelog: string | null; changelogs: Record<string, string> | null; need: string | null }
interface Done { name: string; version: string; previous: string | null }
interface CatalogEntry { repository: string; repositoryName: string; guid: string; name: string; description: string | null; overview: string | null; owner: string | null; category: string | null; texts: Record<string, { overview?: string; description?: string }> | null; imageUrl: string | null; versions: { version: string; changelog: string | null; targetAbi: string | null; timestamp: string | null }[]; installedVersion: string | null }
interface Repo { name: string; url: string }
/** A manifest is in English; these are the kinds that ours and the example use. */
const KINDS: Record<string, string> = { Reading: 'Lecture|books', Library: 'Bibliothèque', Interface: 'Interface', Devices: 'Appareils', Services: 'Services', Requests: 'Demandes', Example: 'Exemple', Social: 'Social' }

/** The square picture of a plugin: logo.webp in its zip, imageUrl in a repository. */
function Logo({ src, size = 92 }: { src: string | null; size?: number }) {
  const [broken, setBroken] = useState(false)
  return src && !broken
    ? <img src={src} alt="" width={size} height={size} onError={() => setBroken(true)} className="shrink-0 rounded-[22%] object-cover" style={{ width: size, height: size }} />
    : <div className="grid shrink-0 place-items-center rounded-[22%] bg-accent-soft text-accent" style={{ width: size, height: size }}><Package size={size * .45} /></div>
}

const problem = (e: { error?: string; need?: string }) => `${t(e.error ?? 'Erreur')}${e.need ? ` (${t('version {v} ou plus', { v: e.need })})` : ''}`

/** Administration › Plugins: installed, catalog from repositories, repositories, and a zip upload. */
export function AdminPlugins() {
  useExt()
  const navigate = useNavigate()
  const qc = useQueryClient()
  const { flash, node } = useFlash()
  const [tab, setTab] = useState<'installed' | 'catalog' | 'repos'>('installed')
  const installed = useQuery({ queryKey: ['admin', 'plugins', 'installed'], queryFn: () => api.get<{ restartRequired: boolean; folder: string; plugins: Installed[] }>('api/admin/plugins/installed') })
  const plugins = useQuery({ queryKey: ['admin', 'plugins'], queryFn: () => api.get<PluginInfo[]>('api/admin/plugins') })
  const [settingsFor, setSettingsFor] = useState<PluginInfo | null>(null)
  const file = useRef<HTMLInputElement>(null)
  const reload = () => { void qc.invalidateQueries({ queryKey: ['admin'] }) }
  const updates = useQuery({ queryKey: ['admin', 'plugins', 'updates'], queryFn: () => api.get<{ updates: Update[]; errors: { repository: string; error: string }[] }>('api/admin/plugins/updates'), staleTime: 60_000 })
  const [checking, setChecking] = useState(false)
  const [updating, setUpdating] = useState<string | null>(null)
  const ready = (updates.data?.updates ?? []).filter(u => !u.need)

  const say = (d: Done) => flash(d.previous && d.previous !== d.version ? t('« {name} » passe de {a} à {b} au prochain redémarrage.', { name: t(d.name), a: d.previous, b: d.version })
    : t('« {name} » installé : redémarrez le serveur pour le charger.', { name: t(d.name) }))
  const check = async () => {
    setChecking(true)
    try {
      const r = await api.get<{ updates: Update[]; errors: { repository: string; error: string }[] }>('api/admin/plugins/updates?refresh=true')
      qc.setQueryData(['admin', 'plugins', 'updates'], r)
      if (r.errors.length) flash(`${r.errors[0].repository} : ${tm(r.errors[0].error)}`, 'error')
      else flash(r.updates.length ? t('{n} mise(s) à jour disponible(s).', { n: r.updates.length }) : t('Tous les plugins sont à jour.'))
    } catch (e) { flash(e instanceof ApiError ? e.message : t('Erreur'), 'error') } finally { setChecking(false) }
  }
  const update = async (list: Update[]) => {
    for (const u of list) {
      setUpdating(u.id)
      try { say(await api.post<Done>('api/admin/plugins/install', { repository: u.repository, guid: u.id, version: u.version })) }
      catch (e) { flash(e instanceof ApiError ? e.message : t('Erreur'), 'error') }
    }
    setUpdating(null); reload()
  }

  const upload = async (f: File) => {
    const form = new FormData(); form.append('file', f)
    try {
      const res = await fetch('api/admin/plugins/upload', { method: 'POST', body: form, credentials: 'same-origin' })
      const j = await res.json().catch(() => ({}))
      if (!res.ok) { flash(problem(j), 'error'); return }
      say(j as Done); reload()
    } finally { if (file.current) file.current.value = '' }
  }
  const toggle = async (p: Installed) => { await api.post(`api/admin/plugins/${encodeURIComponent(p.folder!)}/enabled?enabled=${!p.enabled}`, {}); reload() }
  const remove = async (p: Installed) => {
    if (!confirm(t('Désinstaller « {name} » ? Le dossier du plugin sera supprimé au prochain redémarrage.', { name: p.name }))) return
    await api.del(`api/admin/plugins/${encodeURIComponent(p.folder!)}`); reload(); flash(t('Plugin désinstallé.'))
  }

  return (
    <Page title={t('Plugins')} subtitle={t('Des extensions qui ajoutent des sources de métadonnées, des thèmes, des tâches ou des pages. Un changement demande un redémarrage.')}
      actions={<>
        <input ref={file} type="file" accept=".zip" className="hidden" onChange={e => { const f = e.target.files?.[0]; if (f) void upload(f) }} />
        <button className="btn btn-ghost" disabled={checking} onClick={() => void check()}><RefreshCw size={16} className={checking ? 'animate-spin' : ''} />{t('Chercher des mises à jour')}</button>
        <button className="btn btn-primary" onClick={() => file.current?.click()}><Upload size={16} />{t('Installer un .zip')}</button>
      </>}>
      <RestartBanner />
      <div className="segments mb-6" role="tablist">
        {([['installed', t('Installés'), Package], ['catalog', t('Catalogue'), Store], ['repos', t('Dépôts'), Download]] as const).map(([k, label, Icon]) => (
          <button key={k} role="tab" aria-selected={tab === k} onClick={() => setTab(k)}><Icon size={16} />{label}{k === 'installed' && ready.length > 0 && <span className="grid h-5 min-w-5 place-items-center rounded-full bg-accent px-1 text-xs font-bold text-on-accent">{ready.length}</span>}</button>
        ))}
      </div>

      {tab !== 'installed' && <AddLink flash={flash} onRepository={() => setTab('catalog')} onInstalled={d => { say(d); reload(); setTab('installed') }} />}

      {tab === 'installed' && (installed.isLoading ? <Spinner /> : (
        <>
          {ready.length > 1 && (
            <div className="surface mb-4 flex flex-wrap items-center gap-3 p-4">
              <ArrowUpCircle size={20} className="text-accent" /><span className="flex-1 text-sm font-semibold">{t('{n} mise(s) à jour disponible(s).', { n: ready.length })}</span>
              <button className="btn btn-primary h-9" disabled={!!updating} onClick={() => void update(ready)}>{t('Tout mettre à jour')}</button>
            </div>
          )}
          <div className="grid gap-4 lg:grid-cols-2">
            {installed.data?.plugins.map(p => {
              const u = updates.data?.updates.find(x => x.id.toLowerCase() === p.id.toLowerCase())
              const setup = p.loaded && p.enabled ? ext.setup(p.id) : null
              return (
                <article key={p.id + (p.folder ?? '')} className="surface flex flex-col p-5">
                  <div className="flex gap-4">
                    <Logo src={p.logo} />
                    <div className="min-w-0 flex-1">
                      <div className="flex items-start gap-2">
                        <h3 className="min-w-0 flex-1 font-bold leading-tight" title={p.id}>{said(p.name)}</h3>
                        {p.builtIn ? <span className="chip">{t('Intégré')}</span>
                          : p.pendingRemoval ? <span className="chip text-amber-300">{t('Suppression au redémarrage')}</span>
                          : !p.enabled ? <span className="chip">{t('Désactivé')}</span>
                          : p.loaded ? <span className="chip chip-accent">{t('Actif')}</span>
                          : <span className="chip text-amber-300">{t('Au prochain démarrage')}</span>}
                      </div>
                      <div className="mt-0.5 text-xs font-semibold text-dim">{t('Version {v}', { v: p.version })}{p.pendingVersion && <span className="text-accent"> → {t('{v} au prochain démarrage', { v: p.pendingVersion })}</span>}</div>
                      {p.description && <p className="mt-1.5 line-clamp-3 text-xs leading-relaxed text-dim" title={said(p.description)}>{said(p.description)}</p>}
                    </div>
                  </div>
                  {p.error && <p className="mt-2 text-xs text-red-400">{p.error}</p>}
                  {setup?.todo && <p className="mt-3 flex items-start gap-2 rounded-lg bg-accent-soft p-3 text-xs leading-relaxed"><Settings2 size={14} className="mt-px shrink-0 text-accent" />{setup.todo}</p>}
                  {u && !p.pendingRemoval && (
                    <div className="mt-3 rounded-lg bg-accent-soft p-3 text-xs">
                      <div className="flex flex-wrap items-center gap-2">
                        <span className="flex-1 font-semibold text-fg">{t('La version {v} est sortie.', { v: u.version })}</span>
                        {u.need ? <span className="text-dim">{t('Elle demande Athenaeum Server {v}.', { v: u.need })}</span>
                          : <button className="btn btn-primary h-8 text-xs" disabled={!!updating} onClick={() => void update([u])}><ArrowUpCircle size={14} />{updating === u.id ? '…' : t('Mettre à jour')}</button>}
                      </div>
                      {u.changelog && <p className="mt-1.5 leading-relaxed text-dim">{u.changelogs?.[getLang()] ?? u.changelog}</p>}
                    </div>
                  )}
                  <div className="mt-auto flex flex-wrap gap-2 pt-4">
                    {setup && <button className={`btn ${setup.todo ? 'btn-primary' : 'btn-ghost'} h-8 text-xs`} onClick={() => (setup.path ? void navigate({ to: setup.path }) : setup.run?.())}><Settings2 size={14} />{t('Configurer')}</button>}
                    {p.hasSettings && !p.builtIn && <button className="btn btn-ghost h-8 text-xs" onClick={() => setSettingsFor(plugins.data?.find(x => x.id === p.id) ?? null)}><Settings2 size={14} />{t('Réglages')}</button>}
                    {p.builtIn && <Link to="/admin/metadata" className="btn btn-ghost h-8 text-xs"><Settings2 size={14} />{t('Sources et clés')}</Link>}
                    {p.folder && !p.pendingRemoval && <button className="btn btn-ghost h-8 text-xs" onClick={() => void toggle(p)}><Power size={14} />{p.enabled ? t('Désactiver') : t('Activer')}</button>}
                    {p.folder && !p.pendingRemoval && <button className="btn btn-danger h-8 text-xs" onClick={() => void remove(p)}><Trash2 size={14} />{t('Désinstaller')}</button>}
                  </div>
                </article>
              )
            })}
          </div>
          <p className="mt-4 text-xs text-dim">{t('Dossier des plugins : {f}', { f: installed.data?.folder ?? '' })}</p>
        </>
      ))}
      {tab === 'catalog' && <Catalog flash={flash} onInstalled={reload} />}
      {tab === 'repos' && <Repositories flash={flash} />}
      {settingsFor && (
        <Modal title={said(settingsFor.name)} onClose={() => setSettingsFor(null)}>
          <PluginCard plugin={settingsFor} onSaved={() => { reload(); flash(t('Plugin enregistré.')); setSettingsFor(null) }} />
        </Modal>
      )}
      {node}
    </Page>
  )
}

/** "1.10.0" is newer than "1.9.2"; anything is newer than nothing. */
const newer = (a: string, b: string | null) => {
  if (!b) return true
  const x = a.split('.').map(Number), y = b.split('.').map(Number)
  for (let i = 0; i < 4; i++) if ((x[i] || 0) !== (y[i] || 0)) return (x[i] || 0) > (y[i] || 0)
  return false
}

function Catalog({ flash, onInstalled }: { flash: (s: string, tone?: 'ok' | 'error') => void; onInstalled: () => void }) {
  const catalog = useQuery({ queryKey: ['admin', 'plugins', 'catalog'], queryFn: () => api.get<{ plugins: CatalogEntry[]; errors: { repository: string; error: string }[] }>('api/admin/plugins/catalog') })
  const [busy, setBusy] = useState<string | null>(null)
  const install = async (p: CatalogEntry, version: string) => {
    setBusy(p.guid)
    try { await api.post('api/admin/plugins/install', { repository: p.repository, guid: p.guid, version }); flash(t('« {name} » installé : redémarrez le serveur pour le charger.', { name: p.name })); onInstalled() }
    catch (e) { flash(e instanceof ApiError ? e.message : t('Erreur'), 'error') }
    finally { setBusy(null) }
  }
  if (catalog.isLoading) return <Spinner />
  const list = catalog.data?.plugins ?? []
  return (
    <>
      {catalog.data?.errors.map(e => <p key={e.repository} className="mb-3 text-sm text-red-400">{e.repository} : {tm(e.error)}</p>)}
      {list.length === 0 && (
        <div className="surface p-8 text-center text-sm text-dim">
          <Store size={30} className="mx-auto mb-3 text-accent" />
          {t('Aucun plugin disponible. Ajoutez un dépôt avec un lien ci-dessus.')}
        </div>
      )}
      <div className="grid gap-3 md:grid-cols-2 xl:grid-cols-3">
        {list.map(p => {
          const latest = p.versions[0]?.version
          return (
            <div key={p.repository + p.guid} className="surface flex flex-col p-5">
              <div className="mb-3 flex items-center gap-3">
                <Logo src={p.imageUrl} size={72} />
                <div className="min-w-0"><div className="truncate font-semibold">{p.name}</div><div className="truncate text-xs text-dim">{[p.category && t(KINDS[p.category] ?? p.category), p.owner].filter(Boolean).join(', ')}</div></div>
              </div>
              <p className="mb-3 line-clamp-4 text-xs leading-relaxed text-dim">{p.texts?.[getLang()]?.overview ?? p.texts?.[getLang()]?.description ?? p.overview ?? p.description}</p>
              <div className="mt-auto flex items-center gap-2">
                <span className="text-xs text-dim">{p.installedVersion ? t('Installé : {v}', { v: p.installedVersion }) : latest}</span>
                <span className="flex-1" />
                {latest && newer(latest, p.installedVersion) && (
                  <button className="btn btn-primary h-8 text-xs" disabled={busy === p.guid} onClick={() => void install(p, latest)}><Download size={14} />{p.installedVersion ? t('Mettre à jour') : t('Installer')}</button>
                )}
              </div>
            </div>
          )
        })}
      </div>
    </>
  )
}

/** One field for everything: a repository's manifest.json, a GitHub project, or the .zip of a plugin. */
function AddLink({ onRepository, onInstalled, flash }: { onRepository: () => void; onInstalled: (d: Done) => void; flash: (s: string, tone?: 'ok' | 'error') => void }) {
  const qc = useQueryClient()
  const [url, setUrl] = useState('')
  const [busy, setBusy] = useState(false)
  const add = async (e: React.FormEvent) => {
    e.preventDefault(); setBusy(true)
    try {
      const r = await api.post<Partial<Done> & { repository?: Repo; already?: boolean; plugins?: string[] }>('api/admin/plugins/link', { url })
      setUrl('')
      if (r.repository) {
        void qc.invalidateQueries({ queryKey: ['admin', 'plugins'] })
        flash(r.already ? t('Ce dépôt est déjà dans la liste.') : t('Dépôt ajouté : {names}.', { names: r.plugins?.join(', ') })); onRepository()
      } else onInstalled(r as Done)
    } catch (x) { flash(x instanceof ApiError ? [x.message, x.detail].filter(Boolean).join(' ') : t('Erreur'), 'error') } finally { setBusy(false) }
  }
  return (
    <form onSubmit={add} className="surface mb-5 p-5">
      <label className="mb-2 flex items-center gap-2 text-sm font-semibold" htmlFor="plugin-link"><LinkIcon size={16} className="text-accent" />{t('Ajouter par un lien')}</label>
      <div className="flex flex-wrap gap-2">
        <input id="plugin-link" className="input min-w-0 flex-[1_1_16rem]" type="url" inputMode="url" placeholder="https://…/manifest.json" value={url} onChange={e => setUrl(e.target.value)} />
        <button className="btn btn-primary" disabled={busy || !/^https?:\/\/\S+\.\S+/.test(url.trim())}><Plus size={16} />{busy ? '…' : t('Ajouter')}</button>
      </div>
      <p className="mt-2 text-xs text-dim">{t('Le manifest.json d\'un dépôt de plugins. L\'adresse d\'un projet GitHub ou d\'un .zip marche aussi.')}</p>
    </form>
  )
}

function Repositories({ flash }: { flash: (s: string) => void }) {
  const qc = useQueryClient()
  const repos = useQuery({ queryKey: ['admin', 'plugins', 'repos'], queryFn: () => api.get<Repo[]>('api/admin/plugins/repositories') })
  const catalog = useQuery({ queryKey: ['admin', 'plugins', 'catalog'], queryFn: () => api.get<{ plugins: CatalogEntry[]; errors: { repository: string; error: string }[] }>('api/admin/plugins/catalog') })
  const save = async (list: Repo[]) => { await api.put('api/admin/plugins/repositories', list); void qc.invalidateQueries({ queryKey: ['admin', 'plugins'] }); flash(t('Dépôts enregistrés.')) }
  const official = repos.data?.some(r => r.url === OFFICIAL.url)
  return (
    <>
      {repos.data?.map(r => {
        const mine = catalog.data?.plugins.filter(p => p.repository === r.url) ?? []
        const error = catalog.data?.errors.find(e => e.repository === r.url)?.error
        return (
          <article key={r.url} className="surface mb-3 flex flex-wrap items-center gap-3 p-5">
            <div className="min-w-0 flex-[1_1_16rem]">
              <h3 className="font-bold">{r.name}</h3>
              <p className="break-all font-mono text-xs text-dim">{r.url}</p>
              <p className={`mt-1 text-xs ${error ? 'text-red-400' : 'text-dim'}`}>{catalog.isLoading ? '…' : error ?? mine.map(p => t(p.name)).join(', ')}</p>
            </div>
            <button className="btn btn-ghost h-9 text-xs" onClick={() => { void navigator.clipboard?.writeText(r.url).then(() => flash(t('Lien copié.'))) }}><Copy size={14} />{t('Copier le lien')}</button>
            <button className="btn btn-danger btn-icon h-9 w-9" title={t('Retirer')} aria-label={t('Retirer')} onClick={() => void save(repos.data.filter(x => x.url !== r.url))}><Trash2 size={14} /></button>
          </article>
        )
      })}
      {repos.data && !official && <button className="btn btn-ghost" onClick={() => void save([OFFICIAL, ...repos.data])}><Plus size={15} />{t('Remettre le dépôt d\'Athenaeum')}</button>}
    </>
  )
}
const OFFICIAL: Repo = { name: 'Athenaeum', url: 'https://github.com/Synthmania89/athenaeum-server/releases/latest/download/manifest.json' }
