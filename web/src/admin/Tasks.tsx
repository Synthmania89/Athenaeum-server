// The work that goes on behind the pages: what is going on, what waits, what went wrong. And who changed what.
import { useInfiniteQuery, useQuery, useQueryClient } from '@tanstack/react-query'
import { Link } from '@tanstack/react-router'
import { BookText, CircleAlert, Files, FolderSync, Image, Pause, Play, Podcast, RotateCcw, Save, Settings, Star, Trash2, Users, UserCog, Library, Package, KeyRound, Pencil, Plus, type LucideIcon } from 'lucide-react'
import { useState } from 'react'
import { api } from '../api'
import { Spinner } from '../components/Modal'
import { locale, num, t, tn } from '../i18n'
import { ago, Card, Page } from './ui'

interface Task { kind: string; state: 'running' | 'waiting' | 'paused' | 'idle'; now: string | null; done: number | null; total: number | null; left: number | null; queued: string[]; lastAt: string | null; times: number; failures: { at: string; what: string; why: string }[] }
const TASKS: Record<string, { name: string; help: string; Icon: LucideIcon }> = {
  scan: { name: 'Lire les dossiers', help: 'Les livres nouveaux, changés ou partis.', Icon: FolderSync }, metadata: { name: 'Chercher les fiches', help: 'Résumés, genres et couvertures.', Icon: BookText },
  people: { name: 'Connaître les personnes', help: 'Portraits et biographies.', Icon: Users }, ratings: { name: 'Chercher les notes', help: 'Pour les livres qui n\'en ont pas.', Icon: Star },
  pictures: { name: 'Les bannières', help: 'Trouvées, ou dessinées.', Icon: Image }, podcasts: { name: 'Les podcasts', help: 'Nouveaux épisodes et téléchargements.', Icon: Podcast }, beside: { name: 'Écrire à côté des livres', help: 'Les fiches gardées dans vos dossiers.', Icon: Save },
}
const STATE = { running: 'En cours|task', waiting: 'En attente', paused: 'En pause|read', idle: 'Au repos' }

export function AdminTasks() {
  const qc = useQueryClient(), key = ['admin', 'tasks'], { data } = useQuery({ queryKey: key, queryFn: () => api.get<Task[]>('api/admin/tasks'), refetchInterval: q => q.state.data?.some(x => x.state === 'running') ? 2000 : 8000 })
  const run = async (kind: string, what: string) => { await api.post(`api/admin/tasks/${kind}/${what}`); void qc.invalidateQueries({ queryKey: key }) }
  return (
    <Page title={t('Tâches')} subtitle={t('Ce que le serveur fait en arrière-plan. Il s\'efface toujours devant quelqu\'un qui lit.')}>
      {!data ? <Spinner /> : <Card><ul className="divide-y divide-line">{data.map(x => { const { name, help, Icon } = TASKS[x.kind] ?? { name: x.kind, help: '', Icon: Files }; return (
        <li key={x.kind} className="py-4 first:pt-0 last:pb-0">
          <div className="flex flex-wrap items-center gap-x-4 gap-y-3"><span className={`grid h-11 w-11 shrink-0 place-items-center rounded-xl ${x.state === 'running' ? 'bg-accent-soft text-accent' : 'bg-well text-dim'}`}><Icon size={20} /></span>
            <div className="min-w-0 flex-[1_1_9rem]"><p className="flex flex-wrap items-center gap-2"><b className="font-semibold">{t(name)}</b><span className={`chip h-6 text-xs ${x.state === 'running' ? 'chip-accent' : ''}`}>{t(STATE[x.state])}</span></p>
              <p className="line-clamp-1 text-sm text-dim [overflow-wrap:anywhere]">{x.now ?? (x.left ? tn('{n} en attente', '{n} en attente', x.left) : x.queued.length ? x.queued.join(', ') : x.lastAt ? t('{help} Dernière fois {when}.', { help: t(help), when: ago(x.lastAt) }) : t(help))}</p></div>
            {x.total ? <span className="text-sm tabular-nums text-dim">{num(x.done ?? 0)} / {num(x.total)}</span> : null}
            <button className="btn btn-ghost btn-icon h-10 w-10" title={x.state === 'paused' ? t('Reprendre') : t('Mettre en pause')} aria-label={x.state === 'paused' ? t('Reprendre') : t('Mettre en pause')} onClick={() => void run(x.kind, x.state === 'paused' ? 'go' : 'pause')}>{x.state === 'paused' ? <Play size={17} /> : <Pause size={17} />}</button>
            <button className="btn btn-ghost btn-icon h-10 w-10" title={x.failures.length ? t('Recommencer ce qui a raté') : t('Lancer maintenant')} aria-label={x.failures.length ? t('Recommencer ce qui a raté') : t('Lancer maintenant')} onClick={() => void run(x.kind, 'again')}><RotateCcw size={17} /></button></div>
          {x.total ? <div className="mt-3 h-1.5 overflow-hidden rounded-full bg-fg/10"><div className="h-full rounded-full bg-accent transition-[width]" style={{ width: `${(x.done ?? 0) / x.total * 100}%` }} /></div> : null}
          {x.failures.length > 0 && <details className="mt-3"><summary className="flex cursor-pointer items-center gap-2 text-sm"><CircleAlert size={16} className="text-amber-500" />{tn('{n} raté', '{n} ratés', x.failures.length)}</summary><ul className="mt-2 space-y-1.5 ps-6 text-sm">{x.failures.map((f, i) => <li key={i}><b className="font-medium">{f.what}</b> <span className="text-dim [overflow-wrap:anywhere]">{f.why}, {ago(f.at)}</span></li>)}</ul></details>}
        </li>) })}</ul></Card>}
    </Page>
  )
}

interface Change { id: number; at: string; by: string; what: string; target: string | null; name: string | null; action: string; detail: string | null }
interface Changes { lines: Change[]; kinds: { what: string; n: number }[]; people: { id: number; name: string; n: number }[] }
const WHAT: Record<string, { name: string; Icon: LucideIcon }> = { items: { name: 'Livre', Icon: BookText }, series: { name: 'Série', Icon: Library }, libraries: { name: 'Bibliothèque', Icon: Library }, accounts: { name: 'Compte', Icon: UserCog }, users: { name: 'Compte', Icon: UserCog }, settings: { name: 'Réglages', Icon: Settings }, plugins: { name: 'Plugin', Icon: Package }, apikeys: { name: 'Clé API', Icon: KeyRound }, invites: { name: 'Invitation', Icon: KeyRound }, files: { name: 'Fichiers', Icon: Files }, quay: { name: 'Quai', Icon: Files }, care: { name: 'Entretien', Icon: Pencil }, people: { name: 'Personne', Icon: Users }, metadata: { name: 'Métadonnées', Icon: BookText }, system: { name: 'Serveur', Icon: Settings }, tasks: { name: 'Tâches', Icon: FolderSync }, podcasts: { name: 'Podcasts', Icon: Podcast } }
const ACTION: Record<string, string> = { add: 'ajout', edit: 'modification', delete: 'suppression', cover: 'image', backdrop: 'image', access: 'bibliothèques ouvertes', password: 'mot de passe', scan: 'scan', apply: 'fiche choisie', refresh: 'recherche de la fiche', merge: 'réunion', place: 'rangement', chapters: 'chapitres', fields: 'champs', pause: 'pause', go: 'reprise', again: 'relance', do: 'fait', names: 'noms', avatar: 'avatar' }

export function AdminChanges() {
  const [user, setUser] = useState<number | null>(null), [what, setWhat] = useState<string | null>(null)
  const q = useInfiniteQuery({ queryKey: ['admin', 'changes', user, what], initialPageParam: 0, queryFn: ({ pageParam }) => api.get<Changes>(`api/admin/changes?${new URLSearchParams({ ...(pageParam ? { before: String(pageParam) } : {}), ...(user ? { user: String(user) } : {}), ...(what ? { what } : {}) })}`), getNextPageParam: last => last.lines.length === 60 ? last.lines.at(-1)!.id : undefined })
  const first = q.data?.pages[0], lines = q.data?.pages.flatMap(p => p.lines) ?? []
  let day = ''
  return (
    <Page title={t('Journal des changements')} subtitle={t('Qui a changé quoi dans l\'administration, et quand. Jamais ce que quelqu\'un lit. Gardé un an.')}>
      {!first ? <Spinner /> : <>
        <div className="mb-4 flex flex-wrap gap-3"><select className="input h-10 w-auto" aria-label={t('Personne')} value={user ?? ''} onChange={e => setUser(e.target.value ? Number(e.target.value) : null)}><option value="">{t('Tout le monde')}</option>{first.people.map(p => <option key={p.id} value={p.id}>{p.name}</option>)}</select>
          <select className="input h-10 w-auto" aria-label={t('Quoi')} value={what ?? ''} onChange={e => setWhat(e.target.value || null)}><option value="">{t('Tout')}</option>{first.kinds.map(k => <option key={k.what} value={k.what}>{t(WHAT[k.what]?.name ?? k.what)}</option>)}</select></div>
        <Card>{lines.length === 0 ? <p className="text-dim">{t('Rien encore.')}</p> : <ul>{lines.map(c => { const w = WHAT[c.what], Icon = c.action === 'delete' ? Trash2 : c.action === 'add' ? Plus : w?.Icon ?? Pencil, d = new Date(c.at).toLocaleDateString(locale(), { weekday: 'long', day: 'numeric', month: 'long' }), head = d !== day; day = d; const to = c.target && c.action !== 'delete' && (c.what === 'items' ? `/item/${c.target}` : c.what === 'series' ? `/series/${c.target}` : null); return (
          <li key={c.id}>{head && <h3 className="label mb-1 mt-4 first-letter:uppercase">{d}</h3>}<div className="flex items-start gap-3 py-2"><span className="mt-0.5 grid h-8 w-8 shrink-0 place-items-center rounded-full bg-well text-dim"><Icon size={15} /></span><div className="min-w-0 flex-1"><p className="leading-snug">{t(w?.name ?? c.what)}{c.name && <> {to ? <Link to={to as never} className="font-semibold hover:text-accent">{c.name}</Link> : <b className="font-semibold">{c.name}</b>}</>}<span className="text-dim">, {t(ACTION[c.action] ?? c.action)}</span></p>
            <p className="text-sm text-dim">{c.by}, {new Date(c.at).toLocaleTimeString(locale(), { hour: '2-digit', minute: '2-digit' })}{c.detail && <span className="[overflow-wrap:anywhere]">, {c.detail}</span>}</p></div></div></li>) })}</ul>}
          {q.hasNextPage && <button className="btn btn-ghost mt-4" onClick={() => void q.fetchNextPage()}>{t('Voir plus')}</button>}</Card></>}
    </Page>
  )
}
