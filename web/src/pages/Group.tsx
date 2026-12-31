import { useQuery, useQueryClient } from '@tanstack/react-query'
import { useNavigate, useParams } from '@tanstack/react-router'
import { BookOpen, Headphones, ImageUp, MoreVertical, Pencil, SlidersHorizontal, Trash2 } from 'lucide-react'
import { useEffect, useState, type ReactNode } from 'react'
import { api, ApiError, formatHours, isSquare, type GroupPage as Data, type ShelfBlock, type ShelfCard } from '../api'
import { useMe } from '../auth'
import { Atmosphere } from '../components/Atmosphere'
import { Deck } from '../components/Deck'
import { Owl } from '../components/Logo'
import { Modal, Spinner, Toast } from '../components/Modal'
import { scopesOf } from '../components/target'
import { Path } from '../components/Path'
import { PeopleRow, type Maker } from '../components/People'
import { Cases, countBooks, ShelfParts, years } from '../components/Shelf'
import { MakerDialog, PersonOut } from '../components/later'
import { Lead } from '../components/Summary'
import { ExtSections } from '../components/ExtSlots'
import { ext, useExt } from '../ext'
import { useInLibrary } from '../here'
import { locale, t, tn } from '../i18n'
import { playItem, useNow } from '../player/Player'

/** A collection: its series and its books. The folder of an author leads to the page of that author. */
export function GroupPage() {
  const { id } = useParams({ strict: false }) as { id: string }
  const me = useMe()
  const navigate = useNavigate()
  const player = useNow()
  const { data: g, error } = useQuery({ queryKey: ['group', Number(id)], queryFn: () => api.get<Data>(`api/groups/${id}`), retry: false })
  const [seen, setSeen] = useState<string | null>(null)
  const [out, setOut] = useState<Maker | null>(null)
  const qc = useQueryClient()
  useInLibrary(g?.libraryId)
  const who = g?.personId ?? null
  // A plugin may have a richer page for the same collection: there is one page, and it is that one.
  useExt()
  const pages = ext.groupPages()
  const other = useQuery({ queryKey: ['group-page', Number(id), pages], queryFn: () => ext.groupPage(Number(id)), enabled: pages > 0, gcTime: 0, retry: false })
  const elsewhere = other.data ?? null
  useEffect(() => { if (elsewhere) void navigate({ to: elsewhere, replace: true }) }, [elsewhere])
  useEffect(() => { if (who != null) void navigate({ to: '/person/$id', params: { id: String(who) }, replace: true }) }, [who, navigate])
  if (error) return <div className="pt-28 text-center text-dim"><Owl pose="oops" size={260} className="mb-4" />{t('Page introuvable.')}</div>
  if (!g || who != null || elsewhere || (pages > 0 && other.isLoading)) return <div className="pt-24"><Spinner /></div>

  const audio = isSquare(g.kind)
  // Where they are is said at the top of the page.
  const series = g.blocks.filter(b => b.type === 'series').map(b => ({ ...b, within: null })), alone = g.blocks.filter(b => b.type !== 'series')
  // Two series: their books are right there. More: all of them at a glance first, then each one with its books.
  const few = series.length <= 2
  const open = () => { if (audio) void playItem(player, g.nextItemId!); else void navigate({ to: '/read/$id', params: { id: String(g.nextItemId) } }) }
  const look = (b: ShelfBlock) => setSeen(b.backdrop ?? b.cover)
  const hand = handOf(series, alone).map(c => ({ cover: c.cover, name: c.name, go: () => void navigate({ to: c.to, params: { id: c.id } }) }))
  const cases = [...(few ? series : []), ...(few ? alone : [])], below = few ? [] : series
  return (
    <div className="page max-w-[1900px] !px-0">
      <Atmosphere k={seen ?? g.backdrop ?? g.cover ?? hand[0]?.cover} />
      <div className="px-4 sm:px-8">
        <Deck name={g.name} kind={g.kind} backdrop={g.backdrop} poster={g.poster} hand={g.cover ? [{ cover: g.cover, name: g.name, go: undefined }, ...hand] : hand}
          over={<Path library={{ id: g.libraryId, name: g.libraryName }} within={g.within ? [g.within] : []} />}
          facts={[years(g), g.series > 0 && tn('{n} série', '{n} séries', g.series), countBooks(g.books, g.kind), g.duration > 0 ? formatHours(g.duration) : g.pages > 0 && t('{n} pages', { n: g.pages.toLocaleString(locale()) })].filter(Boolean)}>
          {g.summary && <Lead key={g.id} text={g.summary} />}
          <div className="mt-5 flex flex-wrap items-center gap-2">
            {g.nextItemId && <button className="btn btn-primary" onClick={open}>{audio ? <Headphones size={18} /> : <BookOpen size={18} />}{t('Reprendre')}</button>}
            <GroupMenu g={g} admin={me.isAdmin} />
          </div>
          {g.finished > 0 && <div className="mt-5 max-w-sm"><div className="meter"><span style={{ width: `${100 * g.finished / g.books}%` }} /></div><p className="mt-2 text-sm opacity-80">{t('{n} sur {total} terminés', { n: g.finished, total: g.books })}</p></div>}
        </Deck>
      </div>
      <div className="mt-6">
        {!few && g.shelf && <article className="case case-wide"><ShelfParts parts={g.shelf.parts} kind={g.kind} rows={g.shelf.rows || g.rows} label={g.name} /></article>}
        {cases.length > 0 && <Cases items={cases} kind={g.kind} rows={g.rows} onSeen={look} />}
      </div>
      <div className="px-4 sm:px-8"><ExtSections detail={{ type: 'group', id: g.id, name: g.name, kind: g.kind, series: [...new Set([...g.blocks, ...(g.shelf ? [g.shelf] : [])].flatMap(b => [...(b.type === 'series' && b.id ? [b.id] : []), ...b.parts.flatMap(p => p.cards.flatMap(c => (c.book ? [c.book.item.seriesId] : [])))]))], items: [] }} place="page" /></div>
      {g.people.length > 0 && <div className="mt-2 px-4 sm:px-8"><PeopleRow people={g.people} names={[]} onOut={me.isAdmin ? setOut : undefined} /></div>}
      {out && <PersonOut name={out.name} roles={out.roles} scopes={scopesOf({ type: 'group', id: g.id, name: g.name, books: g.books, kind: g.kind })} onClose={() => setOut(null)} onDone={() => { for (const k of ['series', 'item', 'person', 'people', 'home', 'shelves', 'group']) void qc.invalidateQueries({ queryKey: [k] }) }} />}
      {below.length > 0 && <div className="mt-8"><Cases items={below} kind={g.kind} rows={g.rows} onSeen={look} /></div>}
    </div>
  )
}

/** Its series first, then the books that stand alone; the volumes, when it holds only one series. */
function handOf(series: ShelfBlock[], alone: ShelfBlock[]) {
  const book = (c: ShelfCard) => (c.book ? [{ cover: c.book.item.cover, name: c.book.item.title ?? c.book.seriesName, to: '/item/$id' as const, id: String(c.book.item.id) }] : [])
  const all: { cover: string | null; name: string; to: '/item/$id' | '/series/$id'; id: string }[] = [
    ...series.map(b => ({ cover: b.cover, name: b.name ?? '', to: '/series/$id' as const, id: String(b.id) })),
    ...alone.flatMap(b => b.parts.flatMap(p => p.cards.flatMap(book))),
    ...(series.length === 1 ? series[0].parts.flatMap(p => p.cards.slice(1).flatMap(book)) : []),
  ]
  return all.flatMap((x, n) => (x.cover && all.findIndex(y => y.cover === x.cover) === n ? [{ ...x, cover: x.cover }] : []))
}

function GroupMenu({ g, admin }: { g: Data; admin: boolean }) {
  const qc = useQueryClient()
  const [open, setOpen] = useState(false)
  const [dialog, setDialog] = useState<null | 'edit' | 'shelves'>(null)
  const [toast, setToast] = useState<{ text: string; tone?: 'ok' | 'error' } | null>(null)
  const flash = (text: string, tone?: 'ok' | 'error') => { setToast({ text, tone }); setTimeout(() => setToast(null), 3500) }
  const reload = () => { for (const k of ['group', 'shelves', 'home']) void qc.invalidateQueries({ queryKey: [k] }) }
  const run = async (what: () => Promise<unknown>) => { setOpen(false); try { await what(); reload(); flash(t('Enregistré.')) } catch (e) { flash(e instanceof ApiError ? e.message : t('Erreur'), 'error') } }
  const send = (which: 'cover' | 'backdrop', f: File) => { const form = new FormData(); form.append('file', f); void run(() => api.post(`api/admin/groups/${g.id}/${which}`, form)) }
  if (!admin) return null
  const entry = (icon: ReactNode, label: string, act: () => void) => <button className="flex w-full items-center gap-3 rounded-lg px-3 py-2 text-start text-sm hover:bg-fg/10" onClick={act}>{icon}{label}</button>
  const file = (which: 'cover' | 'backdrop', label: string) => <label className="flex w-full cursor-pointer items-center gap-3 rounded-lg px-3 py-2 text-sm hover:bg-fg/10"><ImageUp size={17} />{label}<input type="file" accept="image/*" className="hidden" onChange={e => { const f = e.target.files?.[0]; if (f) send(which, f); e.target.value = '' }} /></label>
  const own = (g.lockedFields ?? '').split(',')
  return (
    <div className="relative">
      <button className="btn btn-ghost btn-icon" onClick={() => setOpen(v => !v)} title={t('Plus')} aria-label={t('Plus')} aria-expanded={open}><MoreVertical size={20} /></button>
      {open && <>
        <div className="fixed inset-0 z-40 max-sm:bg-black/50" onClick={() => setOpen(false)} />
        <div className="glass fixed inset-x-3 bottom-[calc(env(safe-area-inset-bottom)+.75rem)] z-50 rounded-xl border border-line-dark p-2 text-start text-fg shadow-2xl fade-in sm:absolute sm:inset-x-auto sm:bottom-12 sm:start-0 sm:w-72">
          {admin && <>
            {entry(<Pencil size={17} />, t('Nom et description'), () => { setOpen(false); setDialog('edit') })}
            {entry(<SlidersHorizontal size={17} />, t('Ses étagères'), () => { setOpen(false); setDialog('shelves') })}
            {file('backdrop', t('Changer le fond'))}
            {own.includes('backdrop') && entry(<Trash2 size={17} />, t('Retirer le fond'), () => void run(() => api.del(`api/admin/groups/${g.id}/backdrop`)))}
            {file('cover', t('Mettre une couverture'))}
            {own.includes('cover') && entry(<Trash2 size={17} />, t('Retirer la couverture'), () => void run(() => api.del(`api/admin/groups/${g.id}/cover`)))}
          </>}
        </div>
      </>}
      {dialog === 'edit' && <GroupEdit g={g} onClose={() => setDialog(null)} onSave={body => { setDialog(null); void run(() => api.put(`api/admin/groups/${g.id}`, body)) }} />}
      {dialog === 'shelves' && g.shelf && <MakerDialog library={g.libraryId} kind={g.kind} b={g.shelf} onClose={() => setDialog(null)} />}
      {toast && <Toast text={toast.text} tone={toast.tone} />}
    </div>
  )
}

function GroupEdit({ g, onClose, onSave }: { g: Data; onClose: () => void; onSave: (body: { name?: string; summary?: string; autoName?: boolean }) => void }) {
  const [name, setName] = useState(g.name)
  const [summary, setSummary] = useState(g.summary ?? '')
  const own = (g.lockedFields ?? '').split(',').includes('name')
  return (
    <Modal title={t('Nom et description')} onClose={onClose} footer={<>
      {own && <button className="btn btn-ghost me-auto" onClick={() => onSave({ autoName: true })}>{t('Reprendre le nom du dossier')}</button>}
      <button className="btn btn-ghost" onClick={onClose}>{t('Annuler')}</button>
      <button className="btn btn-primary" disabled={!name.trim()} onClick={() => onSave({ name: name.trim(), ...(summary !== (g.summary ?? '') ? { summary } : {}) })}>{t('Enregistrer')}</button>
    </>}>
      <div className="space-y-4">
        <div><label className="label" htmlFor="gr-name">{t('Nom')}</label><input id="gr-name" className="input" value={name} onChange={e => setName(e.target.value)} /></div>
        <div><label className="label" htmlFor="gr-text">{t('Description')}</label><textarea id="gr-text" className="input" rows={6} value={summary} onChange={e => setSummary(e.target.value)} /></div>
        {g.folder && <p className="text-sm text-dim">{t('Le dossier garde son nom :')} <span className="font-mono text-xs [overflow-wrap:anywhere]" dir="ltr">{g.folder}</span></p>}
      </div>
    </Modal>
  )
}
