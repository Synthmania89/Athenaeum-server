import { Camera, Bookmark, BookmarkPlus, Check, Clock3, List, LoaderCircle, MessageSquareText, Search, Trash2, X, type LucideIcon } from 'lucide-react'
import { lazy, Suspense, useEffect, useMemo, useRef, useState, type ReactNode } from 'react'
import type { PaperPlace } from './Paper'
import { isRtl, t, tn } from '../i18n'
import { COLORS, INKS, isBookmark, type Color, type Passage } from './passages'

const Paper = lazy(() => import('./Paper'))

export interface Tab<K extends string> { id: K; name: string; icon: LucideIcon; count?: number; body: ReactNode }

/** What a reader keeps at hand, in tabs: beside the page on a computer, coming up from the bottom on a phone, where a finger sends it back down. */
export function ReaderPanel<K extends string>({ tabs, tab, onTab, onClose, title }: { tabs: Tab<K>[]; tab: K; onTab: (k: K) => void; onClose: () => void; title?: string }) {
  const box = useRef<HTMLDivElement>(null), drag = useRef<{ y: number; at: number } | null>(null)
  const move = (e: React.PointerEvent) => { const d = drag.current, b = box.current; if (d && b) b.style.translate = `0 ${Math.max(0, e.clientY - d.y)}px` }
  const drop = (e: React.PointerEvent) => { const d = drag.current, b = box.current; drag.current = null; if (!d || !b) return; const by = e.clientY - d.y; if (by > 90 || by > 30 && performance.now() - d.at < 220) onClose(); else b.style.translate = '' }
  const now = tabs.find(x => x.id === tab) ?? tabs[0]
  return (
    <>
      <div className="read-shade" onClick={onClose} />
      <div ref={box} dir={isRtl() ? 'rtl' : 'ltr'} role="dialog" aria-label={title ?? t(now.name)} className="read-panel glass text-fg" onKeyDown={e => { if (e.key === 'Escape') { e.stopPropagation(); onClose() } }}>
        <div className="read-grip" onPointerDown={e => { drag.current = { y: e.clientY, at: performance.now() }; e.currentTarget.setPointerCapture(e.pointerId) }} onPointerMove={move} onPointerUp={drop} onPointerCancel={drop}><i /></div>
        <div className="read-tabs" role="tablist">
          {tabs.length > 1 ? tabs.map(x => <button key={x.id} role="tab" aria-selected={x.id === now.id} onClick={() => onTab(x.id)}><x.icon size={17} /><span>{t(x.name)}</span>{!!x.count && <small>{x.count}</small>}</button>) : <b className="px-2 text-sm">{title ?? t(now.name)}</b>}
          <button className="read-close" onClick={onClose} title={t('Fermer')} aria-label={t('Fermer')}><X size={18} /></button>
        </div>
        <div className="read-body">{now.body}</div>
      </div>
    </>
  )
}

// ------------------------------------------------------------------ chapters

export interface Chapter { key: string; title: string; depth: number; /** Where it begins and ends, from 0 to 1; null while it is not known. */ from: number | null; to: number | null; /** What stands at the end of the line. */ note?: string }
export const minutes = (s: number) => (s < 60 ? t('moins d’une minute') : s < 3600 ? t('{n} min', { n: Math.round(s / 60) }) : `${Math.floor(s / 3600)} h ${String(Math.round(s % 3600 / 60)).padStart(2, '0')}`)

/** The chapters: a tick on those behind, how far in the one that is open, and how long each takes. */
export function Chapters({ all, at, current, seconds, onPick, none, still }: { all: Chapter[]; at: number; current: string | null; /** For the whole book, at the pace of whoever reads. */ seconds: number | null; onPick: (c: Chapter) => void; none: string; /** On a page: it does not move to the chapter that is open. */ still?: boolean }) {
  const [q, setQ] = useState(''), here = useRef<HTMLButtonElement>(null)
  useEffect(() => { if (still) return; const li = here.current, box = li?.closest<HTMLElement>('.read-body, .play-side-body'); if (li && box) box.scrollTop += li.getBoundingClientRect().top - box.getBoundingClientRect().top - box.clientHeight / 3 }, []) // eslint-disable-line react-hooks/exhaustive-deps
  const low = q.trim().toLowerCase(), shown = low ? all.filter(c => c.title.toLowerCase().includes(low)) : all
  if (all.length === 0) return <p className="px-3 py-4 text-dim">{none}</p>
  return (
    <>
      {all.length > 14 && <div className="find mb-2"><Search size={15} /><input className="input" value={q} onChange={e => setQ(e.target.value)} placeholder={t('Chercher un chapitre…')} aria-label={t('Chercher un chapitre…')} /></div>}
      <ol className="chaps">
        {shown.map(c => {
          const on = c.key === current, long = c.from != null && c.to != null ? c.to - c.from : null, done = !on && c.to != null && at >= c.to - .0005, part = on && long && c.from != null ? Math.min(1, Math.max(0, (at - c.from) / long)) : 0
          return (
            <li key={c.key}><button ref={on ? here : undefined} aria-current={on || undefined} data-done={done || undefined} style={{ paddingInlineStart: `${.75 + c.depth * .9}rem`, '--p': part } as React.CSSProperties} onClick={() => onPick(c)}>
              <span className="chap-name">{c.title}</span>
              {done && <Check size={15} className="shrink-0 text-accent" />}
              <small>{c.note ?? (seconds && long ? minutes(seconds * long) : c.from != null ? `${Math.round(c.from * 100)} %` : '')}</small>
            </button></li>
          )
        })}
      </ol>
    </>
  )
}

// ------------------------------------------------------------------ passages

export function PassageList({ all, onPick, onDelete, onAdd, added, onNote, empty }: { all: Passage[]; onPick: (p: Passage) => void; onDelete: (p: Passage) => void; /** A bookmark where the reader is. */ onAdd?: () => void; added?: boolean; /** Writes a note: on a passage, or where the reader is when there is none. */ onNote?: (p: Passage | null, note: string) => void; empty: string }) {
  const [only, setOnly] = useState<Color | 'marks' | null>(null), [edit, setEdit] = useState<number | 'new' | null>(null)
  const colors = COLORS.filter(c => all.some(p => !isBookmark(p) && p.color === c)), books = all.filter(isBookmark).length
  const shown = all.filter(p => (only == null ? true : only === 'marks' ? isBookmark(p) : !isBookmark(p) && p.color === only))
  return (
    <>
      <div className="mb-2 flex flex-wrap items-center gap-2 px-1">
        {onAdd && <button className={`btn h-9 text-sm ${added ? 'btn-ghost' : 'btn-primary'}`} onClick={onAdd}>{added ? <Bookmark size={16} className="fill-current" /> : <BookmarkPlus size={16} />}{added ? t('Enlever le signet') : t('Signet ici')}</button>}
        {onNote && <button className="btn btn-ghost h-9 text-sm" aria-pressed={edit === 'new'} onClick={() => setEdit(edit === 'new' ? null : 'new')}><MessageSquareText size={16} />{t('Note ici')}</button>}
        {colors.length + (books ? 1 : 0) > 1 && <span className="ms-auto flex items-center gap-1.5">
          {books > 0 && <button className="mark-only" aria-pressed={only === 'marks'} title={t('Signets')} aria-label={t('Signets')} onClick={() => setOnly(only === 'marks' ? null : 'marks')}><Bookmark size={14} /></button>}
          {colors.map(c => <button key={c} className="mark-ink mark-small" aria-pressed={only === c} style={{ '--ink': INKS[c] } as React.CSSProperties} aria-label={c} onClick={() => setOnly(only === c ? null : c)} />)}
        </span>}
      </div>
      {edit === 'new' && <NoteForm start="" onKeep={x => { onNote?.(null, x); setEdit(null) }} />}
      {all.length === 0 && <p className="px-3 py-3 leading-relaxed text-dim">{empty}</p>}
      <ul className="passages">
        {shown.map(p => (
          <li key={p.id} style={{ '--ink': isBookmark(p) ? 'var(--accent)' : INKS[p.color] } as React.CSSProperties}>
            <button className="passage" onClick={() => onPick(p)}>
              <span className="passage-where">{isBookmark(p) && <Bookmark size={13} className="fill-current text-accent" />}{p.chapter ?? (p.page != null ? t('Page {n}', { n: p.page + 1 }) : t('Signet'))}<small>{p.page != null && p.chapter ? t('Page {n}', { n: p.page + 1 }) : `${Math.round(p.percent * 100)} %`}</small></span>
              {p.text && <span className="passage-text">{p.text}</span>}
              {p.note && <span className="passage-note"><MessageSquareText size={13} />{p.note}</span>}
            </button>
            {edit === p.id && <div className="basis-full"><NoteForm start={p.note ?? ''} onKeep={x => { onNote?.(p, x); setEdit(null) }} /></div>}
            {onNote && <button className="passage-x" onClick={() => setEdit(edit === p.id ? null : p.id)} title={t('Écrire une note')} aria-label={t('Écrire une note')}><MessageSquareText size={15} /></button>}
            <button className="passage-x" onClick={() => onDelete(p)} title={t('Supprimer')} aria-label={t('Supprimer')}><Trash2 size={15} /></button>
          </li>
        ))}
      </ul>
    </>
  )
}

function NoteForm({ start, onKeep }: { start: string; onKeep: (note: string) => void }) {
  const [note, setNote] = useState(start)
  return (
    <form className="mark-note !w-auto" onSubmit={e => { e.preventDefault(); onKeep(note.trim()) }}>
      <textarea className="input" rows={3} autoFocus value={note} maxLength={10000} placeholder={t('Votre note, pour vous seul')} aria-label={t('Votre note, pour vous seul')} onChange={e => setNote(e.target.value)} onKeyDown={e => { if (e.key === 'Enter' && (e.ctrlKey || e.metaKey)) onKeep(note.trim()) }} />
      <button className="btn btn-primary h-9 self-end text-sm" disabled={note.trim() === start}>{t('Garder')}</button>
    </form>
  )
}

// ------------------------------------------------------------------ search

export interface Hit { key: string; before: string; match: string; after: string; where: string; go: () => void }
/** `run` looks through the book and says what it finds as it goes; it stops when `stop` says so. */
export type Finder = (words: string, found: (some: Hit[], done: number) => void, stop: () => boolean) => Promise<void>

export function FindTab({ run, start, onStart, onPick, onClear, paper }: { run: Finder; start: string; onStart: (q: string) => void; onPick: () => void; onClear: () => void; /** The same book of paper, open on the table. */ paper?: { item: number; language: string | null; go: (p: PaperPlace) => void } }) {
  const [photo, setPhoto] = useState(false)
  const [q, setQ] = useState(start), [hits, setHits] = useState<Hit[]>([]), [done, setDone] = useState(1), [at, setAt] = useState(-1), [asked, setAsked] = useState('')
  const turn = useRef(0), field = useRef<HTMLInputElement>(null)
  const go = useMemo(() => (words: string) => {
    const mine = ++turn.current; setHits([]); setAt(-1); setAsked(words); onStart(words)
    if (words.trim().length < 2) { setDone(1); onClear(); return }
    setDone(0)
    void run(words.trim(), (some, part) => { if (mine === turn.current) { setHits(h => (h.length >= 500 ? h : [...h, ...some].slice(0, 500))); setDone(part) } }, () => mine !== turn.current).finally(() => { if (mine === turn.current) setDone(1) })
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [run])
  useEffect(() => { if (start) go(start); else field.current?.focus(); return () => { turn.current++ } }, []) // eslint-disable-line react-hooks/exhaustive-deps
  const groups = useMemo(() => { const out: { where: string; hits: { h: Hit; n: number }[] }[] = []; hits.forEach((h, n) => { const l = out[out.length - 1]; if (l?.where === h.where) l.hits.push({ h, n }); else out.push({ where: h.where, hits: [{ h, n }] }) }); return out }, [hits])
  return (
    <>
      <form className="find mb-2" onSubmit={e => { e.preventDefault(); go(q) }}><Search size={16} /><input ref={field} className="input" enterKeyHint="search" value={q} onChange={e => setQ(e.target.value)} placeholder={t('Un mot, un nom, une phrase…')} aria-label={t('Chercher dans le livre')} />
        {q && <button type="button" className="find-x" onClick={() => { setQ(''); go('') }} aria-label={t('Effacer')}><X size={15} /></button>}</form>
      {paper && !asked && <button type="button" className="find-paper" onClick={() => setPhoto(true)}><Camera size={17} /><span>{t('Je le lis aussi sur papier')}<small>{t('Une photo de la page, et le livre s\'ouvre au même endroit.')}</small></span></button>}
      {photo && paper && <Suspense fallback={null}><Paper item={paper.item} language={paper.language} onGo={p => { paper.go(p); onPick() }} onClose={() => setPhoto(false)} /></Suspense>}
      {asked.trim().length >= 2 && <p className="flex items-center gap-2 px-2 pb-1 text-xs text-dim" role="status">{done < 1 && <LoaderCircle size={13} className="animate-spin" />}{done >= 1 && hits.length === 0 ? t('Rien trouvé.') : hits.length >= 500 ? t('Les 500 premiers endroits') : tn('{n} endroit', '{n} endroits', hits.length)}</p>}
      {groups.map((g, n) => (
        <section key={n}>{g.where && <h4 className="find-where">{g.where}</h4>}
          {g.hits.map(({ h, n }) => <button key={h.key} className="find-hit" aria-current={at === n || undefined} onClick={() => { setAt(n); h.go(); onPick() }}>{h.before}<mark>{h.match}</mark>{h.after}</button>)}</section>
      ))}
    </>
  )
}

export const TAB_ICONS = { list: List, marks: Bookmark, find: Search, time: Clock3 }
