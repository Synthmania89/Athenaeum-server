import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { ArrowDown, ArrowUp, CheckCircle2, ExternalLink, KeyRound, Loader2, Plus, RefreshCw, Save, Trash2, XCircle, Zap } from 'lucide-react'
import { useState } from 'react'
import { api, kindLabel, type LibraryKind } from '../api'
import { kindIcon } from '../components/Layout'
import { Spinner } from '../components/Modal'
import { LANGUAGES, t } from '../i18n'
import { Card, KINDS, PluginCard, Toggle, type PluginInfo, type ProviderInfo, type ProvidersInfo } from './ui'

export const useProviders = () => useQuery({ queryKey: ['admin', 'providers'], queryFn: () => api.get<ProvidersInfo>('api/admin/metadata/providers') })
const usePlugins = () => useQuery({ queryKey: ['admin', 'plugins'], queryFn: () => api.get<PluginInfo[]>('api/admin/plugins') })

/**
 * Ordered list of sources: the first is the main source,
 * the next ones are fallbacks that fill what it did not find.
 */
export function ProviderOrderList({ kind, all, order, onChange }: { kind: LibraryKind; all: ProviderInfo[]; order: string[]; onChange: (list: string[]) => void }) {
  const usable = all.filter(p => p.supports.includes(kind))
  const enabled = order.filter(k => usable.some(p => p.key === k))
  const move = (i: number, d: number) => { const n = [...enabled]; const j = i + d; if (j < 0 || j >= n.length) return; [n[i], n[j]] = [n[j], n[i]]; onChange(n) }
  const info = (k: string) => usable.find(p => p.key === k)
  return (
    <div>
      {enabled.length === 0 && <p className="mb-2 text-xs text-dim">{t('Aucune source : rien ne sera cherché en ligne pour ce type.')}</p>}
      {enabled.map((k, i) => {
        const p = info(k)!
        return (
          <div key={k} className="mb-1 flex items-center gap-2 rounded-lg bg-fg/6 px-2 py-1.5 text-sm">
            <span className={`rounded px-1.5 py-0.5 text-xs font-semibold ${i === 0 ? 'bg-accent text-on-accent' : 'bg-fg/10 text-dim'}`}>{i === 0 ? t('Principal') : t('Secours {n}', { n: i })}</span>
            <span className="min-w-0 flex-1 truncate">{p.name}</span>
            {!p.configured && <span className="text-red-300" title={t('Clé manquante : ignoré tant qu\'elle n\'est pas enregistrée.')}><KeyRound size={13} /></span>}
            <button className="text-dim hover:text-accent disabled:opacity-20" disabled={i === 0} title={t('Monter')} aria-label={t('Monter')} onClick={() => move(i, -1)}><ArrowUp size={14} /></button>
            <button className="text-dim hover:text-accent disabled:opacity-20" disabled={i === enabled.length - 1} title={t('Descendre')} aria-label={t('Descendre')} onClick={() => move(i, 1)}><ArrowDown size={14} /></button>
            <button className="text-dim hover:text-red-300" onClick={() => onChange(enabled.filter(x => x !== k))} title={t('Retirer')}><Trash2 size={14} /></button>
          </div>
        )
      })}
      {usable.filter(p => !enabled.includes(p.key)).length > 0 && (
        <div className="mt-2 flex flex-wrap gap-1">
          {usable.filter(p => !enabled.includes(p.key)).map(p => (
            <button key={p.key} className="flex items-center gap-1 rounded-full border border-dashed border-line-dark px-2.5 py-1 text-xs text-dim hover:border-accent hover:text-fg" onClick={() => onChange([...enabled, p.key])}>
              <Plus size={12} />{p.name}{p.keyNeed === 'required' && !p.configured && <KeyRound size={11} className="text-red-300" />}
            </button>
          ))}
        </div>
      )}
    </div>
  )
}

/** Default sources of each library type (a library can choose its own in its settings). */
export function KindOrders({ flash }: { flash: (s: string) => void }) {
  const qc = useQueryClient()
  const prov = useProviders()
  const [drafts, setDrafts] = useState<Record<string, string[]>>({})
  if (!prov.data) return <Card title={t('Sources par type de bibliothèque')}><Spinner /></Card>
  const save = async (kind: LibraryKind) => {
    await api.put('api/admin/metadata/order', { kind, providers: drafts[kind] })
    setDrafts(d => { const n = { ...d }; delete n[kind]; return n })
    void qc.invalidateQueries({ queryKey: ['admin', 'providers'] }); flash(t('Ordre enregistré.'))
  }
  return (
    <Card title={t('Sources par type de bibliothèque')}>
      <p className="-mt-2 mb-4 text-sm text-dim">{t('La source principale est interrogée en premier ; les sources de secours complètent ce qu\'elle n\'a pas trouvé (résumé, genres, bannière…). Chaque bibliothèque peut aussi avoir sa propre liste.')}</p>
      <div className="grid grid-cols-[repeat(auto-fill,minmax(min(100%,20rem),1fr))] gap-4">
        {KINDS.map(k => {
          const Icon = kindIcon(k)
          const order = drafts[k] ?? prov.data.order[k] ?? []
          return (
            <div key={k} className="rounded-xl bg-well p-3">
              <div className="mb-2 flex items-center gap-2 font-semibold"><Icon size={16} className="text-accent" />{kindLabel(k)}</div>
              <ProviderOrderList kind={k} all={prov.data.providers} order={order} onChange={list => setDrafts(d => ({ ...d, [k]: list }))} />
              {drafts[k] && <button className="btn btn-primary mt-2 h-8 w-full text-xs" onClick={() => void save(k)}>{t('Enregistrer')}</button>}
            </div>
          )
        })}
      </div>
    </Card>
  )
}

interface Check { ok: boolean; code: string; status: number | null; ms: number | null; detail: string | null }

function checkText(c: Check) {
  switch (c.code) {
    case 'ok': return c.ms != null ? t('Fonctionne ({ms} ms).', { ms: c.ms }) : t('Fonctionne.')
    case 'missing': return t('Aucune clé enregistrée.')
    case 'rejected': return t('Clé ou compte refusé par le service ({status}).', { status: c.status ?? '—' })
    case 'limited': return t('Le service répond, mais la limite de requêtes est atteinte : réessayez plus tard.')
    case 'empty': return t('Le service répond mais n\'a rien trouvé.')
    case 'unreachable': return t('Service injoignable depuis le serveur.')
    default: return t('Réponse inattendue ({status}).', { status: c.status ?? '—' })
  }
}

/** One card per source: what it covers, its key fields, and a "Test" button that sends a real request. */
function SourceCard({ p, plugin, onSaved }: { p: ProviderInfo; plugin: PluginInfo | undefined; onSaved: () => void }) {
  const defs = (plugin?.settings ?? []).filter(s => p.settingKeys.includes(s.key))
  const initial = Object.fromEntries(defs.map(s => [s.key, plugin?.values[s.key] ?? s.default ?? '']))
  const [values, setValues] = useState<Record<string, string>>(initial)
  const [result, setResult] = useState<Check | null>(null)
  const dirty = defs.some(s => values[s.key] !== initial[s.key])
  const test = useMutation({
    mutationFn: async () => {
      if (dirty && plugin) await api.put(`api/admin/plugins/${plugin.id}/settings`, Object.fromEntries(defs.map(s => [s.key, values[s.key]])))
      return api.post<Check>(`api/admin/metadata/providers/${encodeURIComponent(p.key)}/check`, {})
    },
    onSuccess: r => { setResult(r); if (dirty) onSaved() },
    onError: () => setResult({ ok: false, code: 'unreachable', status: null, ms: null, detail: null }),
  })
  const save = async () => { if (!plugin) return; await api.put(`api/admin/plugins/${plugin.id}/settings`, Object.fromEntries(defs.map(s => [s.key, values[s.key]]))); onSaved() }
  const badge = p.keyNeed === 'none' ? [t('Sans clé'), 'bg-emerald-500/15 text-emerald-300']
    : p.configured && (p.keyNeed === 'required' || defs.some(s => (plugin?.values[s.key] ?? '') !== ''))
      ? [t('Clé enregistrée'), 'bg-emerald-500/15 text-emerald-300']
      : p.keyNeed === 'required' ? [t('Clé requise'), 'bg-red-500/15 text-red-300'] : [t('Clé facultative'), 'bg-fg/10 text-dim']
  return (
    <div className="flex flex-col rounded-xl bg-well p-4">
      <div className="mb-1 flex flex-wrap items-center gap-2">
        <span className="font-semibold">{p.name}</span>
        <span className={`rounded-full px-2 py-0.5 text-[11px] font-semibold ${badge[1]}`}>{badge[0]}</span>
        <span className="flex-1" />
        {p.supports.map(k => { const Icon = kindIcon(k); return <span key={k} title={kindLabel(k)} className="text-dim"><Icon size={14} /></span> })}
      </div>
      {p.description && <p className="mb-3 text-xs leading-relaxed text-dim">{p.custom ? <span className="font-mono">{p.description}</span> : t(p.description)}</p>}
      {defs.map(s => (
        <div key={s.key} className="mb-2">
          <label className="label flex items-center gap-1.5">{s.type === 'password' && <KeyRound size={12} />}{t(s.label)}</label>
          {s.type === 'select'
            ? <select className="input h-9" value={values[s.key]} onChange={e => setValues(v => ({ ...v, [s.key]: e.target.value }))}>{s.options?.map(o => <option key={o} value={o}>{s.key === 'language' ? LANGUAGES.find(l => l.id === o)?.name ?? o : o}</option>)}</select>
            : <input className="input h-9" type={s.type === 'password' ? 'password' : 'text'} autoComplete="off" value={values[s.key]} placeholder={s.type === 'password' ? t('Collez la clé ici') : ''}
                onChange={e => setValues(v => ({ ...v, [s.key]: e.target.value }))} />}
          {s.help && <p className="mt-1 text-xs text-dim">{t(s.help)}</p>}
        </div>
      ))}
      <div className="mt-auto flex flex-wrap items-center gap-2 pt-2">
        {dirty && <button className="btn btn-ghost h-8 text-xs" onClick={() => void save()}><Save size={14} />{t('Enregistrer')}</button>}
        <button className="btn btn-ghost h-8 text-xs" disabled={test.isPending} onClick={() => test.mutate()}>
          {test.isPending ? <Loader2 size={14} className="animate-spin" /> : <Zap size={14} />}{dirty ? t('Enregistrer et tester') : t('Tester')}
        </button>
        {p.signupUrl && <a className="ms-auto flex items-center gap-1 text-xs text-accent hover:underline" href={p.signupUrl} target="_blank" rel="noreferrer">{t('Obtenir une clé')}<ExternalLink size={12} /></a>}
      </div>
      {result && (
        <p className={`mt-2 flex items-start gap-1.5 text-xs ${result.ok ? 'text-emerald-300' : 'text-red-300'}`}>
          {result.ok ? <CheckCircle2 size={14} className="mt-px shrink-0" /> : <XCircle size={14} className="mt-px shrink-0" />}
          <span>{checkText(result)}{result.detail && !result.ok && <span className="block text-dim">{result.detail}</span>}</span>
        </p>
      )}
    </div>
  )
}

/** Every source with its keys and a test button, filtered by library type. */
export function SourceCards({ flash }: { flash: (s: string) => void }) {
  const qc = useQueryClient()
  const prov = useProviders()
  const plugins = usePlugins()
  const [kind, setKind] = useState<LibraryKind | 'all'>('all')
  if (!prov.data || !plugins.data) return <Card title={t('Sources et clés API')}><Spinner /></Card>
  const reload = () => { void qc.invalidateQueries({ queryKey: ['admin', 'providers'] }); void qc.invalidateQueries({ queryKey: ['admin', 'plugins'] }); flash(t('Enregistré.')) }
  const list = prov.data.providers.filter(p => kind === 'all' || p.supports.includes(kind))
  // Settings of the built-in plugin that belong to no source (preferred language...).
  const builtIn = plugins.data.find(x => prov.data.providers.some(p => p.pluginId === x.id))
  const claimed = new Set(prov.data.providers.flatMap(p => p.settingKeys))
  const general = builtIn ? { ...builtIn, name: t('Préférences des sources'), settings: builtIn.settings.filter(s => !claimed.has(s.key)) } : null
  return (
    <>
      <Card title={t('Sources et clés API')}>
        <p className="-mt-2 mb-3 text-sm text-dim">{t('Celles qui demandent une clé ou un compte sont ignorées tant qu\'elle n\'est pas enregistrée ; « Tester » envoie une vraie requête.')}</p>
        <div className="mb-4 flex flex-wrap gap-1.5">
          <button className={`chip ${kind === 'all' ? 'chip-accent' : ''}`} onClick={() => setKind('all')}>{t('Toutes')} · {prov.data.providers.length}</button>
          {KINDS.map(k => <button key={k} className={`chip ${kind === k ? 'chip-accent' : ''}`} onClick={() => setKind(k)}>{kindLabel(k)} · {prov.data.providers.filter(p => p.supports.includes(k)).length}</button>)}
        </div>
        <div className="grid gap-3 md:grid-cols-2 xl:grid-cols-3">
          {list.map(p => <SourceCard key={p.key} p={p} plugin={plugins.data.find(x => x.id === p.pluginId)} onSaved={reload} />)}
        </div>
      </Card>
      {general && general.settings.length > 0 && <PluginCard key={general.id + general.settings.length} plugin={general} onSaved={reload} />}
    </>
  )
}

// ------------------------------------------------------------------ banners

interface Banners { real: number; glass: number; none: number; waiting: number; current: string | null }

/** The wide pictures behind the pages and in the carousel: where they come from, and what to do when there is none. */
export function BannersCard({ values, flash }: { values: Record<string, string>; flash: (s: string) => void }) {
  const qc = useQueryClient()
  const prov = useProviders()
  const state = useQuery({ queryKey: ['admin', 'banners'], queryFn: () => api.get<Banners>('api/admin/metadata/banners'), refetchInterval: q => (q.state.data?.waiting ? 4000 : 30000) })
  const [search, setSearch] = useState(values['banners.search'] !== 'false')
  const [glass, setGlass] = useState(values['banners.glass'] !== 'false')
  const [blur, setBlur] = useState(Math.min(100, Math.max(0, Number(values['banners.glassBlur'] ?? 50))))
  const save = async (k: string, v: boolean | number) => { await api.put('api/admin/settings', { [k]: String(v) }); await api.post('api/admin/metadata/banners/wake', {}); flash(t('Enregistré.')); void qc.invalidateQueries({ queryKey: ['admin', 'settings'] }) }
  const again = useMutation({ mutationFn: () => api.post('api/admin/metadata/banners/search', {}), onSuccess: () => { flash(t('Recherche lancée.')); void state.refetch() } })
  const b = state.data
  const tmdb = prov.data?.providers.find(p => p.key === 'tmdb')
  const total = b ? b.real + b.glass + b.none : 0
  return (
    <Card title={t('Bannières')} actions={<button className="btn btn-ghost h-9" disabled={again.isPending || !search} onClick={() => again.mutate()}><RefreshCw size={15} />{t('Chercher de nouveau')}</button>}>
      <p className="-mt-2 mb-4 text-sm text-dim">{t('L\'image large en haut des pages et dans le carrousel. Peu de livres en ont une : le serveur cherche celle du film ou de la série tirés du livre.')}</p>
      {b && total > 0 && (
        <div className="mb-5">
          <div className="flex h-2.5 gap-0.5 overflow-hidden rounded-full bg-well" role="img" aria-label={t('Bannières')}>
            <span className="bg-accent" style={{ width: `${b.real / total * 100}%` }} /><span className="bg-accent/45" style={{ width: `${b.glass / total * 100}%` }} />
          </div>
          <div className="mt-2 flex flex-wrap gap-x-5 gap-y-1 text-sm">
            <span><b>{b.real}</b> <span className="text-dim">{t('trouvées')}</span></span><span><b>{b.glass}</b> <span className="text-dim">{t('en vitrail')}</span></span><span><b>{b.none}</b> <span className="text-dim">{t('sans bannière')}</span></span>
            {b.waiting > 0 && search && <span className="flex items-center gap-1.5 text-dim"><Loader2 size={13} className="animate-spin" />{b.current ? t('Cherche : {name}', { name: b.current }) : t('{n} à chercher', { n: b.waiting })}</span>}
          </div>
        </div>
      )}
      <div className="grid gap-4 md:grid-cols-2">
        <Toggle checked={search} onChange={v => { setSearch(v); void save('banners.search', v) }} label={t('Chercher les bannières en ligne')}
          help={tmdb?.configured ? t('Avec Wikidata, TMDB et TVmaze.') : t('Avec Wikidata et TVmaze, qui ne connaît que les séries. Ajoutez une clé TMDB gratuite plus bas pour avoir aussi les films.')} />
        <Toggle checked={glass} onChange={v => { setGlass(v); void save('banners.glass', v) }} label={t('Dessiner un vitrail quand il n\'y en a pas')} help={t('Aux couleurs de la couverture. Une vraie bannière prend sa place dès qu\'une source en a une.')} />
      </div>
      {glass && (
        <label className="mt-4 block max-w-md">
          <span className="label flex justify-between">{t('Flou des vitraux')}<span className="tabular-nums">{blur} %</span></span>
          <input type="range" className="slider w-full" min={0} max={100} step={10} value={blur} style={{ ['--fill' as string]: `${blur}%` }}
            onChange={e => setBlur(Number(e.target.value))} onPointerUp={() => void save('banners.glassBlur', blur)} onKeyUp={() => void save('banners.glassBlur', blur)} />
          <span className="mt-1 block text-xs text-dim">{t('Les vitraux sont dessinés de nouveau, peu à peu.')}</span>
        </label>
      )}
    </Card>
  )
}

// ------------------------------------------------------------------ custom sources

interface CustomProvider { key: string; name: string; url: string; auth: string | null; kinds: LibraryKind[] }

/** A community server that speaks the custom provider API and gives several sources. */
const AGG = 'https://provider.vito0912.de/'
const PRESETS: { name: string; path: string; kinds: LibraryKind[] }[] = [
  { name: 'Goodreads', path: 'goodreads', kinds: ['book', 'audiobook'] },
  { name: 'The StoryGraph', path: 'storygraph', kinds: ['book', 'audiobook'] },
  { name: 'Storytel (FR)', path: 'storytel/language:fr', kinds: ['audiobook', 'book'] },
  { name: 'Storytel (EN)', path: 'storytel/language:en', kinds: ['audiobook', 'book'] },
  { name: 'Libro.fm', path: 'librofm', kinds: ['audiobook'] },
  { name: 'BookBeat (FR)', path: 'bookbeat/market:france', kinds: ['audiobook', 'book'] },
  { name: 'Nextory', path: 'nextory', kinds: ['audiobook', 'book'] },
  { name: 'Skoobe', path: 'skoobe', kinds: ['book', 'audiobook'] },
  { name: 'ElevenReader', path: 'elevenreader', kinds: ['audiobook'] },
  { name: 'Soundbooth Theater', path: 'soundbooththeater', kinds: ['audiobook'] },
  { name: 'Graphic Audio', path: 'graphicaudio', kinds: ['audiobook'] },
  { name: 'Big Finish', path: 'bigfinish', kinds: ['audiobook'] },
  { name: 'Podium Entertainment', path: 'podium', kinds: ['audiobook'] },
  { name: 'ARD Audiothek', path: 'ardaudiothek', kinds: ['audiobook'] },
  { name: 'Audioteka (PL)', path: 'audioteka/lang:pl', kinds: ['audiobook'] },
]

export function CustomProviders({ raw, onSaved }: { raw: string; onSaved: () => void }) {
  const [list, setList] = useState<CustomProvider[]>(() => { try { return JSON.parse(raw) } catch { return [] } })
  const [draft, setDraft] = useState<CustomProvider>({ key: '', name: '', url: '', auth: '', kinds: ['book', 'audiobook'] })
  const save = async (next: CustomProvider[]) => { await api.put('api/admin/settings', { 'metadata.custom': JSON.stringify(next) }); setList(next); onSaved() }
  const keyOf = (name: string) => 'custom-' + name.toLowerCase().normalize('NFD').replace(/[^a-z0-9]+/g, '-').replace(/^-|-$/g, '')
  const add = (c: CustomProvider) => {
    if (!c.name.trim() || !/^https?:\/\//.test(c.url)) return
    const key = keyOf(c.name)
    void save([...list.filter(x => x.key !== key), { ...c, key, auth: c.auth || null }])
  }
  const presets = PRESETS.filter(p => !list.some(c => c.key === keyOf(p.name)))
  return (
    <Card title={t('Sources personnalisées')}>
      <p className="-mt-2 mb-4 text-sm text-dim">{t('Toute source qui répond au format « custom metadata provider ». Ajoutez-la ici, puis placez-la dans l\'ordre des sources.')}</p>
      {list.map(c => (
        <div key={c.key} className="mb-2 flex items-center gap-3 rounded-lg bg-well px-3 py-2 text-sm">
          <div className="min-w-0 flex-1"><div className="font-semibold">{c.name}</div><div className="truncate font-mono text-xs text-dim">{c.url} · {c.kinds.map(k => kindLabel(k)).join(', ')}</div></div>
          <button className="btn btn-danger btn-icon h-8 w-8" onClick={() => void save(list.filter(x => x.key !== c.key))}><Trash2 size={14} /></button>
        </div>
      ))}
      {presets.length > 0 && (
        <div className="mb-4 mt-3">
          <div className="label">{t('Ajout en un clic (service communautaire)')}</div>
          <div className="flex flex-wrap gap-1.5">
            {presets.map(p => (
              <button key={p.name} className="flex items-center gap-1 rounded-full border border-dashed border-line-dark px-2.5 py-1 text-xs text-dim hover:border-accent hover:text-fg"
                onClick={() => add({ key: '', name: p.name, url: AGG + p.path, auth: 'abs', kinds: p.kinds })}><Plus size={12} />{p.name}</button>
            ))}
          </div>
          <p className="mt-1.5 text-xs text-dim">{t('Hébergé bénévolement par la communauté et parfois indisponible.')}</p>
        </div>
      )}
      <div className="label">{t('Autre source')}</div>
      <div className="grid gap-2 sm:grid-cols-2">
        <input className="input h-9" placeholder={t('Nom')} value={draft.name} onChange={e => setDraft(d => ({ ...d, name: e.target.value }))} />
        <input className="input h-9 font-mono text-xs" placeholder="https://provider.example.com" value={draft.url} onChange={e => setDraft(d => ({ ...d, url: e.target.value }))} />
        <input className="input h-9" placeholder={t('En-tête Authorization (facultatif)')} value={draft.auth ?? ''} onChange={e => setDraft(d => ({ ...d, auth: e.target.value }))} />
        <div className="flex flex-wrap items-center gap-1">
          {KINDS.map(k => <button key={k} className={`chip ${draft.kinds.includes(k) ? 'chip-accent' : ''}`} onClick={() => setDraft(d => ({ ...d, kinds: d.kinds.includes(k) ? d.kinds.filter(x => x !== k) : [...d.kinds, k] }))}>{kindLabel(k)}</button>)}
        </div>
      </div>
      <button className="btn btn-primary mt-3 h-9" onClick={() => { add(draft); setDraft({ key: '', name: '', url: '', auth: '', kinds: ['book', 'audiobook'] }) }}><Plus size={15} />{t('Ajouter la source')}</button>
    </Card>
  )
}
