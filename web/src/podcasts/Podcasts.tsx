import { useQuery, useQueryClient } from '@tanstack/react-query'
import { Link, useNavigate, useParams } from '@tanstack/react-router'
import { ArrowLeft, Check, Clock, Download, FileUp, Mic, Plus, RefreshCw, Rss, Search, Settings2, Trash2, X } from 'lucide-react'
import { useRef, useState, type FormEvent } from 'react'
import { ago, type AdminLibrary } from '../admin/ui'
import { api, ApiError, formatHours } from '../api'
import { useMe } from '../auth'
import { Modal, Spinner, Toast } from '../components/Modal'
import { useInLibrary } from '../here'
import { locale, t, tn } from '../i18n'

// Podcasts the server follows: subscribe to a feed, choose what it downloads, and the episodes that are not in the library.

type Mode = 'nothing' | 'new' | 'everything'
interface Feed { id: number; libraryId: number; title: string; author: string | null; summary: string | null; image: string | null; seriesId: number | null; mode: Mode; keep: number; checkedAt: string | null; url: string | null; folder: string | null; error: string | null; checking: boolean; total: number; waiting: number; downloaded: number; failed: number }
interface Episode { id: number; title: string; summary: string | null; publishedAt: string | null; duration: number | null; size: number; number: number | null; state: 'listed' | 'waiting' | 'downloaded' | 'failed' | 'removed'; itemId: number | null; mine: boolean; error: string | null }
interface FeedDetail { feed: Feed; now: { episodeId: number; done: number; total: number } | null; episodes: Episode[] }
interface Found { title: string; author: string | null; image: string | null; url: string; episodes: number; genre: string | null; feedId: number | null }

function Art({ src, size, className = '' }: { src: string | null; size: number; className?: string }) {
  const [broken, setBroken] = useState(false)
  return src && !broken
    ? <img src={src} alt="" loading="lazy" referrerPolicy="no-referrer" onError={() => setBroken(true)} className={`shrink-0 rounded-xl object-cover shadow-lg ${className}`} style={{ width: size, height: size }} />
    : <span className={`grid shrink-0 place-items-center rounded-xl bg-accent-soft text-accent ${className}`} style={{ width: size, height: size }}><Mic size={size * .42} /></span>
}

function useSay() {
  const [toast, setToast] = useState<{ text: string; tone?: 'ok' | 'error' } | null>(null)
  const say = (text: string, tone?: 'ok' | 'error') => { setToast({ text, tone }); setTimeout(() => setToast(null), 3500) }
  return { say, fail: (e: unknown) => say(e instanceof ApiError ? e.message : t('Erreur'), 'error'), node: toast && <Toast text={toast.text} tone={toast.tone} /> }
}

// ------------------------------------------------------------------ in a podcast library

/** The button of the library, for administrators. */
export function SubscribeButton({ library }: { library: number }) {
  const me = useMe()
  const [open, setOpen] = useState(false)
  if (!me.isAdmin) return null
  return (
    <>
      <button className="btn btn-primary" onClick={() => setOpen(true)}><Rss size={17} />{t('S\'abonner à un podcast')}</button>
      {open && <SubscribeDialog library={library} onClose={() => setOpen(false)} />}
    </>
  )
}

/** Shows that have been subscribed to and have no episode in the library yet. */
export function WaitingShows({ library }: { library: number }) {
  const qc = useQueryClient()
  const busy = useRef(false)
  const { data } = useQuery({
    queryKey: ['podcasts', library], queryFn: async () => {
      const list = await api.get<Feed[]>(`api/podcasts?library=${library}`)
      const now = list.some(f => f.waiting > 0 || f.downloaded > 0 && f.seriesId == null)
      // The first episodes are there: show the new series.
      if (busy.current) void qc.invalidateQueries({ queryKey: ['series-list'] })
      busy.current = now
      return list
    }, refetchInterval: q => (q.state.data?.some(f => f.checking || f.waiting > 0 || f.downloaded > 0 && f.seriesId == null) ? 4000 : 60_000),
  })
  const list = (data ?? []).filter(f => f.seriesId == null)
  if (list.length === 0) return null
  return (
    <section className="mb-8">
      <h2 className="sect-title mb-4">{t('Abonnements sans épisode téléchargé')}</h2>
      <div className="grid gap-3 md:grid-cols-2 xl:grid-cols-3">
        {list.map(f => (
          <Link key={f.id} to="/podcast/$id" params={{ id: String(f.id) }} className="surface flex items-center gap-4 p-3.5 transition hover:border-hair">
            <Art src={f.image} size={72} />
            <span className="min-w-0">
              <span className="block truncate text-[1.05rem] font-semibold">{f.title}</span>
              <span className={`block text-sm ${f.error ? 'text-red-300' : 'text-dim'}`}>{f.error ? t(f.error) : f.waiting > 0 ? tn('{n} épisode en téléchargement', '{n} épisodes en téléchargement', f.waiting) : tn('{n} épisode dans le flux', '{n} épisodes dans le flux', f.total)}</span>
            </span>
          </Link>
        ))}
      </div>
    </section>
  )
}

export function SubscribeDialog({ library, onClose, address }: { library: number; onClose: () => void; address?: string }) {
  const qc = useQueryClient()
  const navigate = useNavigate()
  const [q, setQ] = useState(address ?? '')
  const [asked, setAsked] = useState(address ?? '')
  const [picked, setPicked] = useState<Found | null>(null)
  const [mode, setMode] = useState<Mode>('new')
  const [latest, setLatest] = useState(3)
  const [keep, setKeep] = useState(0)
  const [root, setRoot] = useState('')
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<string | null>(null)
  const [done, setDone] = useState<string | null>(null)
  const file = useRef<HTMLInputElement>(null)
  const libs = useQuery({ queryKey: ['admin', 'libraries'], queryFn: () => api.get<AdminLibrary[]>('api/admin/libraries') })
  const paths = libs.data?.find(l => l.id === library)?.paths ?? []
  const found = useQuery({ queryKey: ['podcasts', 'search', asked], queryFn: () => api.get<Found[]>(`api/podcasts/search?q=${encodeURIComponent(asked)}`), enabled: !!asked, retry: false, staleTime: 300_000 })
  const show = picked ?? (address && found.data?.length === 1 ? found.data[0] : null)
  const search = (e: FormEvent) => { e.preventDefault(); setPicked(null); setError(null); setAsked(q.trim()) }
  const subscribe = async () => {
    setBusy(true); setError(null)
    try {
      const r = await api.post<{ id: number }>('api/podcasts', { url: show!.url, libraryId: library, root: root || null, mode, latest: mode === 'new' ? latest : 0, keep })
      void qc.invalidateQueries({ queryKey: ['podcasts'] }); void qc.invalidateQueries({ queryKey: ['podcast'] })
      onClose()
      if (!address) void navigate({ to: '/podcast/$id', params: { id: String(r.id) } })
    } catch (e) { setError(e instanceof ApiError ? e.message : t('Erreur')) } finally { setBusy(false) }
  }
  const opml = async (f: File) => {
    const form = new FormData(); form.append('file', f)
    setBusy(true); setError(null)
    try {
      const r = await api.post<{ found: number; added: number }>(`api/podcasts/opml?library=${library}`, form)
      setDone(t('{added} abonnements ajoutés sur {found}.', r)); void qc.invalidateQueries({ queryKey: ['podcasts'] })
    } catch (e) { setError(e instanceof ApiError ? e.message : t('Erreur')) } finally { setBusy(false) }
  }
  return (
    <Modal title={t('S\'abonner à un podcast')} onClose={onClose} footer={show ? <>
      {!address && <button className="btn btn-ghost me-auto" onClick={() => { setPicked(null); setError(null) }}><ArrowLeft size={16} className="flip" />{t('Retour')}</button>}
      <button className="btn btn-primary" disabled={busy || show.feedId != null} onClick={() => void subscribe()}>{busy ? <RefreshCw size={16} className="animate-spin" /> : <Rss size={16} />}{t('S\'abonner')}</button>
    </> : <>
      <button className="btn btn-ghost" disabled={busy} onClick={() => file.current?.click()}><FileUp size={16} />{t('Importer un fichier OPML')}</button>
      <input ref={file} type="file" accept=".opml,.xml" className="hidden" onChange={e => { const f = e.target.files?.[0]; if (f) void opml(f); e.target.value = '' }} />
    </>}>
      {error && <p className="mb-4 text-sm text-red-300" role="alert">{error}</p>}
      {done && <p className="mb-4 text-sm text-accent" role="status">{done}</p>}
      {show ? (
        <div className="space-y-6">
          <div className="flex items-center gap-4"><Art src={show.image} size={96} /><div className="min-w-0"><h3 className="text-xl font-bold leading-tight">{show.title}</h3><p className="mt-1 text-sm text-dim">{show.author}</p><p className="text-sm text-dim">{tn('{n} épisode', '{n} épisodes', show.episodes)}</p></div></div>
          {show.feedId != null ? <p className="text-dim">{t('Ce podcast est déjà suivi.')}</p> : <>
            <Choices mode={mode} setMode={setMode} count={show.episodes} latest={latest} setLatest={setLatest} />
            <Keep value={keep} onChange={setKeep} />
            {paths.length > 1 && <div><label className="label" htmlFor="pod-root">{t('Dossier')}</label><select id="pod-root" className="input" value={root || paths[0]} onChange={e => setRoot(e.target.value)}>{paths.map(p => <option key={p}>{p}</option>)}</select></div>}
          </>}
        </div>
      ) : (
        <>
          <form onSubmit={search} role="search" className="flex gap-2">
            <div className="find flex-1"><Search size={17} /><input autoFocus className="input !h-11 !text-base" value={q} onChange={e => setQ(e.target.value)} placeholder={t('Nom du podcast ou adresse du flux')} aria-label={t('Nom du podcast ou adresse du flux')} /></div>
            <button className="btn btn-primary !h-11" disabled={!q.trim()}>{t('Chercher')}</button>
          </form>
          <div className="mt-5 min-h-52">
            {found.isFetching ? <Spinner label={t('Recherche…')} /> : found.error ? <p className="py-8 text-center text-sm text-red-300">{found.error instanceof ApiError ? found.error.message : t('Erreur')}</p>
              : !asked ? <p className="py-8 text-center text-sm text-dim">{t('Les nouveaux épisodes arriveront tout seuls dans cette bibliothèque.')}</p>
              : found.data?.length === 0 ? <p className="py-8 text-center text-sm text-dim">{t('Aucun résultat.')}</p> : (
              <ul className="space-y-1">
                {found.data?.map(f => (
                  <li key={f.url}><button className="entry !gap-4" onClick={() => setPicked(f)}><Art src={f.image} size={56} /><span className="min-w-0 flex-1"><span className="block truncate font-semibold">{f.title}</span><span className="block truncate text-sm font-normal text-dim">{[f.author, f.genre].filter(Boolean).join(', ')}</span></span>{f.feedId != null && <span className="chip chip-accent"><Check size={13} />{t('Suivi')}</span>}</button></li>
                ))}
              </ul>
            )}
          </div>
        </>
      )}
    </Modal>
  )
}

function Choices({ mode, setMode, count, latest, setLatest }: { mode: Mode; setMode: (m: Mode) => void; count: number; latest?: number; setLatest?: (n: number) => void }) {
  const row = (m: Mode, title: string, help?: React.ReactNode) => (
    <label className={`choice flex cursor-pointer items-start gap-3 ${mode === m ? 'choice-on' : ''}`}>
      <input type="radio" name="feed-mode" className="mt-1 accent-[var(--accent)]" checked={mode === m} onChange={() => setMode(m)} />
      <span>{title}{help && <span className="mt-0.5 block text-sm font-normal text-dim">{help}</span>}</span>
    </label>
  )
  return (
    <fieldset className="space-y-2">
      <legend className="label">{t('Télécharger')}</legend>
      {row('new', t('Les nouveaux épisodes, dès leur sortie'), latest !== undefined && setLatest && (
        <span className="mt-1.5 flex items-center gap-2">{t('et les derniers déjà sortis :')}<select className="input h-8 w-auto text-sm" value={latest} onChange={e => setLatest(Number(e.target.value))} aria-label={t('et les derniers déjà sortis :')}>{[0, 1, 3, 5, 10, 25].map(n => <option key={n} value={n}>{n}</option>)}</select></span>
      ))}
      {row('everything', t('Tous les épisodes'), tn('{n} épisode', '{n} épisodes', count))}
      {row('nothing', t('Rien tout seul : je choisis les épisodes'))}
    </fieldset>
  )
}

const Keep = ({ value, onChange }: { value: number; onChange: (n: number) => void }) => (
  <div>
    <label className="label" htmlFor="pod-keep">{t('Garder sur le serveur')}</label>
    <select id="pod-keep" className="input" value={value} onChange={e => onChange(Number(e.target.value))}>
      <option value={0}>{t('Tous les épisodes téléchargés')}</option>
      {[3, 5, 10, 20, 50, 100].map(n => <option key={n} value={n}>{t('Les {n} plus récents', { n })}</option>)}
    </select>
    {value > 0 && <p className="mt-1.5 text-sm text-dim">{t('Les plus anciens sont effacés du disque, sauf ceux que quelqu\'un est en train d\'écouter.')}</p>}
  </div>
)

// ------------------------------------------------------------------ one show

function useFeed(key: string, path: string) {
  const qc = useQueryClient()
  const before = useRef(0)
  return useQuery({
    queryKey: ['podcast', key], retry: false,
    queryFn: async () => {
      const d = await api.get<FeedDetail>(path)
      const tied = d.episodes.filter(e => e.itemId != null).length
      // A new episode came into the library while the page was open.
      if (before.current && tied !== before.current) { void qc.invalidateQueries({ queryKey: ['series'] }); void qc.invalidateQueries({ queryKey: ['home'] }) }
      before.current = tied
      return d
    },
    refetchInterval: q => { const d = q.state.data; return d && (d.now || d.feed.waiting > 0 || d.feed.checking || d.episodes.some(e => e.state === 'downloaded' && e.itemId == null)) ? 2000 : false },
  })
}

/** On the page of a show: what its feed has that the library has not, or the way to subscribe to it. */
export function FeedSection({ seriesId, library, rss }: { seriesId: number; library: number; rss: string | undefined }) {
  const me = useMe()
  const { data, error } = useFeed(`show-${seriesId}`, `api/podcasts/show/${seriesId}`)
  const [open, setOpen] = useState(false)
  if (data) return <FeedPanel d={data} />
  if (!error || !me.isAdmin || !rss) return null
  return (
    <section className="mt-10">
      <h2 className="sect-title mb-2">{t('Nouveaux épisodes')}</h2>
      <p className="mb-4 text-dim">{t('Abonnez le serveur à ce podcast : les nouveaux épisodes arriveront tout seuls.')}</p>
      <button className="btn btn-ghost" onClick={() => setOpen(true)}><Rss size={17} />{t('S\'abonner')}</button>
      {open && <SubscribeDialog library={library} address={rss} onClose={() => setOpen(false)} />}
    </section>
  )
}

/** /podcast/<id>: a subscription with no episode in the library yet; then it leads to the show. */
export function PodcastPage() {
  const { id } = useParams({ strict: false }) as { id: string }
  const { data, error } = useFeed(`feed-${id}`, `api/podcasts/${id}`)
  useInLibrary(data?.feed.libraryId)
  if (error) return <div className="page text-center text-dim">{t('Page introuvable.')}</div>
  if (!data) return <div className="page"><Spinner /></div>
  const f = data.feed
  return (
    <div className="page max-w-[72rem]">
      <div className="flex flex-col items-center gap-7 text-center sm:flex-row sm:items-end sm:text-start">
        <Art src={f.image} size={208} className="!rounded-2xl" />
        <div className="min-w-0 pb-1">
          <h1 className="page-title">{f.title}</h1>
          <div className="facts mt-3 justify-center sm:justify-start">{f.author && <span className="font-semibold text-fg">{f.author}</span>}<span>{tn('{n} épisode', '{n} épisodes', f.total)}</span></div>
          {f.seriesId != null && <Link to="/series/$id" params={{ id: String(f.seriesId) }} className="btn btn-primary mt-5"><Mic size={17} />{t('Voir dans la bibliothèque')}</Link>}
        </div>
      </div>
      {f.summary && <p className="prose-summary mt-8 max-w-3xl">{f.summary}</p>}
      <FeedPanel d={data} />
    </div>
  )
}

function FeedPanel({ d }: { d: FeedDetail }) {
  const me = useMe()
  const qc = useQueryClient()
  const { say, fail, node } = useSay()
  const [all, setAll] = useState(false)
  const [settings, setSettings] = useState(false)
  const [checking, setChecking] = useState(false)
  const f = d.feed
  const list = d.episodes.filter(e => e.state !== 'downloaded' || e.itemId == null)
  const reload = () => qc.invalidateQueries({ queryKey: ['podcast'] })
  const ask = async (ids: number[], action: 'download' | 'cancel') => { try { await api.post(`api/podcasts/${f.id}/episodes`, { ids, action }); await reload() } catch (e) { fail(e) } }
  const check = async () => { setChecking(true); try { await api.post(`api/podcasts/${f.id}/check`, {}); await reload(); say(t('Flux relu.')) } catch (e) { fail(e) } finally { setChecking(false) } }
  const shown = all ? list : list.slice(0, 8)
  return (
    <section className="mt-12">
      <div className="mb-4 flex flex-wrap items-center gap-x-4 gap-y-3">
        <div className="me-auto min-w-0">
          <h2 className="sect-title">{t('Dans le flux')}<small>{list.length}</small></h2>
          <p className={`text-sm ${f.error ? 'text-red-300' : 'text-dim'}`}>{f.error ? t(f.error) : f.checkedAt ? t('lu {when}', { when: ago(f.checkedAt) }) : t('jamais lu')}{!f.error && <>, {f.mode === 'new' ? t('les nouveaux épisodes sont téléchargés') : f.mode === 'everything' ? t('tout est téléchargé') : t('rien n\'est téléchargé tout seul')}</>}</p>
        </div>
        {me.isAdmin && <div className="flex gap-2">
          <button className="btn btn-ghost h-9 text-sm" disabled={checking} onClick={() => void check()}><RefreshCw size={15} className={checking ? 'animate-spin' : ''} />{t('Vérifier')}</button>
          <button className="btn btn-ghost h-9 text-sm" onClick={() => setSettings(true)}><Settings2 size={15} />{t('Réglages')}</button>
        </div>}
      </div>
      {list.length === 0 ? <p className="text-dim">{t('Tous les épisodes du flux sont dans la bibliothèque.')}</p> : (
        <ul className="surface divide-y divide-[var(--hair)] overflow-hidden">
          {shown.map(e => {
            const now = d.now?.episodeId === e.id ? d.now : null
            const pct = now && now.total > 0 ? Math.min(100, now.done / now.total * 100) : null
            return (
              <li key={e.id} className="flex items-center gap-4 px-4 py-3.5 sm:px-5">
                <div className="min-w-0 flex-1">
                  <div className="font-semibold leading-snug">{e.title}</div>
                  <div className="mt-0.5 flex flex-wrap gap-x-3 text-sm text-dim">
                    {e.publishedAt && <span>{new Date(e.publishedAt).toLocaleDateString(locale(), { day: 'numeric', month: 'long', year: 'numeric' })}</span>}
                    {e.duration != null && <span>{formatHours(e.duration)}</span>}
                    {e.size > 0 && <span>{Math.round(e.size / 1048576)} {t('Mo')}</span>}
                    {e.error && <span className="text-red-300">{t(e.error)}</span>}
                  </div>
                  {e.summary && <p className="mt-1.5 line-clamp-2 text-sm leading-relaxed text-dim">{e.summary}</p>}
                  {now && <div className="meter mt-2.5" role="progressbar" aria-valuenow={pct ?? undefined}><span className={pct == null ? 'animate-pulse' : ''} style={{ width: `${pct ?? 100}%` }} /></div>}
                </div>
                {e.state === 'downloaded' ? <span className="chip">{t('Arrive dans la bibliothèque')}</span>
                  : e.state === 'waiting' ? <span className="flex items-center gap-2 text-sm text-dim">{now ? (pct != null ? `${Math.round(pct)} %` : '…') : <><Clock size={15} /><span className="max-sm:hidden">{t('En attente')}</span></>}{me.isAdmin && <button className="btn btn-ghost btn-icon h-9 w-9" title={t('Annuler')} aria-label={t('Annuler')} onClick={() => void ask([e.id], 'cancel')}><X size={16} /></button>}</span>
                  : me.isAdmin && <button className="btn btn-ghost h-9 text-sm" onClick={() => void ask([e.id], 'download')}><Download size={15} /><span className="max-sm:hidden">{t('Télécharger')}</span></button>}
              </li>
            )
          })}
        </ul>
      )}
      {list.length > 8 && <button className="btn btn-ghost mt-4" onClick={() => setAll(v => !v)}>{all ? t('Moins') : <><Plus size={16} />{t('Voir les {n} épisodes', { n: list.length })}</>}</button>}
      {settings && <FeedSettings f={f} onClose={() => setSettings(false)} onDone={text => { void reload(); void qc.invalidateQueries({ queryKey: ['podcasts'] }); say(text) }} />}
      {node}
    </section>
  )
}

function FeedSettings({ f, onClose, onDone }: { f: Feed; onClose: () => void; onDone: (text: string) => void }) {
  const navigate = useNavigate()
  const [mode, setMode] = useState(f.mode)
  const [keep, setKeep] = useState(f.keep)
  const [url, setUrl] = useState(f.url ?? '')
  const [error, setError] = useState<string | null>(null)
  const save = async () => { try { await api.put(`api/podcasts/${f.id}`, { mode, keep, url }); onDone(t('Enregistré.')); onClose() } catch (e) { setError(e instanceof ApiError ? e.message : t('Erreur')) } }
  const leave = async () => {
    if (!confirm(t('Ne plus suivre « {name} » ? Les épisodes déjà téléchargés restent dans la bibliothèque.', { name: f.title }))) return
    await api.del(`api/podcasts/${f.id}`); onDone(t('Le serveur ne suit plus ce podcast.')); onClose()
    if (f.seriesId == null) void navigate({ to: '/library/$id', params: { id: String(f.libraryId) } })
  }
  return (
    <Modal title={f.title} onClose={onClose} footer={<><button className="btn btn-danger me-auto" onClick={() => void leave()}><Trash2 size={16} />{t('Se désabonner')}</button><button className="btn btn-primary" onClick={() => void save()}>{t('Enregistrer')}</button></>}>
      <div className="space-y-6">
        <Choices mode={mode} setMode={setMode} count={f.total} />
        <Keep value={keep} onChange={setKeep} />
        <div><label className="label" htmlFor="pod-url">{t('Adresse du flux')}</label><input id="pod-url" dir="ltr" className="input" type="url" value={url} onChange={e => setUrl(e.target.value)} /></div>
        {f.folder && <p className="text-sm text-dim">{t('Dossier')} : <span className="font-mono text-xs [overflow-wrap:anywhere]">{f.folder}</span></p>}
        {error && <p className="text-sm text-red-300">{error}</p>}
      </div>
    </Modal>
  )
}
