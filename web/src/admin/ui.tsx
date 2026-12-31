import { useQuery, useQueryClient } from '@tanstack/react-query'
import { Link, useRouterState } from '@tanstack/react-router'
import { Folder, HardDrive, KeyRound, Save } from 'lucide-react'
import { Fragment, useEffect, useRef, useState, type ReactNode } from 'react'
import type { Field } from './fields'
import { ADMIN_GROUPS } from './links'
import { useMe } from '../auth'
import { api, type Category, type LibraryKind, type SourceTerms } from '../api'
import { Modal, Spinner, Toast } from '../components/Modal'
import { said } from '../ext'
import { t } from '../i18n'

// Shared pieces of the admin pages.

/** What a library does differently. `scan`: '' like the server, 'off' only when asked, 'HH:mm' once a day. */
export interface LibraryRules { icon?: string | null; formats: string[]; ignore: string[]; scan: string; started: number; finished: number }
export const NO_RULES: LibraryRules = { icon: null, formats: [], ignore: [], scan: '', started: 0, finished: 98.5 }
export interface AdminLibrary { id: number; name: string; kind: LibraryKind; category: Category | null; paths: string[]; sortOrder: number; visible: boolean; adult: boolean; grouping: 'folder' | 'embeddedMetadata'; useLocalMetadata: boolean; imageFolders: boolean; fetchMetadata: boolean; metadataProviders: string | null; metadataLanguage: string | null; readingMode: string | null; keepBeside: boolean; sagaPages: boolean; besideError: string | null; coverKey: string | null; lastScanAt: string | null; series: number; items: number; rules: LibraryRules; bytes: number; formats: { format: string; n: number }[] }
export interface PluginSettingDef { key: string; label: string; type: 'text' | 'password' | 'number' | 'bool' | 'select' | 'textArea'; default: string | null; help: string | null; options: string[] | null }
export interface PluginInfo { id: string; name: string; description: string; version: string; source: string; error: string | null; settings: PluginSettingDef[]; values: Record<string, string> }
export interface ProviderInfo { key: string; name: string; supports: LibraryKind[]; configured: boolean; perItem: boolean; custom: boolean; description: string | null; signupUrl: string | null; keyNeed: 'none' | 'optional' | 'required'; pluginId: string | null; settingKeys: string[]; terms: SourceTerms | null; allowed: boolean }
export interface ProvidersInfo { providers: ProviderInfo[]; order: Record<string, string[]>; recommended: Record<string, string[]> }

export const KINDS: LibraryKind[] = ['comic', 'manga', 'book', 'audiobook', 'podcast']

/** A page of the administration: its menu on the side, a title, its buttons. */
export function Page({ title, subtitle, actions, children }: { title: string; subtitle?: string; actions?: ReactNode; children: ReactNode }) {
  const path = useRouterState({ select: x => x.location.pathname }), admin = useMe().isAdmin
  const strip = useRef<HTMLElement>(null), hash = useRouterState({ select: x => x.location.hash })
  // A card asked for by its name: in view, and lit for a moment. It may still be on its way.
  useEffect(() => {
    if (!hash) return
    let left = 25, timer = 0
    const look = () => { const el = document.getElementById(hash); if (!el) { if (left-- > 0) timer = window.setTimeout(look, 120); return } el.scrollIntoView({ block: 'start', behavior: 'smooth' }); const box = el.matches('.surface') ? el : el.querySelector('.surface') ?? el; box.classList.add('asked'); timer = window.setTimeout(() => box.classList.remove('asked'), 2200) }
    timer = window.setTimeout(look, 60)
    return () => window.clearTimeout(timer)
  }, [hash, path])
  // On a phone the menu is a strip: bring the page on screen into view.
  useEffect(() => { const on = strip.current?.querySelector<HTMLElement>('[aria-current=page]'); if (on && strip.current) strip.current.scrollLeft = on.offsetLeft - 60 }, [path])
  return (
    <div className={`page max-w-[90rem] ${admin ? 'lg:grid lg:grid-cols-[13.5rem_minmax(0,1fr)] lg:gap-10' : ''}`}>
      {admin && <nav ref={strip} className="side mb-6 lg:sticky lg:top-[6.75rem] lg:mb-0 lg:self-start" aria-label={t('Administration')}>
        {ADMIN_GROUPS.map(g => <Fragment key={g.name}><h3 className="side-title">{t(g.name)}</h3>{g.links.map(({ to, name, Icon }) => <Link key={to} to={to} activeOptions={{ exact: true }} aria-current={path === to || (to === '/admin/libraries' && /^\/admin\/(folders|review)\//.test(path)) ? 'page' : undefined}><Icon />{t(name)}</Link>)}</Fragment>)}
      </nav>}
      <div className="min-w-0">
        <div className="mb-7 flex flex-wrap items-end justify-between gap-x-6 gap-y-4">
          <div className="min-w-0 max-w-3xl"><h1 className="page-title">{title}</h1>{subtitle && <p className="mt-2 text-pretty text-[.97rem] leading-relaxed text-dim">{subtitle}</p>}</div>
          <div className="flex flex-wrap gap-2">{actions}</div>
        </div>
        {children}
      </div>
    </div>
  )
}

export function Card({ id, title, children, actions }: { /** The name it answers to in the address: #name brings it into view. */ id?: string; title?: string; children: ReactNode; actions?: ReactNode }) {
  return (
    <section id={id} className="surface mb-5 p-5 sm:p-6">
      {(title || actions) && <div className="mb-5 flex flex-wrap items-center justify-between gap-3"><h2 className="sect-title">{title}</h2><div className="flex flex-wrap gap-2">{actions}</div></div>}
      {children}
    </section>
  )
}

export function Toggle({ checked, onChange, label, help }: { checked: boolean; onChange: (v: boolean) => void; label: string; help?: string }) {
  return (
    <label className="flex cursor-pointer items-start gap-3 py-1.5">
      <button type="button" role="switch" aria-checked={checked} onClick={() => onChange(!checked)}
        className={`relative mt-px h-6 w-11 shrink-0 rounded-full transition-colors ${checked ? 'bg-accent' : 'bg-fg/20'}`}>
        <span className={`absolute top-[3px] h-[18px] w-[18px] rounded-full bg-white shadow transition-all ${checked ? 'start-[23px]' : 'start-[3px]'}`} />
      </button>
      <span><span className="font-medium">{label}</span>{help && <span className="mt-0.5 block text-sm leading-snug text-dim">{help}</span>}</span>
    </label>
  )
}

export function useFlash() {
  const [t, setT] = useState<{ text: string; tone?: 'ok' | 'error' } | null>(null)
  const flash = (text: string, tone?: 'ok' | 'error') => { setT({ text, tone }); setTimeout(() => setT(null), 3500) }
  return { flash, node: t && <Toast text={t.text} tone={t.tone} /> }
}

export const ago = (iso: string | null) => {
  if (!iso) return t('jamais')
  const s = (Date.now() - new Date(iso.endsWith('Z') ? iso : iso + 'Z').getTime()) / 1000
  if (s < 90) return t('à l\u2019instant')
  if (s < 3600) return t('il y a {n} min', { n: Math.round(s / 60) })
  if (s < 86400) return t('il y a {n} h', { n: Math.round(s / 3600) })
  return t('il y a {n} j', { n: Math.round(s / 86400) })
}

export function FolderPicker({ onClose, onPick }: { onClose: () => void; onPick: (path: string) => void }) {
  const [path, setPath] = useState<string | null>(null)
  const { data, isLoading, error } = useQuery({ queryKey: ['fs', path], queryFn: () => api.get<{ name: string; path: string }[]>(`api/admin/fs${path ? `?path=${encodeURIComponent(path)}` : ''}`) })
  const up = () => { if (!path) return; const p = path.replace(/[\\/]+$/, ''); const i = Math.max(p.lastIndexOf('\\'), p.lastIndexOf('/')); setPath(i > 2 ? p.slice(0, i) : i === 2 ? p.slice(0, 3) : null) }
  return (
    <Modal title={t('Choisir un dossier (sur le serveur)')} onClose={onClose}
      footer={<><button className="btn btn-ghost" onClick={onClose}>{t('Annuler')}</button><button className="btn btn-primary" disabled={!path} onClick={() => path && onPick(path)}>{t('Choisir ce dossier')}</button></>}>
      <div className="mb-3 flex items-center gap-2">
        <button className="btn btn-ghost h-8 px-3 text-xs" disabled={!path} onClick={up}>{t('Remonter')}</button>
        <input className="input h-8 flex-1 font-mono text-xs" value={path ?? ''} placeholder={t('Lecteurs')} onChange={e => setPath(e.target.value || null)} />
      </div>
      {isLoading ? <Spinner /> : error ? <p className="text-sm text-red-400">{t('Dossier inaccessible.')}</p> : (
        <div className="max-h-[50vh] overflow-y-auto rounded-lg border border-line-dark">
          {data?.map(d => (
            <button key={d.path} onClick={() => setPath(d.path)} className="flex w-full items-center gap-2 border-b border-line-dark px-3 py-2 text-start text-sm last:border-0 hover:bg-fg/5">
              {path ? <Folder size={15} className="text-accent" /> : <HardDrive size={15} className="text-accent" />}{d.name}
            </button>
          ))}
          {data?.length === 0 && <p className="p-4 text-center text-sm text-dim">{t('Aucun sous-dossier.')}</p>}
        </div>
      )}
    </Modal>
  )
}

export function PluginCard({ plugin, onSaved }: { plugin: PluginInfo; onSaved: () => void }) {
  const [values, setValues] = useState<Record<string, string>>(() => Object.fromEntries(plugin.settings.map(s => [s.key, plugin.values[s.key] ?? s.default ?? ''])))
  const [busy, setBusy] = useState(false)
  const save = async () => { setBusy(true); try { await api.put(`api/admin/plugins/${plugin.id}/settings`, values); onSaved() } finally { setBusy(false) } }
  return (
    <Card title={`${said(plugin.name)} · ${plugin.version}`} actions={<button className="btn btn-primary h-9" disabled={busy} onClick={() => void save()}><Save size={15} />{t('Enregistrer')}</button>}>
      <p className="-mt-2 mb-4 text-sm text-dim">{said(plugin.description)}</p>
      {plugin.error && <p className="mb-3 text-sm text-red-400">{plugin.error}</p>}
      <div className="grid gap-4 md:grid-cols-2">
        {plugin.settings.map(s => (
          <div key={s.key}>
            {s.type === 'bool' ? <Toggle checked={values[s.key] === 'true'} onChange={x => setValues(v => ({ ...v, [s.key]: String(x) }))} label={said(s.label)} help={s.help ? said(s.help) : undefined} /> : (
              <>
                <label className="label flex items-center gap-1.5">{s.type === 'password' && <KeyRound size={12} />}{said(s.label)}</label>
                {s.type === 'select'
                  ? <select className="input" value={values[s.key]} onChange={e => setValues(v => ({ ...v, [s.key]: e.target.value }))}>{s.options?.map(o => <option key={o} value={o}>{said(o)}</option>)}</select>
                  : s.type === 'textArea'
                    ? <textarea className="input" rows={4} value={values[s.key]} onChange={e => setValues(v => ({ ...v, [s.key]: e.target.value }))} />
                    : <input className="input" type={s.type === 'password' ? 'password' : s.type === 'number' ? 'number' : 'text'} autoComplete="off" value={values[s.key]} onChange={e => setValues(v => ({ ...v, [s.key]: e.target.value }))} />}
                {s.help && <p className="mt-1 text-xs text-dim">{said(s.help)}</p>}
              </>
            )}
          </div>
        ))}
      </div>
    </Card>
  )
}

export function CoreSettings({ id, title, values, fields, onSaved, children }: { id?: string; title: string; values: Record<string, string>; fields: Field[]; onSaved: () => void; children?: ReactNode }) {
  const qc = useQueryClient()
  const [v, setV] = useState<Record<string, string>>(() => Object.fromEntries(fields.map(([k]) => [k, values[k] ?? ''])))
  const [busy, setBusy] = useState(false)
  const save = async () => { setBusy(true); try { await api.put('api/admin/settings', v); void qc.invalidateQueries({ queryKey: ['admin', 'settings'] }); onSaved() } finally { setBusy(false) } }
  return (
    <Card id={id} title={t(title)} actions={<button className="btn btn-primary h-9" disabled={busy} onClick={() => void save()}><Save size={15} />{t('Enregistrer')}</button>}>
      <div className="grid gap-x-6 gap-y-3 md:grid-cols-2">
        {fields.map(([k, label, type, help, options]) => type === 'bool'
          ? <Toggle key={k} checked={v[k] === 'true'} onChange={x => setV(o => ({ ...o, [k]: String(x) }))} label={t(label)} help={help && t(help)} />
          : <div key={k}><label className="label" htmlFor={k}>{t(label)}</label>{type === 'select'
            ? <select id={k} className="input" value={v[k]} onChange={e => setV(o => ({ ...o, [k]: e.target.value }))}>{options!.map(([x, n]) => <option key={x} value={x}>{t(n)}</option>)}</select>
            : <input id={k} className="input" type={type === 'number' ? 'number' : type === 'password' ? 'password' : 'text'} autoComplete={type === 'password' ? 'new-password' : 'off'} value={v[k]} onChange={e => setV(o => ({ ...o, [k]: e.target.value }))} />}{help && <p className="mt-1 text-xs text-dim">{t(help)}</p>}</div>)}
      </div>
      {children}
    </Card>
  )
}

