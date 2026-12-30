import { useQuery } from '@tanstack/react-query'
import { Funnel, Minus, Plus, Search, X } from 'lucide-react'
import { useState, type ReactNode } from 'react'
import { api } from '../api'
import { t } from '../i18n'
import type { OwnField } from '../admin/Care'
import { clean, DAYS, HOURS, isEmpty, learnOwn, MISSING_NAMES, ORIGIN_NAMES, PAGES, STATE_NAMES, told, words, write, type Choice, type Choices, type Filter, type FilterKey } from '../find'
import { SORTS } from '../sorts'
import { languageName } from './About'
import { Fold } from './Fold'
import { Spinner } from './Modal'

export const useChoices = (lib?: string, on = true) => useQuery({ queryKey: ['find', 'choices', lib ?? ''], queryFn: () => api.get<Choices>(`api/find/choices${lib ? `?lib=${lib}` : ''}`), staleTime: 60_000, enabled: on })

type Set = (f: Filter) => void

/** Words to take or to leave out: a click takes one, a second click refuses it, a third forgets it. */
function Words({ k, of, f, set, name = x => x }: { k: FilterKey; of: Choice[]; f: Filter; set: Set; name?: (x: string) => string }) {
  const [q, setQ] = useState(''), [all, setAll] = useState(false)
  const { not, any } = words(f[k])
  const click = (v: string) => {
    if (!any.includes(v)) set({ ...f, [k]: write([...any, v], not) })
    else if (!not && any.length === 1) set({ ...f, [k]: write(any, true) })
    else set({ ...f, [k]: write(any.filter(x => x !== v), not) })
  }
  const low = q.trim().toLowerCase(), found = low ? of.filter(c => name(c.name).toLowerCase().includes(low)) : of
  const shown = [...found.filter(c => any.includes(c.name)), ...found.filter(c => !any.includes(c.name))].slice(0, all || low ? 200 : 18)
  return (
    <div>
      {of.length > 18 && <div className="find mb-3"><Search size={15} /><input className="input" value={q} onChange={e => setQ(e.target.value)} placeholder={t('Chercher…')} aria-label={t('Chercher…')} /></div>}
      <div className="flex flex-wrap gap-1.5">
        {shown.map(c => { const on = any.includes(c.name); return (
          <button key={c.name} className={`chip fopt ${on ? not ? 'fopt-not' : 'chip-accent' : ''}`} aria-pressed={on} onClick={() => click(c.name)} title={on && !not && any.length === 1 ? t('Encore une fois : tout sauf celui-ci') : undefined}>
            {on && (not ? <Minus size={13} /> : <Plus size={13} />)}<span className="truncate">{name(c.name)}</span>{c.count > 0 && <small>{c.count}</small>}</button>) })}
        {!all && !low && of.length > 18 && <button className="chip fopt" onClick={() => setAll(true)}>{t('Voir les {n}', { n: of.length })}</button>}
      </div>
      {any.length > 1 && <button className="mt-2.5 text-xs font-semibold text-accent hover:underline" onClick={() => set({ ...f, [k]: write(any, !not) })}>{not ? t('Prendre ceux-là plutôt que les refuser') : t('Refuser ceux-là plutôt que les prendre')}</button>}
    </div>
  )
}

/** A few ready answers for a length, or a number typed by hand. */
function Between({ a, b, ready, f, set, unit }: { a: FilterKey; b: FilterKey; ready: [string, Filter][]; f: Filter; set: Set; unit: string }) {
  const same = (x: Filter) => (f[a] ?? '') === (x[a] ?? '') && (f[b] ?? '') === (x[b] ?? '')
  const field = (k: FilterKey, label: string) => <input className="input h-9 w-24 text-sm" inputMode="numeric" value={f[k] ?? ''} placeholder={label} aria-label={`${label} (${unit})`} onChange={e => set({ ...f, [k]: e.target.value.replace(/[^\d]/g, '').slice(0, 6) || undefined })} />
  return (
    <div className="space-y-3">
      {ready.length > 0 && <div className="flex flex-wrap gap-1.5">{ready.map(([n, x]) => <button key={n} className={`chip fopt ${same(x) ? 'chip-accent' : ''}`} aria-pressed={same(x)} onClick={() => set({ ...f, [a]: undefined, [b]: undefined, ...(same(x) ? {} : x) })}>{t(n)}</button>)}</div>}
      <div className="flex items-center gap-2 text-sm text-dim">{field(a, t('de'))}<span aria-hidden>–</span>{field(b, t('à'))}<span>{unit}</span></div>
    </div>
  )
}

export interface TwoSorts { sort: string; then: string; setThen: (k: string) => void }

export function FilterPanel({ lib, f, set, two, admin }: { lib?: string; f: Filter; set: Set; two?: TwoSorts; admin?: boolean }) {
  const { data: c } = useChoices(lib), own = useQuery({ queryKey: ['fields'], queryFn: () => api.get<OwnField[]>('api/fields'), staleTime: 60_000 }).data ?? []; learnOwn(own)
  if (!c) return <div className="p-10"><Spinner /></div>
  const say = (...keys: FilterKey[]) => { const mine = told(Object.fromEntries(keys.map(k => [k, f[k]]).filter(([, v]) => v))); return mine.length ? <span className="text-accent">{mine[0].not ? `${t('sauf')} ` : ''}{mine.map(x => x.text).join(', ')}</span> : null }
  const line = (id: string, title: string, keys: FilterKey[], body: ReactNode, start = false) => <Fold key={id} id={`find-${id}`} inside title={title} value={say(...keys)} start={start}>{body}</Fold>
  const fixed = (names: Record<string, string>): Choice[] => Object.keys(names).map(name => ({ name, count: 0 }))
  return (
    <div className="filter-lines">
      {line('state', t('Ma lecture'), ['state'], <Words k="state" of={fixed(STATE_NAMES)} f={f} set={set} name={x => t(STATE_NAMES[x] ?? x)} />, true)}
      {c.genres.length > 0 && line('genre', t('Genres'), ['genre'], <Words k="genre" of={c.genres} f={f} set={set} />, true)}
      {c.origins.some(o => ORIGIN_NAMES[o.name]) && line('origin', t('Type'), ['origin'], <Words k="origin" of={c.origins.filter(o => ORIGIN_NAMES[o.name])} f={f} set={set} name={x => t(ORIGIN_NAMES[x])} />)}
      {c.formats.length > 1 && line('format', t('Format'), ['format'], <Words k="format" of={c.formats} f={f} set={set} name={x => x.toUpperCase()} />)}
      {c.languages.length > 1 && line('language', t('Langue'), ['language'], <Words k="language" of={c.languages} f={f} set={set} name={x => languageName(x) ?? x} />)}
      {c.years && c.years.from < c.years.to && line('year', t('Année'), ['from', 'to'], <Between a="from" b="to" ready={decades(c.years.from, c.years.to)} f={f} set={set} unit={`${c.years.from} – ${c.years.to}`} />)}
      {(c.pages > 0 || c.hours > 0) && line('length', t('Longueur'), ['minPages', 'maxPages', 'minHours', 'maxHours'], <div className="space-y-4">
        {c.pages > 0 && <Between a="minPages" b="maxPages" ready={PAGES} f={f} set={set} unit={t('pages')} />}{c.hours > 0 && <Between a="minHours" b="maxHours" ready={HOURS} f={f} set={set} unit="h" />}</div>)}
      {line('rating', t('Note'), ['rating'], <div className="flex flex-wrap gap-1.5">{['9', '8', '7', '6', '5'].map(n => <button key={n} className={`chip fopt ${f.rating === n ? 'chip-accent' : ''}`} aria-pressed={f.rating === n} onClick={() => set({ ...f, rating: f.rating === n ? undefined : n })}>★ {n}+</button>)}</div>)}
      {line('days', t('Date d’ajout'), ['days'], <div className="flex flex-wrap gap-1.5">{DAYS.map(([n, name]) => <button key={n} className={`chip fopt ${f.days === n ? 'chip-accent' : ''}`} aria-pressed={f.days === n} onClick={() => set({ ...f, days: f.days === n ? undefined : n })}>{t(name)}</button>)}</div>)}
      {c.publishers.length > 0 && line('publisher', t('Éditeur'), ['publisher'], <Words k="publisher" of={c.publishers} f={f} set={set} />)}
      {c.tags.length > 0 && line('tag', t('Étiquettes'), ['tag'], <Words k="tag" of={c.tags} f={f} set={set} />)}
      {c.statuses.length > 0 && line('status', t('Statut'), ['status'], <Words k="status" of={c.statuses} f={f} set={set} />)}
      {c.ages.length > 0 && line('age', t('Âge conseillé'), ['age'], <Words k="age" of={c.ages} f={f} set={set} />)}
      {own.length > 0 && line('own', t('Mes champs'), ['own'], <div className="space-y-3">{own.map(o => { const mine = f.own?.startsWith(`${o.key}:`) ? f.own.slice(o.key.length + 1) : null; return <div key={o.key} className="flex flex-wrap items-center gap-1.5"><span className="me-1 text-sm font-semibold">{o.name}</span>{(o.type === 'choice' ? o.choices ?? [] : []).map(v => <button key={v} className={`chip fopt ${mine === v ? 'chip-accent' : ''}`} aria-pressed={mine === v} onClick={() => set({ ...f, own: mine === v ? undefined : `${o.key}:${v}` })}>{v}</button>)}<button className={`chip fopt ${mine === '*' ? 'chip-accent' : ''}`} aria-pressed={mine === '*'} onClick={() => set({ ...f, own: mine === '*' ? undefined : `${o.key}:*` })}>{o.type === 'yes' ? t('Oui') : t('Rempli')}</button></div> })}</div>)}
      {line('holes', t('Ce qui manque'), ['holes', 'missing'], <div className="space-y-3">
        <button className={`chip fopt ${f.holes ? 'chip-accent' : ''}`} aria-pressed={!!f.holes} onClick={() => set({ ...f, holes: f.holes ? undefined : 'true' })}>{t('Il manque des tomes')}</button>
        {admin && <Words k="missing" of={fixed(MISSING_NAMES)} f={f} set={set} name={x => t('Sans {x}', { x: t(MISSING_NAMES[x] ?? x).toLowerCase() })} />}</div>)}
      {two && two.sort !== 'random' && line('then', t('Puis dans l’ordre'), [], <div className="flex flex-wrap gap-1.5">{[['', 'Nom'] as const, ...SORTS.filter(([k]) => k !== 'name' && k !== 'random' && k !== two.sort)].map(([k, n]) => <button key={k} className={`chip fopt ${two.then === k ? 'chip-accent' : ''}`} aria-pressed={two.then === k} onClick={() => two.setThen(k)}>{t(n)}</button>)}</div>)}
    </div>
  )
}

function decades(from: number, to: number): [string, Filter][] {
  const out: [string, Filter][] = [], last = Math.floor(to / 10) * 10
  for (let y = last; y >= Math.floor(from / 10) * 10 && out.length < 6; y -= 10) out.push([`${y}s`, { from: String(y), to: String(y + 9) }])
  return out.length > 1 ? out : []
}

/** The button of the filters, with how many are on; what it opens stays beside the books, which follow at once. */
export function FilterButton({ lib, f, set, two, admin, total }: { lib?: string; f: Filter; set: Set; two?: TwoSorts; admin?: boolean; total?: number }) {
  const [open, setOpen] = useState(false), n = told(f).length
  return (
    <div className="relative">
      <button className={`btn btn-ghost btn-icon shrink-0 ${n ? 'is-on' : ''}`} aria-expanded={open} onClick={() => setOpen(v => !v)} title={t('Filtres')} aria-label={n ? `${t('Filtres')} (${n})` : t('Filtres')}><Funnel size={17} />{n > 0 && <b className="count-dot">{n}</b>}</button>
      {open && <>
        <div className="fixed inset-0 z-40 sm:bg-transparent" onClick={() => setOpen(false)} />
        <div role="dialog" aria-label={t('Filtres')} onKeyDown={e => { if (e.key === 'Escape') setOpen(false) }} className="pop filter-pop z-50 fade-in">
          <div className="filter-head"><Funnel size={16} className="text-accent" /><b>{t('Filtres')}</b>{total != null && <span className="text-sm text-dim">{total}</span>}
            {!isEmpty(f) && <button className="ms-auto text-sm font-semibold text-accent hover:underline" onClick={() => set({})}>{t('Tout enlever')}</button>}
            <button className={`btn btn-icon h-8 w-8 ${isEmpty(f) ? 'ms-auto' : ''}`} onClick={() => setOpen(false)} aria-label={t('Fermer')}><X size={17} /></button></div>
          <div className="filter-body"><FilterPanel lib={lib} f={f} set={x => set(clean(x))} two={two} admin={admin} /></div>
        </div>
      </>}
    </div>
  )
}

/** What is asked for, under the head of the page; a click takes one away. */
export function FilterChips({ f, set, children }: { f: Filter; set: Set; children?: ReactNode }) {
  const all = told(f)
  if (all.length === 0) return null
  return (
    <div className="filter-chips">
      {all.map(x => <button key={x.key} className={`chip fopt ${x.not ? 'fopt-not' : 'chip-accent'}`} onClick={() => set(x.without)} title={t('Enlever')}>{x.not && <Minus size={13} />}<span className="truncate">{x.text}</span><X size={13} /></button>)}
      {children}
    </div>
  )
}
