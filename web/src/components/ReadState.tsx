import { useQuery, useQueryClient } from '@tanstack/react-query'
import { Bookmark, BookOpen, Check, ChevronDown, CirclePause, CircleSlash, Clock, Plus, RotateCcw, Star, Trash2, type LucideIcon } from 'lucide-react'
import { useEffect, useRef, useState, type ReactNode } from 'react'
import { api, ApiError, formatHours } from '../api'
import { locale, t, tn } from '../i18n'
import { STATES, VIAS, type BookJournal, type BookState, type Reading, type Sitting } from '../journal'
import { Modal, Spinner } from './Modal'

export const STATE_ICONS: Record<BookState, LucideIcon> = { want: Bookmark, reading: BookOpen, finished: Check, paused: CirclePause, dropped: CircleSlash }
export const day = (d: string | null, long = false) => (d ? new Date(d).toLocaleDateString(locale(), { day: 'numeric', month: long ? 'long' : 'short', year: 'numeric' }) : null)

export const useBookJournal = (id: number) => useQuery({ queryKey: ['item', id, 'journal'], queryFn: () => api.get<BookJournal>(`api/items/${id}/journal`), staleTime: 15_000 })

/** What has to be asked again after a change of state. */
export function useStateChanged() {
  const qc = useQueryClient()
  return () => { for (const k of ['item', 'series', 'home', 'shelves', 'me', 'series-list']) void qc.invalidateQueries({ queryKey: [k] }) }
}

/** Where this person is with a book, in one button: to read, reading, paused, given up, read. */
export function StateButton({ id, finished, onFinished }: { id: number; finished: boolean; onFinished: (finished: boolean) => Promise<void> }) {
  const { data } = useBookJournal(id), changed = useStateChanged()
  const [open, setOpen] = useState(false), box = useRef<HTMLDivElement>(null)
  const state: BookState | null = finished ? 'finished' : data?.state === 'finished' ? null : data?.state ?? null
  const Icon = state ? STATE_ICONS[state] : Bookmark
  const pick = async (s: BookState | 'none') => {
    setOpen(false)
    if (s === 'finished') await onFinished(true)
    else {
      if (finished || s === 'none') await onFinished(false)
      if (s !== 'reading' || state !== 'finished') await api.put(`api/items/${id}/state`, { state: s })
    }
    changed()
  }
  useEffect(() => { if (open) box.current?.querySelector<HTMLElement>('[role=menuitemradio]')?.focus() }, [open])
  const move = (e: React.KeyboardEvent) => {
    if (e.key === 'Escape') { setOpen(false); return }
    if (e.key !== 'ArrowDown' && e.key !== 'ArrowUp') return
    e.preventDefault(); const all = [...box.current!.querySelectorAll<HTMLElement>('[role^=menuitem]')], n = all.indexOf(document.activeElement as HTMLElement)
    all[(n + (e.key === 'ArrowDown' ? 1 : -1) + all.length) % all.length]?.focus()
  }
  return (
    <div ref={box} className="relative" onKeyDown={move}>
      <button className={`btn btn-ghost ${state ? '' : ''}`} aria-haspopup="menu" aria-expanded={open} onClick={() => setOpen(v => !v)}><Icon size={17} className={state ? 'text-accent' : ''} />{state ? t(STATES[state]) : t('Ma lecture')}<ChevronDown size={15} className="opacity-60" /></button>
      {open && <>
        <div className="fixed inset-0 z-30" onClick={() => setOpen(false)} />
        <div role="menu" className="pop absolute start-0 top-[calc(100%+.5rem)] z-40 w-56 p-1.5 text-start fade-in">
          {(Object.keys(STATES) as BookState[]).map(s => { const I = STATE_ICONS[s]; return <button key={s} role="menuitemradio" aria-checked={s === state} className={`entry ${s === state ? 'entry-on' : ''}`} onClick={() => void pick(s)}><I size={17} />{t(STATES[s])}</button> })}
          {state && <button role="menuitem" className="entry mt-1 border-t border-line-dark" onClick={() => void pick('none')}><RotateCcw size={17} />{state === 'want' ? t('Enlever de la liste') : t('Pas lu')}</button>}
        </div>
      </>}
    </div>
  )
}

/** The story of a book for this person: how many times, how long, and when. */
export function MyReadings({ id }: { id: number }) {
  const { data } = useBookJournal(id), [open, setOpen] = useState<Reading | 'new' | null>(null)
  if (!data || data.reads.length === 0 && data.sessions === 0) return null
  return (
    <section className="mt-10">
      <h2 className="sect-title mb-4">{t('Mes lectures')}{data.seconds > 59 && <small>{formatHours(data.seconds)}</small>}</h2>
      <div className="surface divide-y divide-[var(--hair)] overflow-hidden">
        {data.reads.map(r => <button key={r.id} className="flex w-full flex-wrap items-center gap-x-4 gap-y-1 px-4 py-3 text-start hover:bg-fg/6" onClick={() => setOpen(r)}><ReadingLine r={r} /></button>)}
        <button className="flex w-full items-center gap-3 px-4 py-3 text-start text-sm font-semibold text-dim hover:bg-fg/6 hover:text-fg" onClick={() => setOpen('new')}><Plus size={16} />{t('Ajouter une lecture passée')}</button>
      </div>
      {open && <ReadingDialog item={id} r={open === 'new' ? null : open} onClose={() => setOpen(null)} />}
    </section>
  )
}

export function ReadingLine({ r }: { r: Reading }) {
  const I = STATE_ICONS[r.state], when = r.state === 'reading' || r.state === 'paused' ? r.startedAt && t('depuis le {d}', { d: day(r.startedAt)! }) : r.startedAt && r.endedAt && day(r.startedAt) !== day(r.endedAt) ? t('du {a} au {b}', { a: day(r.startedAt)!, b: day(r.endedAt)! }) : day(r.endedAt)
  return <>
    <I size={16} className="shrink-0 text-accent" />
    <span className="font-semibold">{t(STATES[r.state])}{r.nth > 1 && <span className="ms-2 font-normal text-dim">{t('{n}e fois', { n: r.nth })}</span>}</span>
    <span className="text-sm text-dim">{when || t('sans date')}</span>
    {r.rating != null && <Stars value={r.rating} />}
    <span className="ms-auto text-sm tabular-nums text-dim">{[r.seconds > 59 && formatHours(r.seconds), r.sessions > 0 && tn('{n} séance', '{n} séances', r.sessions), r.state !== 'finished' && r.percent > 0 && `${Math.round(r.percent * 100)} %`].filter(Boolean).join(', ')}</span>
    {r.note && <span className="w-full truncate ps-8 text-sm text-dim">{r.note}</span>}
  </>
}

/** Five stars, by halves. Without `onPick` they are only shown. */
export function Stars({ value, onPick }: { value: number | null; onPick?: (n: number | null) => void }) {
  const [over, setOver] = useState<number | null>(null), n = over ?? value ?? 0
  const one = (k: number): ReactNode => <span className="relative inline-block h-[1em] w-[1em]"><Star className="absolute inset-0 h-full w-full text-fg/25" /><span className="absolute inset-y-0 start-0 overflow-hidden" style={{ width: `${Math.max(0, Math.min(1, n - k)) * 100}%` }}><Star className="h-[1em] w-[1em] fill-current text-[#f5b942]" /></span></span>
  if (!onPick) return <span className="inline-flex items-center gap-px text-[.9rem]" role="img" aria-label={t('{n} sur 5', { n: String(value ?? 0) })}>{[0, 1, 2, 3, 4].map(k => <span key={k} className="inline-flex">{one(k)}</span>)}</span>
  return (
    <div className="inline-flex text-[1.7rem]" role="slider" tabIndex={0} aria-label={t('Ma note')} aria-valuemin={0} aria-valuemax={5} aria-valuenow={value ?? 0} onPointerLeave={() => setOver(null)}
      onKeyDown={e => { const step = e.key === 'ArrowRight' || e.key === 'ArrowUp' ? .5 : e.key === 'ArrowLeft' || e.key === 'ArrowDown' ? -.5 : 0; if (step) { e.preventDefault(); const x = Math.min(5, Math.max(0, (value ?? 0) + step)); onPick(x || null) } }}>
      {[0, 1, 2, 3, 4].map(k => <span key={k} className="cursor-pointer px-px" onPointerMove={e => setOver(k + half(e))} onClick={e => { const x = k + half(e); onPick(x === value ? null : x) }}>{one(k)}</span>)}
    </div>
  )
}
const half = (e: React.MouseEvent) => { const b = e.currentTarget.getBoundingClientRect(), x = (e.clientX - b.left) / b.width; return (getComputedStyle(e.currentTarget).direction === 'rtl' ? 1 - x : x) < .5 ? .5 : 1 }

const asDate = (d: string | null) => { if (!d) return ''; const x = new Date(d); return `${x.getFullYear()}-${String(x.getMonth() + 1).padStart(2, '0')}-${String(x.getDate()).padStart(2, '0')}` }
/** Noon, so that the day stays the same one in every place of the world. The hour that was known is kept when the day does not change. */
const asTime = (v: string, was: string | null) => (v === asDate(was) ? was : v ? new Date(`${v}T12:00:00`).toISOString() : null)

/** One reading: its days, its stars, a note, and the moments it is made of. */
export function ReadingDialog({ item, r, onClose }: { item: number; r: Reading | null; onClose: () => void }) {
  const qc = useQueryClient()
  const [from, setFrom] = useState(asDate(r?.startedAt ?? null)), [to, setTo] = useState(asDate(r?.endedAt ?? null)), [state, setState] = useState(r?.state ?? 'finished')
  const [rating, setRating] = useState(r?.rating ?? null), [note, setNote] = useState(r?.note ?? ''), [wrong, setWrong] = useState<string | null>(null), [sure, setSure] = useState(false)
  const moments = useQuery({ queryKey: ['item', item, 'sessions', r?.id], queryFn: () => api.get<{ sessions: Sitting[] }>(`api/me/sessions?item=${item}&limit=300`), enabled: !!r && r.sessions > 0 })
  const again = () => { for (const k of ['item', 'me', 'home']) void qc.invalidateQueries({ queryKey: [k] }) }
  const open = state === 'reading' || state === 'paused'
  const save = async () => {
    const a = asTime(from, r?.startedAt ?? null), b = open ? null : asTime(to, r?.endedAt ?? null)
    const body = { itemId: item, state, startedAt: a, noStart: !a, endedAt: b, noEnd: !b, rating: rating ?? 0, note }
    try { await (r ? api.put(`api/me/reads/${r.id}`, body) : api.post('api/me/reads', body)); again(); onClose() } catch (e) { setWrong(e instanceof ApiError ? e.message : t('Erreur')) }
  }
  const drop = async () => { if (!r) return; if (!sure) { setSure(true); return } await api.del(`api/me/reads/${r.id}`).catch(() => {}); again(); onClose() }
  const list = (moments.data?.sessions ?? []).filter(x => x.readId === r?.id)
  return (
    <Modal title={r ? r.title : t('Ajouter une lecture passée')} onClose={onClose} footer={<>
      {r && <button className="btn btn-ghost me-auto" onClick={() => void drop()} onBlur={() => setSure(false)}><Trash2 size={16} />{sure ? t('Effacer pour de bon ?') : t('Effacer cette lecture')}</button>}
      <button className="btn btn-ghost" onClick={onClose}>{t('Annuler')}</button><button className="btn btn-primary" onClick={() => void save()}>{t('Enregistrer')}</button></>}>
      <div className="grid gap-4 sm:grid-cols-3">
        <label><span className="label">{t('État')}</span><select className="input" value={state} onChange={e => setState(e.target.value as Reading['state'])}>{(['reading', 'finished', 'paused', 'dropped'] as const).map(s => <option key={s} value={s}>{t(STATES[s])}</option>)}</select></label>
        <label><span className="label">{t('Commencé le')}</span><input type="date" className="input" value={from} max={asDate(new Date().toISOString())} onChange={e => setFrom(e.target.value)} /></label>
        {!open && <label><span className="label">{state === 'dropped' ? t('Abandonné le') : t('Terminé le')}</span><input type="date" className="input" value={to} max={asDate(new Date().toISOString())} onChange={e => setTo(e.target.value)} /></label>}
      </div>
      <div className="mt-5"><span className="label">{t('Ma note')}</span><Stars value={rating} onPick={setRating} /></div>
      <label className="mt-4 block"><span className="label">{t('Mes mots, pour moi seul')}</span><textarea className="input min-h-24 py-2 leading-relaxed" value={note} maxLength={8000} onChange={e => setNote(e.target.value)} /></label>
      {wrong && <p role="alert" className="mt-3 text-sm font-semibold text-red-400">{wrong}</p>}
      {r && r.sessions > 0 && (
        <div className="mt-6">
          <h3 className="mb-2 text-sm font-semibold">{t('Séances')} <span className="font-normal text-dim">{formatHours(r.seconds)}</span></h3>
          {moments.isLoading ? <Spinner /> : <ul className="max-h-64 divide-y divide-[var(--hair)] overflow-y-auto rounded-xl border border-line">{list.map(x => <SittingLine key={x.id} x={x} onGone={again} />)}</ul>}
        </div>
      )}
    </Modal>
  )
}

function SittingLine({ x, onGone }: { x: Sitting; onGone: () => void }) {
  const at = new Date(x.startedAt)
  return (
    <li className="group flex items-center gap-3 px-3.5 py-2 text-sm">
      <Clock size={14} className="shrink-0 text-dim" />
      <span className="tabular-nums">{day(x.startedAt)}, {at.toLocaleTimeString(locale(), { hour: '2-digit', minute: '2-digit' })}</span>
      <span className="hidden truncate text-dim sm:inline">{t(VIAS[x.via] ?? x.via)}</span>
      <span className="ms-auto tabular-nums text-dim">{Math.round(x.from * 100)} → {Math.round(x.to * 100)} %</span>
      <span className="w-16 text-end font-semibold tabular-nums">{formatHours(Math.max(60, x.seconds))}</span>
      <button className="btn btn-icon h-7 w-7 opacity-0 focus-visible:opacity-100 group-hover:opacity-100 [@media(hover:none)]:opacity-100" title={t('Enlever')} aria-label={t('Enlever')} onClick={() => void api.del(`api/me/sessions/${x.id}`).then(onGone).catch(() => {})}><Trash2 size={14} /></button>
    </li>
  )
}
