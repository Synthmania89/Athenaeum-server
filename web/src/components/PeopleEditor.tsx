import { useQuery, useQueryClient } from '@tanstack/react-query'
import { Plus, Search, X } from 'lucide-react'
import { useEffect, useId, useRef, useState } from 'react'
import { api, ApiError, img, type About, type Credited, type FoundPerson, type KnownPerson, type LibraryKind, type Role } from '../api'
import { t, tn } from '../i18n'
import { PersonOut, scopesOf } from './Corrections'
import { base, type Target } from './MetaDialogs'
import { Modal, Spinner } from './Modal'
import { Portrait } from './People'

/** Somebody written on a book. `ids`: who it is at the sources, once chosen. */
export interface Named { name: string; ids?: Record<string, string>; portrait?: string | null; blurhash?: string | null; face?: string }
export type Part = 'authors' | 'artists' | 'narrators' | 'guests'

const same = (a: string, b: string) => { const k = (s: string) => s.normalize('NFD').replace(/[^\p{L}\p{N}]/gu, '').toLowerCase(); return k(a) === k(b) }
const ROLE: Record<Part, Role[]> = { authors: ['author', 'host'], artists: ['artist'], narrators: ['narrator'], guests: ['guest'] }
export const partsOf = (kind: LibraryKind, item: boolean): Part[] => (kind === 'podcast' ? (item ? ['guests', 'authors'] : ['authors']) : kind === 'audiobook' ? ['authors', 'narrators'] : ['authors', 'artists'])
export function partName(part: Part, kind: LibraryKind) {
  if (part === 'guests') return t('Invités')
  if (part === 'narrators') return t('Narrateurs')
  if (part === 'authors') return kind === 'podcast' ? t('Animateurs') : kind === 'comic' || kind === 'manga' ? t('Auteurs (scénario)') : t('Auteurs')
  return kind === 'comic' || kind === 'manga' ? t('Artistes (dessin, couleurs)') : t('Artistes (illustrations, dessins)')
}

/** The names of one part, with the faces that are known. */
export function namedOf(names: string | null | undefined, part: Part, people?: Credited[]): Named[] {
  const known = (people ?? []).filter(p => ROLE[part].includes(p.role))
  // "Handford, Martin" is one person: the server has read it already.
  const list = (names ?? '').split(/[,;]/).map(s => s.trim()).filter(Boolean)
  if (known.length > 0 && list.length > 0 && !list.every(n => known.some(k => same(k.name, n)))) return known.map(k => ({ name: k.name, portrait: k.portrait, blurhash: k.blurhash }))
  return list.map(name => { const k = known.find(x => same(x.name, name)); return { name, portrait: k?.portrait, blurhash: k?.blurhash } })
}
export const sameNames = (a: Named[], b: Named[]) => a.length === b.length && a.every((x, i) => x.name === b[i].name && !x.ids)

function useLater<T>(value: T, ms: number) {
  const [late, setLate] = useState(value)
  useEffect(() => { const id = setTimeout(() => setLate(value), ms); return () => clearTimeout(id) }, [value, ms])
  return late
}

function Face({ name, src }: { name: string; src: string[] }) {
  // Some sources give an address where there is no picture: then the next one, then the initials.
  const [n, setN] = useState(0)
  return (
    <span className="relative shrink-0">
      <Portrait name={name} k={null} size={44} />
      {src[n] && <img key={src[n]} src={src[n]} alt="" loading="lazy" referrerPolicy="no-referrer" onError={() => setN(n + 1)} className="absolute inset-0 h-full w-full rounded-full object-cover object-[50%_20%]" />}
    </span>
  )
}

const years = (p: { born: number | null; died: number | null }) => (p.born && p.died ? `${p.born} – ${p.died}` : p.born ? String(p.born) : p.died ? `† ${p.died}` : null)

/** People of a name: those who are on this server, then those the sources know. */
export function PeopleFound({ q, onPick, onAsIs, online = true, here = true }: { q: string; onPick: (n: Named) => void; onAsIs?: (name: string) => void; online?: boolean; here?: boolean }) {
  const word = useLater(q.trim(), 350)
  const near = useQuery({ queryKey: ['admin', 'people', 'here', word], queryFn: () => api.get<{ here: KnownPerson[] }>(`api/admin/people/search?online=false&q=${encodeURIComponent(word)}`), enabled: here && word.length > 1, staleTime: 30_000 })
  const far = useQuery({ queryKey: ['admin', 'people', 'online', word], queryFn: () => api.get<{ found: FoundPerson[] }>(`api/admin/people/search?q=${encodeURIComponent(word)}`), enabled: online && word.length > 2, staleTime: 300_000 })
  const known = near.data?.here ?? [], found = far.data?.found ?? []
  if (q.trim().length < 2) return null
  return (
    // The field keeps the focus while something is picked here.
    <div className="found" role="group" aria-label={t('Personnes trouvées')} onMouseDown={e => e.preventDefault()}>
      {onAsIs && <button type="button" onClick={() => onAsIs(q.trim())}><span className="grid h-11 w-11 shrink-0 place-items-center rounded-full bg-accent-soft text-accent"><Plus size={19} /></span><span className="min-w-0"><b className="block truncate font-semibold">{t('Ajouter « {name} »', { name: q.trim() })}</b><span className="block text-[.84rem] text-dim">{t('Le nom seulement. La fiche se cherche maintenant ou plus tard.')}</span></span></button>}
      {known.length > 0 && <h4>{t('Déjà sur le serveur')}</h4>}
      {known.map(p => (
        <button type="button" key={p.id} onClick={() => onPick({ name: p.name, portrait: p.portrait, blurhash: p.blurhash })}>
          <Portrait name={p.name} k={p.portrait} hash={p.blurhash} size={44} className="shrink-0" />
          <span className="min-w-0"><b className="block truncate font-semibold">{p.name}</b><span className="block text-[.84rem] text-dim">{[years(p), tn('{n} livre', '{n} livres', p.books)].filter(Boolean).join(', ')}</span></span>
        </button>
      ))}
      {online && word.length > 2 && <h4>{t('En ligne')}</h4>}
      {far.isFetching ? <p className="flex items-center gap-2.5 px-2 py-2.5 text-sm text-dim"><span className="h-4 w-4 animate-spin rounded-full border-2 border-accent border-t-transparent" />{t('Recherche chez les fournisseurs…')}</p>
        : far.isError ? <p className="px-2 py-2.5 text-sm text-dim">{t('Les sources ne répondent pas pour le moment.')}</p>
          : online && word.length > 2 && found.length === 0 && far.data && <p className="px-2 py-2.5 text-sm text-dim">{t('Personne de ce nom chez les fournisseurs.')}</p>}
      {found.map(p => (
        <button type="button" key={JSON.stringify(p.ids)} onClick={() => onPick({ name: p.name, ids: p.ids, face: p.portraits[0] })}>
          <Face name={p.name} src={p.portraits} />
          <span className="min-w-0 flex-1">
            <b className="block truncate font-semibold">{p.name}{years(p) && <span className="ms-2 font-normal text-dim">{years(p)}</span>}</b>
            <span className="line-clamp-2 text-[.84rem] leading-snug text-dim">{[p.description, p.knownFor && t('connu pour {title}', { title: p.knownFor }), p.books ? tn('{n} livre', '{n} livres', p.books) : null].filter(Boolean).join(', ') || p.sources.map(s => s.provider).join(', ')}</span>
          </span>
        </button>
      ))}
    </div>
  )
}

/** The people of one part of a book. A name can be typed as it is, or chosen in a list; a name that is there opens the list again, to say who it is. */
export function PeopleField({ label, value, onChange, hint, tool, onOut }: { /** Asks where a name is taken out of, when there is more than one place. */ onOut?: (name: string) => void; label: string; value: Named[]; onChange: (v: Named[]) => void; hint?: React.ReactNode; tool?: React.ReactNode }) {
  const [text, setText] = useState('')
  /** The name that is being identified. */
  const [who, setWho] = useState<number | null>(null)
  const id = useId(), input = useRef<HTMLInputElement>(null)
  const put = (n: Named) => {
    if (who != null) onChange(value.map((v, i) => (i === who ? n : v)))
    else if (!value.some(v => same(v.name, n.name))) onChange([...value, n])
    else if (n.ids) onChange(value.map(v => (same(v.name, n.name) ? n : v)))
    setText(''); setWho(null); input.current?.focus()
  }
  const open = (i: number) => { setWho(who === i ? null : i); setText(who === i ? '' : value[i].name); input.current?.focus() }
  return (
    // A name that was typed and not confirmed is kept when the field is left.
    <div onBlur={e => { if (!e.currentTarget.contains(e.relatedTarget as Node | null) && who == null && text.trim().length > 1) { onChange(value.some(v => same(v.name, text)) ? value : [...value, { name: text.trim().replace(/[,;]/g, ' ') }]); setText('') } }}>
      <div className="mb-1.5 flex items-center justify-between gap-3"><label className="label mb-0" htmlFor={id}>{label}</label>{tool}</div>
      <div className="named" onClick={e => { if (e.target === e.currentTarget) input.current?.focus() }}>
        {value.map((v, i) => (
          <span key={v.name + i} data-on={who === i}>
            <button type="button" onClick={() => open(i)} title={t('Dire qui c\'est')}>
              {v.face ? <img src={v.face} alt="" referrerPolicy="no-referrer" onError={e => { e.currentTarget.style.visibility = 'hidden' }} className="h-[1.75rem] w-[1.75rem] shrink-0 rounded-full object-cover object-[50%_20%]" /> : <Portrait name={v.name} k={v.portrait ?? null} hash={v.blurhash} size={28} className="shrink-0" />}
              <span className="truncate">{v.name}</span>{!v.portrait && !v.ids && <Search size={13} className="shrink-0 text-dim" />}
            </button>
            <button type="button" onClick={() => { if (onOut) onOut(v.name); else onChange(value.filter((_, k) => k !== i)); setWho(null); setText('') }} aria-label={t('Retirer {name}', { name: v.name })} title={t('Retirer')}><X size={14} /></button>
          </span>
        ))}
        <input ref={input} id={id} value={text} autoComplete="off" placeholder={value.length === 0 ? t('Chercher ou écrire un nom…') : t('Ajouter…')}
          onChange={e => setText(e.target.value)}
          onKeyDown={e => {
            if ((e.key === 'Enter' || e.key === ',' || e.key === ';') && text.trim()) { e.preventDefault(); if (who == null) put({ name: text.trim().replace(/[,;]/g, ' ') }) }
            else if (e.key === 'Backspace' && !text && value.length > 0) { if (onOut) onOut(value[value.length - 1].name); else onChange(value.slice(0, -1)) }
            else if (e.key === 'Escape' && text) { e.stopPropagation(); setText(''); setWho(null) }
          }} />
      </div>
      {who != null && value[who] && <p className="mt-2 text-sm text-dim">{t('Choisissez la bonne fiche pour « {name} ».', { name: value[who].name })}</p>}
      <PeopleFound q={text} onPick={put} onAsIs={who == null ? name => put({ name }) : undefined} here={who == null} />
      {hint}
    </div>
  )
}

/** Names that the entries with this title give, for a book that has no author. */
function Suggested({ target, onPick }: { target: Target; onPick: (name: string) => void }) {
  const { data, isLoading } = useQuery({ queryKey: ['suggest', base(target)], queryFn: () => api.get<{ name: string; count: number; of: number; title: string }[]>(`${base(target)}/people/suggest`), staleTime: 300_000, retry: false })
  if (isLoading) return <p className="mt-2 text-sm text-dim">{t('Recherche d\'après le titre…')}</p>
  if (!data || data.length === 0) return null
  return (
    <div className="mt-2.5 flex flex-wrap items-center gap-1.5 text-sm">
      <span className="text-dim">{t('D\'après le titre :')}</span>
      {data.slice(0, 5).map(v => <button type="button" key={v.name} className="chip" title={v.title} onClick={() => onPick(v.name)}><Plus size={13} />{v.name}</button>)}
    </div>
  )
}

/** Saves the parts that changed. */
export async function savePeople(target: Target, now: Partial<Record<Part, Named[]>>, before: Partial<Record<Part, Named[]>>) {
  const body = Object.fromEntries(Object.entries(now).filter(([k, v]) => !sameNames(v, before[k as Part] ?? [])).map(([k, v]) => [k, v.map(n => ({ name: n.name, ids: n.ids ?? null }))]))
  if (Object.keys(body).length === 0) return false
  await api.put(`${base(target)}/people`, body)
  return true
}

/** "Authors and artists": everybody who made this book. */
export function PeopleDialog({ target, onClose, onSaved }: { target: Target; onClose: () => void; onSaved: () => void }) {
  const kind = target.data.kind, item = target.type === 'item'
  const id = target.type === 'series' ? target.data.id : target.data.card.id
  const people = useQueryClient().getQueryData<About>([target.type, id, 'about'])?.people
  const parts = partsOf(kind, item)
  const qc = useQueryClient()
  const [out, setOut] = useState<{ part: Part; name: string } | null>(null)
  const [before, setBefore] = useState(() => Object.fromEntries(parts.map(p => [p, namedOf((target.data as unknown as Record<string, string | null>)[p], p, people)])) as Partial<Record<Part, Named[]>>)
  const [now, setNow] = useState(before)
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<string | null>(null)
  const save = async () => {
    setBusy(true); setError(null)
    try { await savePeople(target, now, before); onSaved(); onClose() } catch (e) { setError(e instanceof ApiError ? e.message : t('Erreur')); setBusy(false) }
  }
  return (
    <Modal title={kind === 'podcast' ? (item ? t('Invités et animateurs') : t('Animateurs')) : kind === 'audiobook' ? t('Auteurs et narrateurs') : t('Auteurs et artistes')} onClose={onClose}
      footer={<><button className="btn btn-ghost" onClick={onClose}>{t('Annuler')}</button><button className="btn btn-primary" disabled={busy} onClick={() => void save()}>{busy ? '…' : t('Enregistrer')}</button></>}>
      <div className="grid grid-cols-[minmax(0,1fr)] gap-6">
        {parts.map(p => <PeopleField key={p} label={partName(p, kind)} value={now[p] ?? []} onOut={target.type === 'series' && target.data.items.length > 1 ? name => setOut({ part: p, name }) : undefined} onChange={v => setNow(n => ({ ...n, [p]: v }))}
          hint={p === 'authors' && kind !== 'podcast' && (now[p] ?? []).length === 0 && <Suggested target={target} onPick={name => setNow(n => ({ ...n, [p]: [...(n[p] ?? []), { name }] }))} />} />)}
      </div>
      <p className="mt-5 text-sm text-dim">{t('Touchez un nom pour choisir sa fiche : la photo et la biographie viennent avec. Ce que vous écrivez ici n\'est plus changé par les sources.')}</p>
      {error && <p className="mt-3 text-sm text-red-400">{error}</p>}
      {out && <PersonOut name={out.name} roles={[kind === 'podcast' && out.part === 'authors' ? 'host' : ROLE[out.part][0]]} scopes={scopesOf(target)} onClose={() => setOut(null)} onDone={(_, by) => {
        const swap = (l: Named[] = []) => (by ? l.map(n => (n.name === out.name ? { name: by } : n)) : l.filter(n => n.name !== out.name))
        setNow(n => ({ ...n, [out.part]: swap(n[out.part]) })); setBefore(n => ({ ...n, [out.part]: swap(n[out.part]) }))
        for (const k of [['series'], ['item'], ['person'], ['people'], ['shelves']]) void qc.invalidateQueries({ queryKey: k })
      }} />}
    </Modal>
  )
}

/** Who a person is, chosen among those the sources know under that name. */
export function IdentifyPerson({ id, name, onClose, onDone }: { id: number; name: string; onClose: () => void; onDone: (found: boolean) => void }) {
  const [q, setQ] = useState(name)
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<string | null>(null)
  const pick = async (n: Named) => {
    if (!n.ids) return
    setBusy(true); setError(null)
    try { const r = await api.post<{ found: boolean }>(`api/admin/people/${id}/identify`, { name: n.name, ids: n.ids }); onDone(r.found); onClose() } catch (e) { setError(e instanceof ApiError ? e.message : t('Erreur')); setBusy(false) }
  }
  return (
    <Modal title={t('Identifier')} onClose={onClose}>
      <div className="find"><Search size={16} /><input className="input" autoFocus value={q} onChange={e => setQ(e.target.value)} aria-label={t('Nom')} /></div>
      {busy ? <Spinner label={t('Recherche de la fiche…')} /> : <PeopleFound q={q} onPick={n => void pick(n)} here={false} />}
      {error && <p className="mt-3 text-sm text-red-400">{error}</p>}
    </Modal>
  )
}

export const portraitUrl = (k: string) => img(k, 200)
