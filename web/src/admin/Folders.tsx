import { keepPreviousData, useQuery, useQueryClient } from '@tanstack/react-query'
import { Link, useParams } from '@tanstack/react-router'
import { ArrowLeft, BookOpenText, Brush, Building2, Check, ChevronRight, CircleHelp, CornerDownRight, Feather, Folder, FolderTree, GripVertical, Hand, History, Layers, Plus, RotateCcw, SquareLibrary, Trash2, Undo2, WandSparkles, X, type LucideIcon } from 'lucide-react'
import { useDeferredValue, useEffect, useMemo, useRef, useState, type DragEvent, type ReactNode } from 'react'
import { api, ApiError, kindLabel, type Category, type LibraryKind } from '../api'
import { kindIcon } from '../components/Layout'
import { Modal, Spinner } from '../components/Modal'
import { locale, t, tn } from '../i18n'
import { Card, Page, Toggle, useFlash } from './ui'

// What the folders of a library mean: one role for each floor, from the top down to the books, and a word on any folder. Shown before it is done.

type Role = 'auto' | 'collection' | 'author' | 'studio' | 'artist' | 'series' | 'pass'
interface Layout { levels: Role[]; smart: boolean; depth: number; collections: boolean; people: boolean; loose: 'alone' | 'series'; audio: 'auto' | 'folder' | 'file'; names: Record<string, Role>; folders: Record<string, Role>; classic: boolean }
interface Said { id: number; name: string; kind: LibraryKind; category: Category | null; layout: Layout; usual: Layout; changed: boolean; scanned: string | null; before: { id: number; at: string; why: string }[] }
interface Line { name: string; within: string | null; books: number; was: number; alone: boolean; /** The page of an author, a studio, a collection. */ role?: Role | null; wasRole?: Role | null }
interface Dir { path: string; name: string; role: Role; sure: number; why: string; books: number; direct: number; holds: number }
interface Trial {
  books: number; moves: number; counts: Record<'authors' | 'artists' | 'studios' | 'collections' | 'series' | 'alone' | 'unknown', number>; folders: Dir[]; doubts: string[]; more: number
  alone: { name: string; within: string | null }[]; unknown: string[]; made: Line[]; changed: Line[]; gone: Line[]; totals: { made: number; changed: number; gone: number }
}

const ROLES: Record<Role, { name: string; Icon: LucideIcon; help: string }> = {
  auto: { name: 'Automatique', Icon: WandSparkles, help: 'Les livres qu\'il contient disent si c\'est un auteur, un studio ou une collection.' },
  author: { name: 'Auteur', Icon: Feather, help: 'Le dossier porte le nom de qui a écrit les livres.' },
  artist: { name: 'Artiste', Icon: Brush, help: 'Le dossier porte le nom de qui les a dessinés.' },
  studio: { name: 'Studio', Icon: Building2, help: 'Le studio ou l\'éditeur qui les a produits.' },
  collection: { name: 'Collection', Icon: SquareLibrary, help: 'Un univers ou un thème qui réunit plusieurs séries.' },
  series: { name: 'Série', Icon: Layers, help: 'Une série, une saga ou une trilogie : ses livres sont dedans.' },
  pass: { name: 'Rien', Icon: CornerDownRight, help: 'Un simple rangement : ce qu\'il contient compte pour le dossier au-dessus.' },
}
const FLOORS: Role[] = ['collection', 'author', 'studio', 'artist', 'auto']
const WHY: Record<string, string> = { layout: 'Autres étages choisis', folder: 'Un dossier corrigé', upgrade: 'Passage à la version 3', merge: 'Deux pages réunies', scan: 'Scan' }
const same = (a: unknown, b: unknown) => JSON.stringify(a) === JSON.stringify(b)

export function AdminFolders() {
  const { id } = useParams({ strict: false }) as { id: string }
  const qc = useQueryClient()
  const { flash, node } = useFlash()
  const said = useQuery({ queryKey: ['admin', 'layout', id], queryFn: () => api.get<Said>(`api/admin/libraries/${id}/layout`) })
  const [v, setV] = useState<Layout | null>(null)
  useEffect(() => { if (said.data) setV(said.data.layout) }, [said.data])
  const body = useDeferredValue(v ? JSON.stringify(v) : '')
  const trial = useQuery<Trial>({
    queryKey: ['admin', 'layout-try', id, body], enabled: !!body, placeholderData: keepPreviousData, staleTime: 60_000, retry: false,
    // A few choices in a row are one question.
    queryFn: async ({ signal }) => { await new Promise(r => setTimeout(r, 250)); if (signal.aborted) throw new Error('late'); return api.post<Trial>(`api/admin/libraries/${id}/layout/try`, JSON.parse(body)) },
  })
  const [sure, setSure] = useState(false)
  const [busy, setBusy] = useState(false)
  const s = said.data
  const dirty = !!s && !!v && !same(v, s.layout)
  const reload = () => { for (const k of [['admin', 'layout', id], ['admin', 'layout-try', id], ['libraries'], ['admin', 'libraries'], ['shelves'], ['series-list'], ['series'], ['item'], ['group'], ['home'], ['person']]) void qc.invalidateQueries({ queryKey: k }) }
  const run = async (what: () => Promise<{ running?: boolean; moved?: number } | undefined | void>) => {
    setBusy(true)
    try { const r = await what(); setSure(false); reload(); flash(r?.running ? t('Le rangement continue : la bibliothèque se met à jour toute seule.') : t('C\'est rangé. Aucun fichier n\'a bougé.')) }
    catch (e) { flash(e instanceof ApiError ? e.message : t('Erreur'), 'error') }
    finally { setBusy(false) }
  }
  if (!s || !v) return <Page title={t('Dossiers')}><Spinner /></Page>
  const set = (x: Partial<Layout>) => setV({ ...v, ...x })
  const Icon = kindIcon(s.kind, s.category), r = trial.data
  return (
    <Page title={t('Dossiers de « {name} »', { name: s.name })} subtitle={t('Dites ce que veut dire chaque étage de dossiers. Vous voyez le résultat avant de l\'appliquer, et vos fichiers ne bougent jamais.')}
      actions={<Link to="/admin/libraries" className="btn btn-ghost"><ArrowLeft size={16} className="flip" />{t('Bibliothèques')}</Link>}>
      {s.kind === 'podcast' ? <Card><p className="text-dim">{t('Un podcast a un dossier par émission : il n\'y a rien à choisir.')}</p></Card> : (
        <div className="grid items-start gap-5 xl:grid-cols-[minmax(0,25rem)_minmax(0,1fr)]">
          <div>
            <Card title={t('Les étages')} actions={!same(v, s.usual) ? <button className="btn btn-ghost h-9 text-sm" onClick={() => setV(s.usual)}><RotateCcw size={15} />{t('Réglages d\'origine')}</button> : undefined}>
              <Floors v={v} set={set} name={s.name} Icon={Icon} kind={s.kind} />
            </Card>
            <Card title={t('Règles')}>
              <Toggle checked={v.smart} onChange={smart => set({ smart })} label={t('Les livres ont leur mot à dire')} help={t('Un dossier qui ne porte pas le nom de l\'auteur de ses livres n\'est pas pris pour un auteur.')} />
              <Toggle checked={v.collections} onChange={collections => set({ collections })} label={t('Une page pour chaque collection')} />
              <Toggle checked={v.people} onChange={people => set({ people })} label={t('Des dossiers d\'auteurs, d\'artistes et de studios')} />
              <Toggle checked={v.loose === 'series'} onChange={x => set({ loose: x ? 'series' : 'alone' })} label={t('Réunir en série les livres posés directement dans un dossier')} help={t('Sinon, chacun reste un livre seul.')} />
              <Toggle checked={v.classic} onChange={classic => set({ classic })} label={t('Comme avant la version 3')} help={t('Chaque dossier qui contient des livres est une série, sans rien au-dessus.')} />
              {s.kind === 'audiobook' && (
                <div className="flex flex-wrap items-center justify-between gap-3 py-2">
                  <div><div className="font-medium">{t('Plusieurs fichiers audio ensemble')}</div><p className="text-sm text-dim">{t('Un seul livre en morceaux, ou un livre par fichier.')}</p></div>
                  <select className="input h-9 w-48 text-sm" value={v.audio} onChange={e => set({ audio: e.target.value as Layout['audio'] })} aria-label={t('Plusieurs fichiers audio ensemble')}>
                    <option value="auto">{t('Automatique')}</option><option value="folder">{t('Le dossier est un livre')}</option><option value="file">{t('Chaque fichier est un livre')}</option>
                  </select>
                </div>
              )}
              <Patterns names={v.names} onChange={names => set({ names })} />
            </Card>
            {s.before.length > 0 && (
              <Card title={t('Revenir en arrière')}>
                <ul className="space-y-2">{s.before.map(b => (
                  <li key={b.id} className="flex items-center gap-3"><History size={17} className="shrink-0 text-dim" />
                    <span className="min-w-0 flex-1"><b className="block font-semibold">{t(WHY[b.why] ?? b.why)}</b><span className="text-sm text-dim">{new Date(b.at.endsWith('Z') ? b.at : `${b.at}Z`).toLocaleString(locale(), { dateStyle: 'medium', timeStyle: 'short' })}</span></span>
                    <button className="btn btn-ghost h-9 text-sm" disabled={busy} onClick={() => void run(() => api.post(`api/admin/libraries/${id}/layout/back/${b.id}`))}><Undo2 size={15} className="flip" />{t('Revenir')}</button></li>
                ))}</ul>
                <p className="mt-3 text-sm text-dim">{t('Les pages reviennent comme elles étaient avant ce changement.')}</p>
              </Card>
            )}
          </div>
          <div className="min-w-0">
            {trial.isError && !r ? <Card title={t('Aperçu')}><p className="text-red-400">{trial.error instanceof ApiError ? trial.error.message : t('Erreur')}</p></Card>
              : !r ? <Card title={t('Aperçu')}><Spinner label={t('Lecture des dossiers…')} /></Card>
                : <Outcome r={r} v={v} set={set} busy={trial.isFetching} dirty={dirty} />}
          </div>
        </div>
      )}
      {dirty && (
        <div className="save-bar" role="status">
          <span className="me-auto min-w-0">{r && difference(r.totals)}</span>
          <button className="btn btn-ghost" onClick={() => setV(s.layout)}>{t('Annuler')}</button>
          <button className="btn btn-primary" disabled={!r || trial.isFetching} onClick={() => setSure(true)}><Check size={16} />{t('Appliquer')}</button>
        </div>
      )}
      {sure && r && (
        <Modal title={t('Appliquer à « {name} » ?', { name: s.name })} onClose={() => setSure(false)} footer={<><button className="btn btn-ghost" onClick={() => setSure(false)}>{t('Annuler')}</button><button className="btn btn-primary" disabled={busy} onClick={() => void run(() => api.put(`api/admin/libraries/${id}/layout`, v))}>{busy ? t('Rangement…') : t('Appliquer')}</button></>}>
          <p className="text-[1.02rem]">{difference(r.totals)}</p>
          <p className="mt-3 text-dim">{t('Vos fichiers ne sont ni déplacés, ni renommés, ni supprimés. Les lectures en cours, les favoris et ce que vous avez corrigé à la main sont gardés, et vous pourrez revenir en arrière.')}</p>
        </Modal>
      )}
      {node}
    </Page>
  )
}

// ------------------------------------------------------------------ the floors

const Mark = ({ role, plain }: { role: Role; plain?: boolean }) => { const { name, Icon } = ROLES[role]; return <span className="role" data-role={role}><Icon size={15} />{!plain && t(name)}</span> }

/** Read from the top: the library, one line for each floor, the series, the books. A role is dragged onto a floor, or chosen in its list. */
function Floors({ v, set, name, Icon, kind }: { v: Layout; set: (x: Partial<Layout>) => void; name: string; Icon: LucideIcon; kind: LibraryKind }) {
  const above: Role[] = v.levels.filter(r => r !== 'series')
  const put = (list: Role[]) => set({ levels: [...list, 'series'], classic: false })
  const [over, setOver] = useState<number | null>(null)
  const drop = (e: DragEvent, at: number, insert: boolean) => {
    e.preventDefault(); setOver(null)
    const role = e.dataTransfer.getData('text/role') as Role, from = e.dataTransfer.getData('text/floor')
    if (from !== '') { const n = Number(from), next = above.filter((_, i) => i !== n); next.splice(insert && at > n ? at - 1 : at, 0, above[n]); put(next) }
    else if (FLOORS.includes(role)) { if (insert) { const next = [...above]; next.splice(at, 0, role); put(next.slice(0, 4)) } else put(above.map((r, n) => (n === at ? role : r))) }
  }
  const hold = (n: number) => ({ onDragOver: (e: DragEvent) => { e.preventDefault(); setOver(n) }, onDragLeave: () => setOver(o => (o === n ? null : o)) })
  const usual: Record<string, Role[]> = kind === 'comic' || kind === 'manga'
    ? { 'Collection › Série': ['collection'], 'Studio › Série': ['studio'], 'Artiste › Série': ['artist'], 'Auteur › Série': ['author'], 'Séries seulement': [] }
    : { 'Auteur › Série': ['author'], 'Auteur › Collection › Série': ['author', 'collection'], 'Collection › Série': ['collection'], 'Séries seulement': [] }
  return (
    <div className={v.classic ? 'opacity-50' : ''}>
      <div className="mb-4 flex flex-wrap gap-2">{Object.entries(usual).map(([k, list]) => <button key={k} type="button" className={`chip h-8 ${!v.classic && same(list, above) ? 'chip-accent' : ''}`} aria-pressed={same(list, above)} onClick={() => put(list)}>{k.split(' › ').map(x => t(x)).join(' › ')}</button>)}</div>
      <ol className="floors">
        <li className="floor floor-fixed"><Icon size={18} className="text-accent" /><b>{name}</b></li>
        {above.map((r, n) => (
          <li key={`${n}${r}`} className="floor" data-over={over === n} {...hold(n)} onDrop={e => drop(e, n, false)} draggable onDragStart={e => { e.dataTransfer.setData('text/floor', String(n)); e.dataTransfer.effectAllowed = 'move' }}>
            <GripVertical size={16} className="cursor-grab text-dim" aria-hidden />
            <Folder size={17} className="text-dim" aria-hidden />
            <select className="input h-9 min-w-0 flex-1 text-[.95rem] font-semibold" value={r} onChange={e => put(above.map((x, i) => (i === n ? e.target.value as Role : x)))} aria-label={t('Étage {n}', { n: n + 1 })}>
              {FLOORS.map(f => <option key={f} value={f}>{t(ROLES[f].name)}</option>)}
            </select>
            <button type="button" className="text-dim hover:text-red-300" onClick={() => put(above.filter((_, i) => i !== n))} title={t('Retirer cet étage')} aria-label={t('Retirer cet étage')}><Trash2 size={16} /></button>
          </li>
        ))}
        <li className="floor-add" data-over={over === 99} {...hold(99)} onDrop={e => drop(e, above.length, true)}>
          {above.length < 4 && <button type="button" onClick={() => put([...above, 'collection'])}><Plus size={15} />{t('Ajouter un étage')}</button>}
        </li>
        <li className="floor floor-fixed"><Folder size={17} className="text-dim" aria-hidden /><b>{t('Série, saga ou trilogie')}</b></li>
        <li className="floor floor-fixed"><BookOpenText size={17} className="text-dim" aria-hidden /><b>{t('Les livres')}</b></li>
      </ol>
      <div className="mt-5">
        <div className="label">{t('À glisser sur un étage, ou sur un dossier de l\'aperçu')}</div>
        <div className="flex flex-wrap gap-2">{[...FLOORS, 'series' as Role, 'pass' as Role].map(r => <span key={r} draggable className="cursor-grab" title={t(ROLES[r].help)} onDragStart={e => { e.dataTransfer.setData('text/role', r); e.dataTransfer.effectAllowed = 'copy' }}><Mark role={r} /></span>)}</div>
      </div>
      <p className="mt-4 text-sm leading-relaxed text-dim">{t('Un chemin plus court garde les derniers étages : avec un seul dossier au-dessus des livres, c\'est une série. Sans dossier, c\'est un livre seul, qui s\'ouvre directement.')}</p>
    </div>
  )
}

function Patterns({ names, onChange }: { names: Record<string, Role>; onChange: (n: Record<string, Role>) => void }) {
  const [text, setText] = useState('')
  const [role, setRole] = useState<Role>('collection')
  const add = () => { const k = text.trim(); if (k) { onChange({ ...names, [k]: role }); setText('') } }
  return (
    <div className="mt-3 border-t border-[var(--hair)] pt-4">
      <div className="font-medium">{t('Des noms qui disent tout')}</div>
      <p className="mb-3 text-sm text-dim">{t('Une étoile remplace n\'importe quoi : « * Collection » est toujours une collection, « _vieux » n\'est rien.')}</p>
      {Object.entries(names).map(([k, r]) => <div key={k} className="mb-1.5 flex items-center gap-2"><code className="min-w-0 flex-1 truncate rounded-lg bg-well px-2.5 py-1.5 text-sm">{k}</code><Mark role={r} /><button type="button" className="text-dim hover:text-red-300" onClick={() => { const n = { ...names }; delete n[k]; onChange(n) }} aria-label={`${t('Retirer')} ${k}`}><X size={16} /></button></div>)}
      <form className="flex flex-wrap gap-2" onSubmit={e => { e.preventDefault(); add() }}>
        <input className="input h-9 min-w-0 flex-[1_1_8rem] text-sm" value={text} onChange={e => setText(e.target.value)} placeholder="* Collection" aria-label={t('Nom de dossier')} />
        <select className="input h-9 w-36 text-sm" value={role} onChange={e => setRole(e.target.value as Role)} aria-label={t('Ce que c\'est')}>{(Object.keys(ROLES) as Role[]).map(r => <option key={r} value={r}>{t(ROLES[r].name)}</option>)}</select>
        <button className="btn btn-ghost h-9 text-sm" disabled={!text.trim()}><Plus size={15} />{t('Ajouter')}</button>
      </form>
    </div>
  )
}

// ------------------------------------------------------------------ what comes out of it

function Outcome({ r, v, set, busy, dirty }: { r: Trial; v: Layout; set: (x: Partial<Layout>) => void; busy: boolean; dirty: boolean }) {
  const changes = r.totals.made + r.totals.changed + r.totals.gone
  const [tab, setTab] = useState<'tree' | 'doubts' | 'changes' | 'alone'>('tree')
  const tabs = [['tree', t('Dossiers'), r.folders.length + r.more], ['doubts', t('À vérifier'), r.doubts.length], ['changes', t('Ce qui change'), changes], ['alone', t('Livres seuls'), r.counts.alone]] as const
  // Once something is chosen, what it changes is what is looked at.
  const was = useRef(dirty)
  useEffect(() => { if (dirty && !was.current && changes > 0) setTab('changes'); was.current = dirty }, [dirty, changes])
  const doubts = useMemo(() => new Set(r.doubts), [r.doubts])
  const counts: [string, number][] = [[tn('{n} auteur', '{n} auteurs', r.counts.authors), r.counts.authors], [tn('{n} artiste', '{n} artistes', r.counts.artists), r.counts.artists], [tn('{n} studio', '{n} studios', r.counts.studios), r.counts.studios],
    [tn('{n} collection', '{n} collections', r.counts.collections), r.counts.collections], [tn('{n} série', '{n} séries', r.counts.series), r.counts.series], [tn('{n} livre seul', '{n} livres seuls', r.counts.alone), r.counts.alone]]
  const say = (path: string, role: Role | null) => { const folders = { ...v.folders }; if (role) folders[path] = role; else delete folders[path]; set({ folders }) }
  return (
    <Card title={t('Aperçu')} actions={<span className={`text-sm text-dim transition-opacity ${busy ? '' : 'opacity-0'}`}>{t('Calcul…')}</span>}>
      <p className="mb-5 flex flex-wrap gap-x-5 gap-y-1 text-[1.02rem] font-semibold tabular-nums">{counts.filter(([, n]) => n > 0).map(([x]) => <span key={x}>{x}</span>)}</p>
      <div className="segments mb-4" role="tablist">{tabs.map(([k, name, n]) => <button key={k} role="tab" aria-selected={tab === k} onClick={() => setTab(k)}>{name}{n > 0 && <small className="tabular-nums opacity-70">{n}</small>}</button>)}</div>
      {tab === 'tree' && <Tree list={r.folders} more={r.more} doubts={doubts} hand={v.folders} say={say} />}
      {tab === 'doubts' && (r.doubts.length === 0 ? <Empty text={t('Rien à vérifier : le serveur est sûr de tout.')} /> : <><p className="mb-3 text-sm text-dim">{t('Le serveur hésite sur ces dossiers. Choisissez ce qu\'ils sont, ou laissez-les.')}</p><Tree flat list={r.folders.filter(f => doubts.has(f.path))} more={0} doubts={doubts} hand={v.folders} say={say} /></>)}
      {tab === 'changes' && (changes === 0 ? <Empty text={t('Rien ne change.')} /> : (
        <div className={`grid gap-x-8 gap-y-6 ${[r.totals.made, r.totals.changed, r.totals.gone].filter(Boolean).length > 1 ? 'md:grid-cols-2' : ''}`}>
          <Lines title={t('Nouvelles pages')} list={r.made} total={r.totals.made} />
          <Lines title={t('Pages qui changent')} list={r.changed} total={r.totals.changed} was />
          <Lines title={t('Pages qui s\'en vont')} list={r.gone} total={r.totals.gone} gone />
        </div>
      ))}
      {tab === 'alone' && (r.alone.length === 0 ? <Empty text={t('Aucun livre seul.')} /> : <ul className="grid gap-x-8 gap-y-1.5 sm:grid-cols-2">{r.alone.map((a, n) => <li key={n} className="truncate">{a.name}{a.within && <span className="ms-2 text-sm text-dim">{a.within}</span>}</li>)}</ul>)}
    </Card>
  )
}
/** "2 new pages, 1 page changed": only what there is. */
function difference({ made, changed, gone }: Trial['totals']) {
  const parts = [made > 0 && tn('{n} nouvelle page', '{n} nouvelles pages', made), changed > 0 && tn('{n} page changée', '{n} pages changées', changed), gone > 0 && tn('{n} page de moins', '{n} pages de moins', gone)].filter(Boolean)
  return parts.length ? parts.join(', ') : t('Aucune page ne change.')
}
const Empty = ({ text }: { text: string }) => <p className="py-8 text-center text-dim">{text}</p>

function Lines({ title, list, total, was, gone }: { title: string; list: Line[]; total: number; was?: boolean; gone?: boolean }) {
  if (total === 0) return null
  return (
    <section><h3 className="mb-2 font-semibold">{title}<small className="ms-2 font-normal text-dim tabular-nums">{total}</small></h3>
      <ul className="max-h-96 space-y-1 overflow-y-auto pe-2">{list.map((l, n) => (
        <li key={n} className="flex items-baseline gap-2"><span className="min-w-0 flex-1 truncate">{l.name}{l.within && <span className="ms-2 text-sm text-dim">{l.within}</span>}</span>
          <span className="flex shrink-0 items-center gap-1.5 text-sm tabular-nums text-dim">{l.role || l.wasRole ? <>{l.wasRole && (was || gone) && <Mark role={l.wasRole} />}{was && '→'}{l.role && <Mark role={l.role} />}</> : was ? `${l.was} → ${l.books}` : l.alone && !gone ? t('livre seul') : tn('{n} livre', '{n} livres', gone ? l.was : l.books)}</span></li>
      ))}</ul>
      {total > list.length && <p className="mt-2 text-sm text-dim">{t('et {n} de plus', { n: total - list.length })}</p>}
    </section>
  )
}

/** The folders, with what each one is. One word on a folder holds for good, whatever the floors say. */
function Tree({ list, more, doubts, hand, say, flat }: { list: Dir[]; more: number; doubts: Set<string>; hand: Record<string, Role>; say: (path: string, role: Role | null) => void; flat?: boolean }) {
  const [shut, setShut] = useState<Set<string>>(() => new Set(list.length > 120 ? list.filter(f => f.holds > 0 && !f.path.includes('/')).map(f => f.path) : []))
  const [filter, setFilter] = useState('')
  const [most, setMost] = useState(200)
  const [over, setOver] = useState<string | null>(null)
  const words = filter.trim().toLowerCase()
  const shown = list.filter(f => (words ? f.path.toLowerCase().includes(words) : flat || ![...shut].some(s => f.path.startsWith(`${s}/`))))
  const toggle = (p: string) => setShut(s => { const n = new Set(s); if (n.has(p)) n.delete(p); else n.add(p); return n })
  return (
    <div>
      {list.length > 25 && <input className="input mb-3 h-9 max-w-xs text-sm" value={filter} onChange={e => setFilter(e.target.value)} placeholder={t('Chercher un dossier…')} aria-label={t('Chercher un dossier…')} />}
      <ul className="tree">
        {shown.slice(0, most).map(f => {
          const deep = flat || words ? 0 : f.path.split('/').length - 1, own = hand[f.path]
          return (
            <li key={f.path} style={{ '--deep': deep } as React.CSSProperties} data-over={over === f.path} data-doubt={doubts.has(f.path) && !own} title={f.path}
              onDragOver={e => { e.preventDefault(); setOver(f.path) }} onDragLeave={() => setOver(o => (o === f.path ? null : o))} onDrop={e => { e.preventDefault(); setOver(null); const r = e.dataTransfer.getData('text/role') as Role; if (r) say(f.path, r === 'auto' ? null : r) }}>
              {f.holds > 0 && !flat && !words ? <button type="button" className="tree-fold" aria-expanded={!shut.has(f.path)} aria-label={f.name} onClick={() => toggle(f.path)}><ChevronRight size={16} className="flip" /></button> : <span className="tree-fold" />}
              <span className="min-w-0 flex-1 truncate"><b className="font-semibold">{f.name}</b>{(flat || words) && f.path.includes('/') && <span className="ms-2 text-sm text-dim" dir="ltr">{f.path.slice(0, f.path.lastIndexOf('/'))}</span>}<span className="ms-2 text-sm tabular-nums text-dim">{tn('{n} livre', '{n} livres', f.books)}</span></span>
              {own ? <span className="text-accent" title={t('Choisi à la main')}><Hand size={15} /></span> : doubts.has(f.path) && <span className="text-amber-300" title={t('Pas sûr')}><CircleHelp size={15} /></span>}
              <span className="role-pick"><Mark role={f.role} />
                <select value={own ?? ''} onChange={e => say(f.path, (e.target.value || null) as Role | null)} aria-label={t('Ce qu\'est « {name} »', { name: f.name })}>
                  <option value="">{t('Laisser le serveur décider')}</option>{(['collection', 'author', 'studio', 'artist', 'series', 'pass'] as Role[]).map(r => <option key={r} value={r}>{t(ROLES[r].name)}</option>)}
                </select></span>
            </li>
          )
        })}
      </ul>
      {shown.length > most && <button className="btn btn-ghost mt-4" onClick={() => setMost(n => n + 400)}>{t('En voir plus')}</button>}
      {more > 0 && <p className="mt-3 text-sm text-dim">{t('et {n} de plus', { n: more })}</p>}
    </div>
  )
}

/** On the page of the libraries. */
export const FoldersButton = ({ id }: { id: number }): ReactNode => <Link to="/admin/folders/$id" params={{ id: String(id) }} className="btn btn-ghost h-9"><FolderTree size={16} />{t('Dossiers')}</Link>
export const libraryKind = (l: { kind: LibraryKind; category?: Category | null }) => kindLabel(l.kind, l.category)
