import { useQueries, useQuery } from '@tanstack/react-query'
import { Link } from '@tanstack/react-router'
import { CircleAlert, KeyRound, Loader2, Search } from 'lucide-react'
import { useState } from 'react'
import { api, type ArtSource, type LibraryKind, type RemoteImage } from '../api'
import type { ArtKind } from './BookPictures'
import { Spinner } from './Modal'
import { LANGUAGES, t } from '../i18n'

interface Start { title: string; author: string | null; titles: string[]; words: string[]; language: string; sources: ArtSource[] }
interface Answer { images: RemoteImage[]; busy: boolean }

// Five questions at a time: a browser has few lines to a server, and the page needs some of them.
let lines = 5
const waiting: (() => void)[] = []
async function inLine<T>(work: () => Promise<T>, signal: AbortSignal): Promise<T> {
  if (lines > 0) lines--; else await new Promise<void>(go => waiting.push(go))
  try { signal.throwIfAborted(); return await work() }
  finally { const next = waiting.shift(); if (next) next(); else lines++ }
}

const recall = (key: string) => { try { return localStorage.getItem(`ath.pictures.${key}`) ?? '' } catch { return '' } }
const retain = (key: string, value: string) => { try { if (value) localStorage.setItem(`ath.pictures.${key}`, value); else localStorage.removeItem(`ath.pictures.${key}`) } catch { /* private window */ } }

const GRID: Record<ArtKind, { grid: string; few: number }> = {
  cover: { grid: 'grid-cols-3 sm:grid-cols-6', few: 6 },
  backdrop: { grid: 'grid-cols-1 sm:grid-cols-2 lg:grid-cols-3', few: 3 },
  banner: { grid: 'grid-cols-1 sm:grid-cols-2', few: 4 },
  poster: { grid: 'grid-cols-3 sm:grid-cols-6', few: 6 },
}

/**
 * Pictures of the online sources: which words, which language, and which source, all of them or one. Each source answers for itself, so a slow one
 * holds nobody up, and what was chosen last for this kind of library is chosen again.
 */
export function OnlinePictures({ url, kind, art, ratio, busy, onPick }: { url: string; kind: LibraryKind; art: ArtKind; ratio: string; busy: string | null; onPick: (i: RemoteImage) => void }) {
  const start = useQuery({ queryKey: ['pictures', url], queryFn: () => api.get<Start>(`${url}/images/sources`) })
  if (!start.data) return start.isError ? <p className="py-10 text-center text-dim">{t('Erreur')}</p> : <Spinner />
  return <Finder key={art} url={url} kind={kind} art={art} ratio={ratio} busy={busy} onPick={onPick} start={start.data} />
}

function Finder({ url, kind, art, ratio, busy, onPick, start }: { url: string; kind: LibraryKind; art: ArtKind; ratio: string; busy: string | null; onPick: (i: RemoteImage) => void; start: Start }) {
  const [form, setForm] = useState({ title: start.title, author: start.author ?? '', lang: recall('lang') })
  const [asked, setAsked] = useState(form)
  const [who, setWho] = useState(() => recall(`${kind}.${art}`))
  const [bad, setBad] = useState<Set<string>>(new Set())
  const can = start.sources.filter(s => s.kinds.includes(art) || (art === 'banner' && s.kinds.includes('backdrop')))
  const ready = can.filter(s => s.configured), locked = can.filter(s => !s.configured)
  const only = ready.find(s => s.key === who) ?? null
  const answers = useQueries({
    queries: ready.map(s => ({
      queryKey: ['pictures', url, art, s.key, asked.title, asked.author, asked.lang], staleTime: 600_000, retry: false, enabled: !only || only.key === s.key,
      queryFn: ({ signal }: { signal: AbortSignal }) => inLine(() => api.get<Answer>(`${url}/images/search?${new URLSearchParams({ source: s.key, kind: art, title: asked.title, author: asked.author, lang: asked.lang })}`, signal), signal),
    })),
  })
  const list = ready.map((s, n) => ({ s, q: answers[n], images: (answers[n].data?.images ?? []).filter(i => !bad.has(i.url)) }))
  const shown = only ? list.filter(x => x.s.key === only.key) : list
  const total = list.reduce((n, x) => n + x.images.length, 0)
  const looking = shown.some(x => x.q.isFetching)

  const ask = (next: typeof form) => { setForm(next); setAsked(next); retain('lang', next.lang) }
  const choose = (key: string) => { setWho(key); retain(`${kind}.${art}`, key) }
  const wide = art !== 'cover'
  // A mood finds a wide picture better than a title does.
  const ideas = [...(form.title !== start.title ? [start.title] : []), ...start.titles, ...(wide ? start.words : [])].filter(x => x !== asked.title)

  const card = (i: RemoteImage) => (
    <button key={i.url} onClick={() => onPick(i)} disabled={!!busy} className="card text-start" title={i.label ?? undefined}>
      <div className="card-img" style={{ aspectRatio: art === 'cover' && (i.kind === 'audiobookCover' || kind === 'podcast') ? '1 / 1' : ratio }}>
        <img src={i.thumb ?? i.url} alt={i.label ?? ''} loading="lazy" referrerPolicy="no-referrer" className={`h-full w-full object-cover ${busy === i.url ? 'opacity-40' : ''}`}
          onError={() => setBad(b => new Set(b).add(i.url))} onLoad={e => { if (e.currentTarget.naturalWidth < 40) setBad(b => new Set(b).add(i.url)) }} />
      </div>
      {i.label && <span className="mt-1.5 line-clamp-2 text-xs leading-snug">{i.label}</span>}
      <span className="block truncate text-xs text-dim">{[i.width && i.height ? `${i.width} × ${i.height}` : null, i.language && !asked.lang ? i.language.toUpperCase() : null, i.author].filter(Boolean).join(', ')}</span>
      {i.license && <span className={`mt-1 inline-block max-w-full truncate rounded px-1.5 py-px text-[11px] font-semibold ${i.free ? 'bg-emerald-500/15 text-emerald-300' : 'bg-fg/10 text-dim'}`}>{i.license}</span>}
    </button>
  )

  return (
    <>
      <form className="grid grid-cols-2 gap-3 sm:grid-cols-[minmax(0,2fr)_minmax(0,1.3fr)_minmax(0,1fr)_auto]" onSubmit={e => { e.preventDefault(); ask(form) }}>
        <div className="max-sm:col-span-2"><label className="label" htmlFor="pic-title">{t('Chercher')}</label><input id="pic-title" className="input" value={form.title} onChange={e => setForm(f => ({ ...f, title: e.target.value }))} /></div>
        <div><label className="label" htmlFor="pic-author">{t('Auteur')}</label><input id="pic-author" className="input" value={form.author} onChange={e => setForm(f => ({ ...f, author: e.target.value }))} /></div>
        <div><label className="label" htmlFor="pic-lang">{t('Langue')}</label>
          <select id="pic-lang" className="input" value={form.lang} onChange={e => ask({ ...form, lang: e.target.value })}>
            <option value="">{t('Toutes les langues')}</option>{LANGUAGES.map(l => <option key={l.id} value={l.id}>{l.name}</option>)}
          </select></div>
        <button className="btn btn-primary self-end max-sm:col-span-2" disabled={!form.title.trim()}><Search size={17} />{t('Rechercher')}</button>
      </form>
      {ideas.length > 0 && (
        <div className="mt-3 flex gap-1.5 overflow-x-auto pb-1 [scrollbar-width:none]">
          {ideas.map(x => <button key={x} type="button" className="chip shrink-0" onClick={() => ask({ ...form, title: x, author: start.words.includes(x) ? '' : form.author || (start.author ?? '') })}>{x}</button>)}
        </div>
      )}

      <div className="mt-4 flex gap-1.5 border-t border-[var(--hair)] pt-4 max-sm:overflow-x-auto max-sm:pb-1 max-sm:[scrollbar-width:none] sm:flex-wrap max-sm:[&>*]:shrink-0" role="group" aria-label={t('Fournisseur')}>
        <button type="button" className={`chip ${only ? '' : 'chip-accent'}`} aria-pressed={!only} onClick={() => choose('')}>{t('Tous les fournisseurs')}{!only && <span className="opacity-60">{total}</span>}{!only && looking && <Loader2 size={12} className="animate-spin" />}</button>
        {list.map(({ s, q, images }) => (
          <button key={s.key} type="button" className={`chip ${only?.key === s.key ? 'chip-accent' : ''} ${q.data && !q.data.busy && images.length === 0 && only?.key !== s.key ? 'opacity-50' : ''}`} aria-pressed={only?.key === s.key} title={s.description ? t(s.description) : undefined} onClick={() => choose(s.key)}>
            {s.name}{q.isFetching ? <Loader2 size={12} className="animate-spin" /> : q.isError || q.data?.busy ? <CircleAlert size={12} className="text-amber-300" aria-label={t('N\'a pas répondu')} /> : q.data && <span className="opacity-60">{images.length}</span>}
          </button>
        ))}
      </div>
      {locked.length > 0 && (
        <p className="mt-2.5 flex items-start gap-1.5 text-xs leading-relaxed text-dim"><KeyRound size={13} className="mt-0.5 shrink-0" />
          <span>{t('Avec une clé, en plus :')} {locked.map(s => s.name).join(', ')}. <Link to="/admin/metadata" className="font-semibold hover:text-accent">{t('Ajouter une clé')}</Link></span></p>
      )}

      <div className="mt-5 space-y-6" aria-busy={looking}>
        {shown.map(({ s, q, images }) => {
          const some = only ? images : images.slice(0, GRID[art].few)
          if (images.length === 0 && !only) return null
          return (
            <section key={s.key}>
              {!only && <div className="mb-2 flex items-baseline gap-3"><h3 className="text-sm font-bold">{s.name}</h3>
                {images.length > some.length && <button type="button" className="text-xs font-semibold text-dim hover:text-accent" onClick={() => choose(s.key)}>{t('Voir les {n}', { n: images.length })}</button>}</div>}
              {images.length > 0 ? <div className={`grid items-start gap-x-3 gap-y-4 ${GRID[art].grid}`}>{some.map(card)}</div>
                : q.isFetching ? <Spinner label={t('Recherche d\'images…')} />
                  : <p className="py-10 text-center text-dim">{q.isError || q.data?.busy ? t('{name} n\'a pas répondu cette fois. Réessayez dans quelques minutes, ou choisissez-en un autre.', { name: s.name }) : t('{name} n\'a rien sous ces mots. Essayez un autre titre, une autre langue ou un autre fournisseur.', { name: s.name })}</p>}
            </section>
          )
        })}
        {!only && total === 0 && (looking ? <Spinner label={t('Recherche d\'images…')} /> : <p className="py-10 text-center text-dim">{t('Aucun fournisseur n\'a d\'image sous ces mots. Essayez un autre titre ou une autre langue, ou prenez une page du livre.')}</p>)}
      </div>
    </>
  )
}
