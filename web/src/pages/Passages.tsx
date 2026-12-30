import { useInfiniteQuery, useQueryClient } from '@tanstack/react-query'
import { Link, useNavigate } from '@tanstack/react-router'
import { ArrowDownWideNarrow, Bookmark, BookOpen, Check, Copy, FileDown, FileUp, Headphones, MessageSquareText, RotateCcw, Search, Trash2, X } from 'lucide-react'
import { useDeferredValue, useEffect, useRef, useState } from 'react'
import { api, ApiError, formatDuration, type ItemFormat } from '../api'
import { Img } from '../components/Img'
import { Owl } from '../components/Logo'
import { Confirm, Modal, Spinner } from '../components/Modal'
import { day } from '../components/ReadState'
import { ExtPassageActions } from '../components/ExtSlots'
import { t, tn } from '../i18n'
import { playItem } from '../player/Player'
import { usePlayer } from '../player/Player'
import { COLOR_NAMES, COLORS, INKS, isBookmark, STYLE_NAMES, STYLES, type Color, type Passage, type Style } from '../reader/passages'

interface Entry { mark: Passage; cover: string | null; here: boolean; format: ItemFormat | null }
interface Page { total: number; trash: number; colors: Record<string, number>; vias: Record<string, number>; books: { itemId: number; name: string | null; count: number; cover: string | null }[]; marks: Entry[] }
const VIA: Record<string, string> = { web: 'Ici', koreader: 'KOReader', kobo: 'Kobo', file: 'Importé', android: 'Téléphone' }
const STEP = 60

/** Everything this person marked, in all their books: to find it again, to change several at once, to take it elsewhere. */
export function Passages({ item }: { item?: number }) {
  const qc = useQueryClient(), go = useNavigate()
  const [text, setText] = useState(''), q = useDeferredValue(text.trim()), [color, setColor] = useState(''), [via, setVia] = useState(''), [notes, setNotes] = useState(false), [order, setOrder] = useState('newest'), [trash, setTrash] = useState(false)
  const [picked, setPicked] = useState<Set<number>>(new Set()), [io, setIo] = useState<'out' | 'in' | null>(null), [erase, setErase] = useState(false)
  const args = new URLSearchParams({ order, limit: String(STEP), ...(q ? { q } : {}), ...(color ? { color } : {}), ...(via ? { via } : {}), ...(notes ? { notes: 'true' } : {}), ...(item ? { item: String(item) } : {}), ...(trash ? { trash: 'true' } : {}) }).toString()
  const all = useInfiniteQuery({ queryKey: ['marks', 'all', args], initialPageParam: 0, queryFn: ({ pageParam }) => api.get<Page>(`api/me/marks?${args}&offset=${pageParam}`), getNextPageParam: (last, pages) => (pages.length * STEP < last.total ? pages.length * STEP : undefined), placeholderData: p => p })
  const { hasNextPage, isFetchingNextPage, fetchNextPage } = all, end = useRef<HTMLDivElement>(null)
  useEffect(() => { if (!end.current || !hasNextPage || isFetchingNextPage) return; const o = new IntersectionObserver(x => { if (x.some(e => e.isIntersecting)) void fetchNextPage() }, { rootMargin: '900px' }); o.observe(end.current); return () => o.disconnect() }, [hasNextPage, isFetchingNextPage, fetchNextPage])
  useEffect(() => setPicked(new Set()), [args])
  const head = all.data?.pages[0], list = all.data?.pages.flatMap(p => p.marks) ?? []
  const many = async (what: string, more: object = {}) => { await api.post('api/me/marks/many', { ids: [...picked], do: what, ...more }); setPicked(new Set()); await qc.invalidateQueries({ queryKey: ['marks'] }) }
  const turn = (id: number) => setPicked(s => { const n = new Set(s); if (n.has(id)) n.delete(id); else n.add(id); return n })
  if (!head) return <Spinner />
  const nothing = head.total === 0 && !q && !color && !via && !notes && !item && !trash
  const book = item ? head.books.find(b => b.itemId === item) : null
  const chip = (on: boolean, name: string, click: () => void, n?: number) => <button className={`chip fopt ${on ? 'chip-accent' : ''}`} aria-pressed={on} onClick={click}>{name}{n != null && <small>{n}</small>}</button>
  return (
    <div>
      <div className="mb-5 flex flex-wrap items-center gap-2">
        <div className="find min-w-0 flex-[1_1_15rem] sm:max-w-xs"><Search size={16} /><input className="input" value={text} onChange={e => setText(e.target.value)} placeholder={t('Chercher dans mes passages…')} aria-label={t('Chercher dans mes passages…')} /></div>
        {head.books.length > 1 && <select className="input h-[2.35rem] w-auto max-w-[15rem] rounded-full text-[.9rem]" value={item ?? ''} aria-label={t('Livre')} onChange={e => void go({ to: '/history', search: { tab: 'passages', ...(e.target.value ? { item: Number(e.target.value) } : {}) } as never, replace: true })}>
          <option value="">{t('Tous les livres')}</option>{head.books.map(b => <option key={b.itemId} value={b.itemId}>{b.name} ({b.count})</option>)}</select>}
        <label className="relative inline-flex items-center"><ArrowDownWideNarrow size={16} className="pointer-events-none absolute start-3 text-dim" /><select className="input h-[2.35rem] w-auto rounded-full ps-9 text-[.9rem]" value={order} onChange={e => setOrder(e.target.value)} aria-label={t('Ordre')}><option value="newest">{t('Les derniers d\'abord')}</option><option value="oldest">{t('Les premiers d\'abord')}</option><option value="book">{t('Par livre')}</option></select></label>
        <span className="flex-1" />
        <button className="btn btn-ghost h-[2.35rem]" title={t('Exporter')} aria-label={t('Exporter')} onClick={() => setIo('out')} disabled={nothing}><FileDown size={16} /><span className="max-sm:hidden">{t('Exporter')}</span></button>
        <button className="btn btn-ghost h-[2.35rem]" title={t('Importer')} aria-label={t('Importer')} onClick={() => setIo('in')}><FileUp size={16} /><span className="max-sm:hidden">{t('Importer')}</span></button>
      </div>
      {!nothing && <div className="mb-6 flex flex-wrap items-center gap-2">
        {COLORS.filter(c => head.colors[c]).map(c => <button key={c} className={`chip fopt ${color === c ? 'chip-accent' : ''}`} aria-pressed={color === c} onClick={() => setColor(color === c ? '' : c)}><i className="mark-dot" style={{ background: INKS[c] }} />{t(COLOR_NAMES[c])}<small>{head.colors[c]}</small></button>)}
        {chip(notes, t('Avec une note'), () => setNotes(v => !v))}
        {Object.keys(head.vias).length > 1 && Object.entries(head.vias).map(([v, n]) => chip(via === v, t(VIA[v] ?? v), () => setVia(via === v ? '' : v), n))}
        {(head.trash > 0 || trash) && chip(trash, t('Corbeille'), () => setTrash(v => !v), head.trash)}
      </div>}
      {picked.size > 0 && (
        <div className="many-bar glass"><button className="btn btn-icon h-9 w-9" onClick={() => setPicked(new Set())} aria-label={t('Annuler')}><X size={17} /></button><b className="me-1 text-sm">{tn('{n} choisi', '{n} choisis', picked.size)}</b>
          <button className="btn btn-ghost h-9 text-sm" onClick={() => setPicked(new Set(list.map(x => x.mark.id)))}>{t('Tout choisir')}</button>
          {trash ? <><button className="btn btn-ghost h-9 text-sm" onClick={() => void many('restore')}><RotateCcw size={15} />{t('Remettre')}</button><button className="btn btn-danger h-9 text-sm" onClick={() => setErase(true)}><Trash2 size={15} />{t('Effacer pour de bon')}</button></>
            : <><span className="flex items-center gap-1.5 px-1">{COLORS.map(c => <button key={c} className="mark-ink mark-small" style={{ '--ink': INKS[c] } as React.CSSProperties} title={t(COLOR_NAMES[c])} aria-label={t(COLOR_NAMES[c])} onClick={() => void many('color', { color: c })} />)}</span>
              <span className="flex items-center">{STYLES.map(s => <button key={s} className={`mark-style mark-${s}`} title={t(STYLE_NAMES[s])} aria-label={t(STYLE_NAMES[s])} onClick={() => void many('style', { style: s })}><span>A</span></button>)}</span>
              <button className="btn btn-ghost h-9 text-sm" onClick={() => void many('delete')}><Trash2 size={15} />{t('Supprimer')}</button></>}</div>
      )}
      {list.length === 0 ? <div className="py-14 text-center text-dim"><Owl pose="searching" size={200} className="mb-3" /><p className="mx-auto max-w-md leading-relaxed">{nothing ? t('Rien pour l\'instant. Dans un livre, choisissez des mots : ils se surlignent, avec une note si vous voulez. Tout se retrouve ici.') : t('Rien trouvé.')}</p></div>
        : <div className="cards-passages">{list.map(x => <PassageCard key={x.mark.id} x={x} on={picked.has(x.mark.id)} some={picked.size > 0} onTurn={() => turn(x.mark.id)} named={!item} />)}</div>}
      <div ref={end} />{isFetchingNextPage && <Spinner />}
      {io === 'out' && <ExportDialog item={item} name={book?.name ?? null} onClose={() => setIo(null)} />}
      {io === 'in' && <ImportDialog onClose={() => setIo(null)} onDone={() => void qc.invalidateQueries({ queryKey: ['marks'] })} />}
      {erase && <Confirm title={t('Effacer pour de bon ?')} text={tn('{n} passage disparaît, sans retour possible.', '{n} passages disparaissent, sans retour possible.', picked.size)} yes={t('Effacer')} onClose={() => setErase(false)} onYes={() => { setErase(false); void many('erase') }} />}
    </div>
  )
}

/** Where a passage leads: the page of the book that holds it, or the moment of an audiobook. */
export function useOpenPassage() {
  const go = useNavigate(), player = usePlayer()
  return (m: Passage) => { if (m.position != null) void playItem(player, m.itemId, m.position); else void go({ to: '/read/$id', params: { id: String(m.itemId) }, search: (m.cfi ? { cfi: m.cfi } : m.pointer ? { pointer: m.pointer } : m.page != null ? { page: m.page + 1 } : {}) as never }) }
}

export function PassageCard({ x, on, some, onTurn, named }: { x: Entry; on?: boolean; some?: boolean; onTurn?: () => void; named?: boolean }) {
  const m = x.mark, qc = useQueryClient(), open = useOpenPassage(), [edit, setEdit] = useState<string | null>(null), [copied, setCopied] = useState(false)
  const keep = async () => { await api.put(`api/me/marks/${m.id}`, { note: edit }); setEdit(null); void qc.invalidateQueries({ queryKey: ['marks'] }) }
  return (
    <article className="card-passage surface" data-on={on || undefined} style={{ '--ink': isBookmark(m) ? 'var(--accent)' : INKS[m.color as Color] } as React.CSSProperties}>
      {onTurn && <button className="card-check" data-some={some || undefined} role="checkbox" aria-checked={!!on} aria-label={t('Choisir')} onClick={onTurn}>{on && <Check size={14} />}</button>}
      {named && <Link to="/item/$id" params={{ id: String(m.itemId) }} disabled={!x.here} className="card-passage-book">{x.cover && <span><Img k={x.cover} width={100} className="h-full w-full" /></span>}<b>{m.book}</b></Link>}
      {m.text ? <blockquote data-style={m.style as Style}><span>{m.text}</span></blockquote> : !m.note && <p className="flex items-center gap-2 text-dim"><Bookmark size={15} className="fill-current text-accent" />{t('Signet')}</p>}
      {edit != null ? <form className="mt-2" onSubmit={e => { e.preventDefault(); void keep() }}><textarea className="input" rows={3} autoFocus value={edit} onChange={e => setEdit(e.target.value)} aria-label={t('Votre note, pour vous seul')} /><span className="mt-2 flex gap-2"><button className="btn btn-primary h-8 text-sm">{t('Garder')}</button><button type="button" className="btn btn-ghost h-8 text-sm" onClick={() => setEdit(null)}>{t('Annuler')}</button></span></form>
        : m.note && <p className="card-passage-note"><MessageSquareText size={14} />{m.note}</p>}
      <footer><span className="truncate">{[m.chapter, m.page != null ? t('page {n}', { n: m.page + 1 }) : m.position != null ? formatDuration(m.position) : null, day(m.createdAt)].filter(Boolean).join(', ')}</span>
        <span className="card-passage-tools">
          {m.text && <button onClick={() => void navigator.clipboard?.writeText(`${m.text}\n\n${m.book}`).then(() => { setCopied(true); window.setTimeout(() => setCopied(false), 1200) })} title={t('Copier')} aria-label={t('Copier')}>{copied ? <Check size={15} /> : <Copy size={15} />}</button>}
          <button onClick={() => setEdit(m.note ?? '')} title={t('Écrire une note')} aria-label={t('Écrire une note')}><MessageSquareText size={15} /></button>
          <ExtPassageActions passage={m} />
          {x.here && <button onClick={() => open(m)} title={t('Ouvrir le livre à cet endroit')} aria-label={t('Ouvrir le livre à cet endroit')}>{m.position != null ? <Headphones size={15} /> : <BookOpen size={15} />}</button>}
        </span></footer>
    </article>
  )
}

function ExportDialog({ item, name, onClose }: { item?: number; name: string | null; onClose: () => void }) {
  const kinds: [string, string, string][] = [['md', 'Markdown', t('Pour les lire, ou pour Obsidian et les autres carnets')], ['csv', 'CSV', t('Pour un tableur, ou Readwise')], ['json', 'JSON', t('Pour les reprendre ici, ou les garder en sûreté')]]
  return <Modal title={item && name ? t('Exporter les passages de « {name} »', { name }) : t('Exporter tous mes passages')} onClose={onClose}><div className="space-y-2">{kinds.map(([k, n, what]) => <a key={k} className="door surface" href={`api/me/marks/export?format=${k}${item ? `&item=${item}` : ''}`} download onClick={onClose}><FileDown size={20} className="text-accent" /><span className="min-w-0"><b>{n}</b><small className="!whitespace-normal">{what}</small></span></a>)}</div></Modal>
}

// ------------------------------------------------------------------ what comes from elsewhere

interface Line { title?: string; author?: string; text?: string; note?: string; chapter?: string; color?: string; style?: string; percent?: number; page?: number; createdAt?: string }
/** A table as programs write them: quotes around what holds a comma or a new line. */
function table(s: string): Record<string, string>[] {
  const sep = (s.split('\n')[0].match(/;/g)?.length ?? 0) > (s.split('\n')[0].match(/,/g)?.length ?? 0) ? ';' : ',', rows: string[][] = [[]]; let cell = '', inside = false
  for (let i = 0; i < s.length; i++) { const c = s[i]; if (inside) { if (c === '"') { if (s[i + 1] === '"') { cell += '"'; i++ } else inside = false } else cell += c } else if (c === '"') inside = true; else if (c === sep) { rows.at(-1)!.push(cell); cell = '' } else if (c === '\n') { rows.at(-1)!.push(cell.replace(/\r$/, '')); cell = ''; rows.push([]) } else cell += c }
  rows.at(-1)!.push(cell)
  const [names, ...rest] = rows; return rest.filter(r => r.some(x => x.trim())).map(r => Object.fromEntries(names.map((n, i) => [n.trim().toLowerCase(), r[i] ?? ''])))
}
const COLOR_OF: Record<string, Color> = { yellow: 'yellow', orange: 'yellow', green: 'green', blue: 'blue', pink: 'pink', red: 'pink', purple: 'violet', violet: 'violet', gray: 'yellow' }
/** "My Clippings.txt" of a Kindle, in any language: a title, a line about the place, an empty line, the words, and ten "=". */
function clippings(s: string): Line[] {
  return s.replace(/^\ufeff/, '').split(/^=+\s*$/m).map(b => b.trim().split(/\r?\n/)).filter(b => b.length >= 2).flatMap(([head, where, ...rest]): Line[] => {
    const text = rest.join('\n').trim(), by = /^(.*?)\s*\(([^()]*(?:\([^()]*\)[^()]*)*)\)\s*$/.exec(head.replace(/^\ufeff/, ''))
    if (!text) return []
    const note = /note|nota|notiz|замет|メモ|ملاحظة/i.test(where) && !/surlign|highlight|subrayad|evidenz|markier|destaque|выдел|ハイライト/i.test(where)
    const when = Date.parse(where.split(/added on|\|/i).at(-1) ?? '')
    return [{ title: (by?.[1] ?? head).trim(), author: by?.[2], ...(note ? { note: text } : { text }), page: Number(/page\s+(\d+)|página\s+(\d+)|pagina\s+(\d+)|seite\s+(\d+)/i.exec(where)?.slice(1).find(Boolean)) || undefined, createdAt: Number.isFinite(when) ? new Date(when).toISOString() : undefined }]
  })
}
export function linesOf(name: string, s: string): Line[] {
  if (/\.json$/i.test(name) || /^\s*[[{]/.test(s)) {
    const x = JSON.parse(s) as unknown, list = Array.isArray(x) ? x : (x as { highlights?: unknown[]; results?: unknown[] }).highlights ?? (x as { results?: unknown[] }).results ?? []
    return (list as Record<string, unknown>[]).map(r => { const g = (...k: string[]) => { for (const n of k) if (typeof r[n] === 'string' && r[n]) return r[n] as string }; const n = (k: string) => (typeof r[k] === 'number' ? r[k] as number : undefined); return { title: g('title', 'book', 'bookTitle'), author: g('author'), text: g('text', 'highlight', 'quote'), note: g('note', 'annotation'), chapter: g('chapter'), color: COLOR_OF[(g('color') ?? '').toLowerCase()], style: g('style'), percent: n('percent'), page: n('page'), createdAt: g('createdAt', 'created_at', 'highlighted_at', 'datetime') } })
  }
  if (/^={8,}\s*$/m.test(s)) return clippings(s)
  return table(s.replace(/^\ufeff/, '')).map(r => { const g = (...k: string[]) => k.map(n => r[n]).find(v => v?.trim()); const at = Date.parse(g('createdat', 'highlighted at', 'created at', 'date') ?? ''); return { title: g('title', 'book title', 'book', 'titre'), author: g('author', 'book author', 'auteur'), text: g('text', 'highlight', 'quote'), note: g('note', 'notes'), chapter: g('chapter'), color: COLOR_OF[(g('color') ?? '').toLowerCase()], style: g('style'), percent: Number(g('percent')) || undefined, page: Number(g('page')) || undefined, createdAt: Number.isFinite(at) ? new Date(at).toISOString() : undefined } })
}

function ImportDialog({ onClose, onDone }: { onClose: () => void; onDone: () => void }) {
  const file = useRef<HTMLInputElement>(null), [busy, setBusy] = useState(false), [said, setSaid] = useState<string | null>(null), [done, setDone] = useState<{ added: number; known: number; lost: { title: string; count: number }[] } | null>(null)
  const take = async (f: File | undefined) => {
    if (!f) return
    setBusy(true); setSaid(null); setDone(null)
    try {
      const lines = linesOf(f.name, await f.text()).filter(l => l.text || l.note); if (lines.length === 0) { setSaid(t('Aucun passage dans ce fichier.')); return }
      const sum = { added: 0, known: 0, lost: [] as { title: string; count: number }[] }
      for (let i = 0; i < lines.length; i += 2000) { const r = await api.post<typeof sum>('api/me/marks/import', lines.slice(i, i + 2000)); sum.added += r.added; sum.known += r.known; sum.lost.push(...r.lost) }
      setDone(sum); if (sum.added) onDone()
    } catch (e) { setSaid(e instanceof ApiError ? e.message : t('Ce fichier ne se lit pas.')) } finally { setBusy(false); if (file.current) file.current.value = '' }
  }
  return (
    <Modal title={t('Importer des passages')} onClose={onClose}>
      <p className="mb-4 leading-relaxed text-dim">{t('Un fichier d\'Athenaeum (JSON ou CSV), de Readwise (CSV), ou « My Clippings.txt » d\'une liseuse Kindle. Chaque passage va au livre qui a le même titre ici ; rien n\'est ajouté deux fois.')}</p>
      <input ref={file} type="file" accept=".json,.csv,.txt,application/json,text/csv,text/plain" className="hidden" onChange={e => void take(e.target.files?.[0])} />
      <button className="btn btn-primary" disabled={busy} onClick={() => file.current?.click()}><FileUp size={17} />{busy ? t('Lecture…') : t('Choisir un fichier')}</button>
      {said && <p className="mt-4 text-sm text-amber-300" role="alert">{said}</p>}
      {done && <div className="mt-5 text-sm" role="status"><p className="font-semibold">{tn('{n} passage ajouté.', '{n} passages ajoutés.', done.added)}{done.known > 0 && <span className="font-normal text-dim"> {tn('{n} était déjà là.', '{n} étaient déjà là.', done.known)}</span>}</p>
        {done.lost.length > 0 && <><p className="mb-1 mt-3 text-dim">{t('Ces livres ne sont pas ici :')}</p><ul className="max-h-44 list-disc overflow-y-auto ps-5 text-dim">{done.lost.slice(0, 60).map((l, i) => <li key={i}>{l.title} ({l.count})</li>)}</ul></>}</div>}
    </Modal>
  )
}

/** On the page of a book: the last passages, and the way to all of them. */
export function BookPassages({ id }: { id: number }) {
  const { data } = useInfiniteQuery({ queryKey: ['marks', 'all', `item${id}`], initialPageParam: 0, queryFn: () => api.get<Page>(`api/me/marks?item=${id}&limit=3`), getNextPageParam: () => undefined }), head = data?.pages[0]
  if (!head?.total) return null
  return (
    <section className="mt-10">
      <h2 className="sect-title mb-4">{t('Mes passages')}<small>{head.total}</small>{head.total > 3 && <Link to="/history" search={{ tab: 'passages', item: id } as never} className="ms-4 text-[.95rem] font-semibold text-accent hover:underline">{t('Voir les {n}', { n: head.total })}</Link>}</h2>
      <div className="cards-passages">{head.marks.map(x => <PassageCard key={x.mark.id} x={x} />)}</div>
    </section>
  )
}
