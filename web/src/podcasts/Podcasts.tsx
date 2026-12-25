import { keepPreviousData, useInfiniteQuery, useQuery, useQueryClient } from '@tanstack/react-query'
import { Link, useNavigate, useParams } from '@tanstack/react-router'
import { ArrowLeft, BellOff, Check, Clock, Download, FileUp, Link2, ListPlus, Mic, RefreshCw, Rss, Search, Settings2, X } from 'lucide-react'
import { createContext, useContext, useDeferredValue, useEffect, useMemo, useRef, useState, type FormEvent, type ReactNode } from 'react'
import { ago, Toggle, type AdminLibrary } from '../admin/ui'
import { api, ApiError, formatHours, img } from '../api'
import { useMe } from '../auth'
import { Modal, Spinner, Toast } from '../components/Modal'
import { useInLibrary } from '../here'
import { locale, t, tn } from '../i18n'

// Podcasts the server follows: subscribe to a feed, choose what it downloads, and the episodes that are not in the library.

type Mode = 'nothing' | 'new' | 'everything'
interface Feed { id: number; libraryId: number; title: string; author: string | null; summary: string | null; image: string | null; seriesId: number | null; mode: Mode; keep: number; checkedAt: string | null; url: string | null; folder: string | null; error: string | null; checking: boolean; total: number; waiting: number; downloaded: number; mine: number; failed: number }
interface Episode { id: number; title: string; summary: string | null; publishedAt: string | null; duration: number | null; size: number; number: number | null; state: 'listed' | 'waiting' | 'downloaded' | 'failed' | 'removed'; itemId: number | null; mine: boolean; error: string | null; picture: boolean; page: string | null }
type Now = { episodeId: number; done: number; total: number } | null
interface FeedDetail { feed: Feed; now: Now; episodes: Episode[] }
interface EpisodesPage { total: number; counts: { all: number; missing: number; here: number; waiting: number }; now: Now; items: Episode[] }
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

/** The picture of an episode, or that of its show; whole when it is that of a film. The server makes them small: feeds give three thousand pixels. */
const Film = createContext<{ film: boolean; found: () => void }>({ film: false, found: () => {} })
/** The lines of a list keep one margin: as soon as one picture is wide, all of them stand in a wide place. */
function EpisodeLines({ children }: { children: ReactNode }) {
  const [film, setFilm] = useState(false)
  const value = useMemo(() => ({ film, found: () => setFilm(true) }), [film])
  return <Film.Provider value={value}><ul className="surface divide-y divide-[var(--hair)] overflow-hidden">{children}</ul></Film.Provider>
}
function EpisodeArt({ e, feed }: { e: Episode; feed: number }) {
  const { film, found } = useContext(Film)
  const [wide, setWide] = useState(false)
  const [broken, setBroken] = useState(false)
  const shape = `shrink-0 rounded-lg shadow-lg ${wide ? 'aspect-video w-[4.5rem] sm:w-[7.75rem]' : 'aspect-square w-[4.5rem]'}`
  return <span className={`grid w-[4.5rem] shrink-0 place-items-center ${film ? 'sm:w-[7.75rem]' : ''}`}>{broken ? <span className={`grid place-items-center bg-accent-soft text-accent ${shape}`}><Mic size={28} /></span>
    : <img src={img(e.picture ? `episode/${e.id}` : `feed/${feed}`, 400)} alt="" loading="lazy" decoding="async" className={`bg-well object-cover ${shape}`} onError={() => setBroken(true)} onLoad={x => { if (x.currentTarget.naturalWidth > x.currentTarget.naturalHeight * 1.3) { setWide(true); found() } }} />}</span>
}

/** "https://www.spreaker.com/show/1/episodes/feed" → "spreaker.com": two shows of nearly the same name are told apart by who publishes them. */
const host = (url: string) => { try { return new URL(url).hostname.replace(/^(www|feeds?|rss\d?|api)\./, '') } catch { return null } }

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
            <Art src={img(`feed/${f.id}`, 200)!} size={72} />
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

/**
 * Finds a podcast and subscribes to it. With <c>series</c>, for a show that came another way: the subscription goes on in its folder. With <c>instead</c>,
 * the subscription stays and reads another feed.
 */
export function SubscribeDialog({ library, onClose, address, series, instead, onDone }: { library: number; onClose: () => void; address?: string; series?: { id: number; name: string }; instead?: Feed; onDone?: (text: string) => void }) {
  const qc = useQueryClient()
  const navigate = useNavigate()
  const first = address ?? series?.name ?? instead?.title ?? ''
  const [q, setQ] = useState(first)
  const [asked, setAsked] = useState(first)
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
      if (instead) {
        await api.put(`api/podcasts/${instead.id}`, { mode: instead.mode, keep: instead.keep, url: show!.url })
        await api.post(`api/podcasts/${instead.id}/check`, {})
        void qc.invalidateQueries({ queryKey: ['podcasts'] }); void qc.invalidateQueries({ queryKey: ['podcast'] })
        onDone?.(t('L\'abonnement suit maintenant ce flux.')); onClose()
        return
      }
      const r = await api.post<{ id: number; doubles?: number; left?: string | null }>('api/podcasts', { url: show!.url, libraryId: library, root: root || null, mode, latest: mode === 'new' && !series ? latest : 0, keep, seriesId: series?.id ?? null })
      void qc.invalidateQueries({ queryKey: ['podcasts'] }); void qc.invalidateQueries({ queryKey: ['podcast'] })
      if (series) {
        onDone?.(r.doubles ? tn('Relié. {n} épisode était dans les deux dossiers : l\'autre copie est restée dans {folder}.', 'Relié. {n} épisodes étaient dans les deux dossiers : les autres copies sont restées dans {folder}.', r.doubles, { folder: r.left ?? '' }) : t('Relié : les nouveaux épisodes arriveront dans ce podcast.'))
        void qc.invalidateQueries({ queryKey: ['series'] }); onClose()
        return
      }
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
    <Modal title={instead ? t('Suivre un autre flux') : series ? t('Relier à un abonnement') : t('S\'abonner à un podcast')} onClose={onClose} footer={show ? <>
      {(!address || picked) && <button className="btn btn-ghost me-auto" onClick={() => { setPicked(null); setError(null) }}><ArrowLeft size={16} className="flip" />{t('Retour')}</button>}
      <button className="btn btn-primary" disabled={busy || (show.feedId != null && (!series || !!instead))} onClick={() => void subscribe()}>{busy ? <RefreshCw size={16} className="animate-spin" /> : series ? <Link2 size={16} /> : <Rss size={16} />}{instead ? t('Prendre ce flux') : series ? t('Relier') : t('S\'abonner')}</button>
    </> : series || instead ? undefined : <>
      <button className="btn btn-ghost" disabled={busy} onClick={() => file.current?.click()}><FileUp size={16} />{t('Importer un fichier OPML')}</button>
      <input ref={file} type="file" accept=".opml,.xml" className="hidden" onChange={e => { const f = e.target.files?.[0]; if (f) void opml(f); e.target.value = '' }} />
    </>}>
      {error && <p className="mb-4 text-sm text-red-300" role="alert">{error}</p>}
      {done && <p className="mb-4 text-sm text-accent" role="status">{done}</p>}
      {show ? (
        <div className="space-y-6">
          <div className="flex items-center gap-4"><Art src={show.image} size={96} /><div className="min-w-0"><h3 className="text-xl font-bold leading-tight">{show.title}</h3><p className="mt-1 text-sm text-dim">{show.author}</p><p className="text-sm text-dim">{[tn('{n} épisode', '{n} épisodes', show.episodes), host(show.url)].filter(Boolean).join(', ')}</p></div></div>
          {series && <p className="text-dim">{show.feedId != null ? t('Le serveur suit déjà ce podcast, dans un autre dossier. Ses épisodes rejoindront ceux de « {name} », et la suite arrivera ici.', { name: series.name }) : t('Les épisodes de « {name} » qui sont déjà là sont reconnus et ne sont pas téléchargés de nouveau. Les nouveaux arrivent dans le même dossier.', { name: series.name })}</p>}
          {instead ? <p className="text-dim">{t('Les épisodes déjà téléchargés sont gardés, et retrouvés dans le nouveau flux par leur titre et leur date.')}</p> : show.feedId != null ? !series && <p className="text-dim">{t('Ce podcast est déjà suivi.')}</p> : <>
            <Choices mode={mode} setMode={setMode} count={show.episodes} latest={series ? undefined : latest} setLatest={series ? undefined : setLatest} />
            <Keep value={keep} onChange={setKeep} />
            {!series && paths.length > 1 && <div><label className="label" htmlFor="pod-root">{t('Dossier')}</label><select id="pod-root" className="input" value={root || paths[0]} onChange={e => setRoot(e.target.value)}>{paths.map(p => <option key={p}>{p}</option>)}</select></div>}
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
                  <li key={f.url}><button className="entry !gap-4" onClick={() => setPicked(f)}><Art src={f.image} size={56} /><span className="min-w-0 flex-1"><span className="block truncate font-semibold">{f.title}</span><span className="block truncate text-sm font-normal text-dim">{[f.author, f.episodes > 0 && tn('{n} épisode', '{n} épisodes', f.episodes), host(f.url)].filter(Boolean).join(', ')}</span></span>{f.feedId != null && <span className="chip chip-accent"><Check size={13} />{t('Suivi')}</span>}</button></li>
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

function useFeed(key: string, path: string, on = true) {
  const qc = useQueryClient()
  const before = useRef(0)
  return useQuery({
    queryKey: ['podcast', key], retry: false, enabled: on, staleTime: 5000,
    queryFn: async () => {
      const d = await api.get<FeedDetail>(path)
      const tied = d.feed.downloaded - d.episodes.filter(e => e.state === 'downloaded' && e.itemId == null).length
      // A new episode came into the library while the page was open.
      if (before.current && tied !== before.current) { void qc.invalidateQueries({ queryKey: ['series'] }); void qc.invalidateQueries({ queryKey: ['home'] }) }
      before.current = tied
      return d
    },
    refetchInterval: q => { const d = q.state.data; return d && (d.now || d.feed.waiting > 0 || d.feed.checking || d.episodes.some(e => e.state === 'downloaded' && e.itemId == null)) ? 2000 : false },
  })
}

type Dialog = null | 'find' | 'link' | 'instead' | 'settings' | 'leave'

/** Every window about the subscription of a show: from its page, its menu, or the page of the subscription. */
export function FeedDialogs({ open, setOpen, feed, series, library, rss, say }: { open: Dialog; setOpen: (d: Dialog) => void; feed?: Feed; series?: { id: number; name: string }; library: number; rss?: string; say: (text: string, tone?: 'ok' | 'error') => void }) {
  const qc = useQueryClient()
  const close = () => setOpen(null)
  if (open === 'link' && series) return <SubscribeDialog library={library} series={series} address={rss} onDone={say} onClose={close} />
  if (!feed) return null
  if (open === 'find') return <EpisodeFinder f={feed} onClose={close} />
  if (open === 'instead') return <SubscribeDialog library={library} instead={feed} onDone={say} onClose={close} />
  if (open === 'leave') return <LeaveDialog f={feed} onClose={close} onDone={say} />
  if (open === 'settings') return <FeedSettings f={feed} onClose={close} onLeave={() => setOpen('leave')} onOther={() => setOpen('instead')} onDone={text => { void qc.invalidateQueries({ queryKey: ['podcast'] }); void qc.invalidateQueries({ queryKey: ['podcasts'] }); say(text) }} />
  return null
}

/** The subscription of a show, for whoever may change it. */
export const useShowFeed = (seriesId: number, on: boolean) => useFeed(`show-${seriesId}`, `api/podcasts/show/${seriesId}`, on)

/** Next to "Listen": more episodes, or the way to subscribe to a show that came another way. */
export function FeedButton({ seriesId, name, library, rss }: { seriesId: number; name: string; library: number; rss?: string }) {
  const { data, error } = useShowFeed(seriesId, true)
  const [open, setOpen] = useState<Dialog>(null)
  const { say, node } = useSay()
  if (!data && !error) return null
  return (
    <>
      {data ? <button className="btn btn-ghost" onClick={() => setOpen('find')}><ListPlus size={18} />{t('Ajouter des épisodes')}</button>
        : <button className="btn btn-ghost" onClick={() => setOpen('link')}><Rss size={18} />{t('Relier à un abonnement')}</button>}
      <FeedDialogs open={open} setOpen={setOpen} feed={data?.feed} series={{ id: seriesId, name }} library={library} rss={rss} say={say} />
      {node}
    </>
  )
}

/** On the page of a show: what its feed has that the library has not. */
export function FeedSection({ seriesId, name }: { seriesId: number; name: string }) {
  const { data } = useShowFeed(seriesId, true)
  return data ? <FeedPanel d={data} series={{ id: seriesId, name }} /> : null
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
        <Art src={img(`feed/${f.id}`, 400)!} size={208} className="!rounded-2xl" />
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

function FeedPanel({ d, series }: { d: FeedDetail; series?: { id: number; name: string } }) {
  const me = useMe()
  const qc = useQueryClient()
  const { say, fail, node } = useSay()
  const [open, setOpen] = useState<Dialog>(null)
  const [checking, setChecking] = useState(false)
  const f = d.feed
  const missing = f.total - f.downloaded
  const reload = () => qc.invalidateQueries({ queryKey: ['podcast'] })
  const ask = async (ids: number[], action: 'download' | 'cancel') => { try { await api.post(`api/podcasts/${f.id}/episodes`, { ids, action }); await reload() } catch (e) { fail(e) } }
  const check = async () => { setChecking(true); try { await api.post(`api/podcasts/${f.id}/check`, {}); await reload(); say(t('Flux relu.')) } catch (e) { fail(e) } finally { setChecking(false) } }
  return (
    <section className="mt-12">
      <div className="mb-4 flex flex-wrap items-center gap-x-4 gap-y-3">
        <div className="me-auto min-w-0">
          <h2 className="sect-title">{t('Pas encore téléchargés')}<small>{missing}</small></h2>
          <p className={`text-sm ${f.error ? 'text-red-300' : 'text-dim'}`}>{f.error ? t(f.error) : f.checkedAt ? t('lu {when}', { when: ago(f.checkedAt) }) : t('jamais lu')}{!f.error && <>, {f.mode === 'new' ? t('les nouveaux épisodes sont téléchargés') : f.mode === 'everything' ? t('tout est téléchargé') : t('rien n\'est téléchargé tout seul')}</>}</p>
        </div>
        {me.isAdmin && <div className="flex flex-wrap gap-2">
          <button className="btn btn-ghost h-9 text-sm" disabled={checking} onClick={() => void check()}><RefreshCw size={15} className={checking ? 'animate-spin' : ''} />{t('Vérifier')}</button>
          <button className="btn btn-ghost h-9 text-sm" onClick={() => setOpen('settings')}><Settings2 size={15} />{t('Réglages')}</button>
          <button className="btn btn-ghost h-9 text-sm" onClick={() => setOpen('leave')}><BellOff size={15} />{t('Se désabonner')}</button>
        </div>}
      </div>
      {d.episodes.length === 0 ? <p className="text-dim">{t('Tous les épisodes du flux sont dans la bibliothèque.')}</p> : (
        <EpisodeLines>{d.episodes.map(e => <EpisodeLine key={e.id} e={e} feed={f.id} now={d.now} admin={me.isAdmin} ask={ask} />)}</EpisodeLines>
      )}
      {me.isAdmin && f.total > 0 && <button className="btn btn-primary mt-4" onClick={() => setOpen('find')}><Search size={16} />{t('Chercher dans les {n} épisodes', { n: f.total.toLocaleString(locale()) })}</button>}
      <FeedDialogs open={open} setOpen={setOpen} feed={f} series={series} library={f.libraryId} say={say} />
      {node}
    </section>
  )
}

/** One episode of a feed: its picture, what it is about, and whether it is here. With `pick`, it can be ticked. */
function EpisodeLine({ e, feed, now, admin, ask, pick }: { e: Episode; feed: number; now: Now; admin: boolean; ask: (ids: number[], action: 'download' | 'cancel') => Promise<void>; pick?: { on: boolean; toggle: () => void } }) {
  const coming = now?.episodeId === e.id ? now : null
  const pct = coming && coming.total > 0 ? Math.min(100, coming.done / coming.total * 100) : null
  const here = e.state === 'downloaded'
  const free = !here && e.state !== 'waiting'
  return (
    <li className={`flex items-center gap-3.5 px-4 py-3.5 sm:gap-4 sm:px-5 ${pick?.on ? 'bg-accent-soft' : ''}`}>
      {pick && <input type="checkbox" className="h-5 w-5 shrink-0 accent-[var(--accent)] disabled:opacity-0" checked={pick.on} disabled={!free} onChange={pick.toggle} aria-label={e.title} />}
      <EpisodeArt e={e} feed={feed} />
      <div className={`min-w-0 flex-1 ${pick && free ? 'cursor-pointer' : ''}`} onClick={pick && free ? pick.toggle : undefined}>
        <div className="line-clamp-3 font-semibold leading-snug [overflow-wrap:anywhere]">{e.title}</div>
        <div className="mt-0.5 flex flex-wrap gap-x-3 text-sm text-dim">
          {e.publishedAt && <span>{new Date(e.publishedAt).toLocaleDateString(locale(), { day: 'numeric', month: 'long', year: 'numeric' })}</span>}
          {e.duration != null && <span>{formatHours(e.duration)}</span>}
          {e.size > 0 && <span>{Math.round(e.size / 1048576)} {t('Mo')}</span>}
          {e.error && <span className="text-red-300">{t(e.error)}</span>}
        </div>
        {e.summary && <p className="mt-1.5 line-clamp-2 text-sm leading-relaxed text-dim max-sm:hidden">{e.summary}</p>}
        {coming && <div className="meter mt-2.5" role="progressbar" aria-valuenow={pct ?? undefined}><span className={pct == null ? 'animate-pulse' : ''} style={{ width: `${pct ?? 100}%` }} /></div>}
      </div>
      {here ? e.itemId != null ? <Link to="/item/$id" params={{ id: String(e.itemId) }} className="chip chip-accent shrink-0"><Check size={13} /><span className="max-sm:sr-only">{t('Téléchargé')}</span></Link> : <span className="chip shrink-0">{t('Arrive dans la bibliothèque')}</span>
        : e.state === 'waiting' ? <span className="flex shrink-0 items-center gap-2 text-sm text-dim">{coming ? (pct != null ? `${Math.round(pct)} %` : '…') : <><Clock size={15} /><span className="max-sm:hidden">{t('En attente')}</span></>}{admin && <button className="btn btn-ghost btn-icon h-9 w-9" title={t('Annuler')} aria-label={t('Annuler')} onClick={() => void ask([e.id], 'cancel')}><X size={16} /></button>}</span>
        : admin && <button className={`btn btn-ghost h-9 shrink-0 text-sm ${pick ? 'max-sm:hidden' : ''}`} aria-label={`${t('Télécharger')} : ${e.title}`} onClick={() => void ask([e.id], 'download')}><Download size={15} /><span className="max-sm:hidden">{t('Télécharger')}</span></button>}
    </li>
  )
}

/** Everything a podcast has made, to search in and choose from. What is in the library says so. */
export function EpisodeFinder({ f, onClose }: { f: Feed; onClose: () => void }) {
  const qc = useQueryClient()
  const { fail, say, node } = useSay()
  const [text, setText] = useState('')
  const [show, setShow] = useState<'all' | 'missing' | 'here'>('missing')
  const [order, setOrder] = useState<'newest' | 'oldest'>('newest')
  const [picked, setPicked] = useState<Map<number, number>>(new Map())
  const q = useDeferredValue(text.trim())
  const list = useInfiniteQuery({
    queryKey: ['podcast', 'episodes', f.id, q, show, order], initialPageParam: 0, placeholderData: keepPreviousData,
    queryFn: ({ pageParam }) => api.get<EpisodesPage>(`api/podcasts/${f.id}/episodes?limit=40&offset=${pageParam}&show=${show}&order=${order}&q=${encodeURIComponent(q)}`),
    getNextPageParam: (last, all) => { const n = all.reduce((sum, p) => sum + p.items.length, 0); return last.items.length > 0 && n < last.total ? n : undefined },
    refetchInterval: x => x.state.data?.pages.some(p => p.now || p.items.some(e => e.state === 'waiting' || (e.state === 'downloaded' && e.itemId == null))) ? 2500 : false,
  })
  const { hasNextPage, isFetchingNextPage, fetchNextPage } = list
  const end = useRef<HTMLDivElement>(null)
  useEffect(() => {
    if (!end.current || !hasNextPage || isFetchingNextPage) return
    const o = new IntersectionObserver(seen => { if (seen.some(e => e.isIntersecting)) void fetchNextPage() }, { rootMargin: '600px' })
    o.observe(end.current)
    return () => o.disconnect()
  }, [hasNextPage, isFetchingNextPage, fetchNextPage])
  const head = list.data?.pages[0]
  const seen = new Set<number>()
  const rows = list.data?.pages.flatMap(p => p.items).filter(e => !seen.has(e.id) && seen.add(e.id)) ?? []
  const free = rows.filter(e => e.state !== 'downloaded' && e.state !== 'waiting')
  const toggle = (e: Episode) => setPicked(m => { const n = new Map(m); if (!n.delete(e.id)) n.set(e.id, e.size); return n })
  const ask = async (ids: number[], action: 'download' | 'cancel') => {
    try {
      await api.post(`api/podcasts/${f.id}/episodes`, { ids, action })
      if (action === 'download') { setPicked(m => { const n = new Map(m); ids.forEach(i => n.delete(i)); return n }); say(tn('{n} épisode en téléchargement', '{n} épisodes en téléchargement', ids.length)) }
      await qc.invalidateQueries({ queryKey: ['podcast'] })
    } catch (e) { fail(e) }
  }
  const size = [...picked.values()].reduce((a, b) => a + b, 0)
  const tab = (v: typeof show, label: string, n?: number) => <button type="button" aria-pressed={show === v} onClick={() => setShow(v)} className={`chip !h-9 !px-3.5 ${show === v ? 'chip-accent' : ''}`}>{label}{n != null && <span className="opacity-70">{n.toLocaleString(locale())}</span>}</button>
  return (
    <Modal title={f.title} onClose={onClose} wide footer={<>
      {free.length > 0 && <button className="btn btn-ghost me-auto" onClick={() => setPicked(m => free.every(e => m.has(e.id)) ? new Map() : new Map([...m, ...free.map(e => [e.id, e.size] as const)]))}>{free.every(e => picked.has(e.id)) ? t('Ne rien choisir') : tn('Choisir le {n} affiché', 'Choisir les {n} affichés', free.length)}</button>}
      <button className="btn btn-primary" disabled={picked.size === 0} onClick={() => void ask([...picked.keys()], 'download')}><Download size={16} />{picked.size === 0 ? t('Télécharger') : `${tn('Télécharger {n} épisode', 'Télécharger {n} épisodes', picked.size)}${size > 0 ? ` (${size > 1.5e9 ? `${(size / 1073741824).toLocaleString(locale(), { maximumFractionDigits: 1 })} ${t('Go')}` : `${Math.round(size / 1048576)} ${t('Mo')}`})` : ''}`}</button>
    </>}>
      <div className="sticky -top-5 z-10 -mx-5 -mt-5 mb-4 space-y-3 border-b border-line-dark px-5 pb-4 pt-5" style={{ background: 'var(--drawer)' }}>
        <div className="find"><Search size={17} /><input autoFocus={!matchMedia('(pointer: coarse)').matches} className="input !h-11 !text-base" value={text} onChange={e => setText(e.target.value)} placeholder={t('Un invité, un sujet, un numéro…')} aria-label={t('Chercher un épisode')} /></div>
        <div className="flex flex-wrap items-center gap-2">
          {tab('missing', t('Pas encore téléchargés'), head?.counts.missing)}{tab('here', t('Déjà téléchargés'), head?.counts.here)}{tab('all', t('Tous'), head?.counts.all)}
          <select className="input ms-auto h-9 w-auto rounded-full text-sm" aria-label={t('Ordre')} value={order} onChange={e => setOrder(e.target.value as typeof order)}><option value="newest">{t('Les plus récents d\'abord')}</option><option value="oldest">{t('Les plus anciens d\'abord')}</option></select>
        </div>
      </div>
      {!list.data ? list.error ? <p className="py-10 text-center text-red-300">{t('Erreur')}</p> : <Spinner /> : rows.length === 0 ? <p className="py-10 text-center text-dim">{q ? t('Aucun résultat.') : show === 'missing' ? t('Tous les épisodes du flux sont dans la bibliothèque.') : t('Aucun épisode téléchargé.')}</p> : (
        <EpisodeLines>{rows.map(e => <EpisodeLine key={e.id} e={e} feed={f.id} now={head?.now ?? null} admin ask={ask} pick={{ on: picked.has(e.id), toggle: () => toggle(e) }} />)}</EpisodeLines>
      )}
      <div ref={end} aria-hidden className="h-px" />
      {node}
    </Modal>
  )
}

function LeaveDialog({ f, onClose, onDone }: { f: Feed; onClose: () => void; onDone: (text: string, tone?: 'ok' | 'error') => void }) {
  const qc = useQueryClient()
  const navigate = useNavigate()
  const [files, setFiles] = useState(false)
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<string | null>(null)
  const leave = async () => {
    setBusy(true); setError(null)
    try {
      const r = await api.del<{ left: number }>(`api/podcasts/${f.id}?files=${files}`)
      for (const k of ['podcast', 'podcasts', 'series', 'series-list', 'home']) void qc.invalidateQueries({ queryKey: [k] })
      onDone(r && r.left > 0 ? t('Désabonné. Certains fichiers n\'ont pas pu être effacés.') : t('Le serveur ne suit plus ce podcast.'), r && r.left > 0 ? 'error' : 'ok'); onClose()
      if (f.seriesId == null || files) void navigate({ to: '/library/$id', params: { id: String(f.libraryId) } })
    } catch (e) { setError(e instanceof ApiError ? e.message : t('Erreur')); setBusy(false) }
  }
  return (
    <Modal title={t('Se désabonner')} onClose={onClose} footer={<><button className="btn btn-ghost" onClick={onClose}>{t('Annuler')}</button><button className="btn btn-danger" disabled={busy} onClick={() => void leave()}><BellOff size={16} />{t('Se désabonner')}</button></>}>
      <p>{t('Le serveur ne cherchera plus les nouveaux épisodes de « {name} ».', { name: f.title })}</p>
      {f.mine > 0 ? <div className="mt-4"><Toggle checked={files} onChange={setFiles} label={tn('Effacer aussi le {n} épisode que l\'abonnement a téléchargé', 'Effacer aussi les {n} épisodes que l\'abonnement a téléchargés', f.mine)} help={files ? t('Les fichiers sont effacés du disque, pour toujours.') : t('Sinon, ils restent dans la bibliothèque.')} /></div> : null}
      {error && <p className="mt-3 text-sm text-red-300">{error}</p>}
    </Modal>
  )
}

function FeedSettings({ f, onClose, onDone, onLeave, onOther }: { f: Feed; onClose: () => void; onDone: (text: string) => void; onLeave: () => void; onOther: () => void }) {
  const [mode, setMode] = useState(f.mode)
  const [keep, setKeep] = useState(f.keep)
  const [url, setUrl] = useState(f.url ?? '')
  const [error, setError] = useState<string | null>(null)
  const save = async () => { try { await api.put(`api/podcasts/${f.id}`, { mode, keep, url }); onDone(t('Enregistré.')); onClose() } catch (e) { setError(e instanceof ApiError ? e.message : t('Erreur')) } }
  return (
    <Modal title={f.title} onClose={onClose} footer={<><button className="btn btn-danger me-auto" onClick={onLeave}><BellOff size={16} />{t('Se désabonner')}</button><button className="btn btn-primary" onClick={() => void save()}>{t('Enregistrer')}</button></>}>
      <div className="space-y-6">
        <Choices mode={mode} setMode={setMode} count={f.total} />
        <Keep value={keep} onChange={setKeep} />
        <div>
          <label className="label" htmlFor="pod-url">{t('Adresse du flux')}</label>
          <div className="flex gap-2"><input id="pod-url" dir="ltr" className="input min-w-0 flex-1" type="url" value={url} onChange={e => setUrl(e.target.value)} /><button className="btn btn-ghost shrink-0" onClick={onOther}><Search size={16} />{t('En choisir un autre')}</button></div>
        </div>
        {f.folder && <p className="text-sm text-dim">{t('Dossier')} : <span className="font-mono text-xs [overflow-wrap:anywhere]">{f.folder}</span></p>}
        {error && <p className="text-sm text-red-300">{error}</p>}
      </div>
    </Modal>
  )
}
