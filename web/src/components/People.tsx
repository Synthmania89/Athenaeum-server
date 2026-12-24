import { Link } from '@tanstack/react-router'
import { Plus } from 'lucide-react'
import type { Credited, PersonCard, Role } from '../api'
import { t, tn } from '../i18n'
import { Img } from './Img'
import { Row } from './Row'

const initials = (name: string) => { const w = name.split(/\s+/).filter(Boolean); return ((w[0]?.[0] ?? '') + (w.length > 1 ? w[w.length - 1][0] : '')).toUpperCase() }

/** A round portrait; without one, the initials on the colours of the theme. */
export function Portrait({ name, k, hash, size, className = '' }: { name: string; k: string | null; hash?: string | null; size: number | string; className?: string }) {
  return (
    <span className={`portrait ${className}`} style={{ width: size, height: size }} aria-hidden>
      {k ? <Img k={k} hash={hash} width={typeof size === 'number' && size <= 100 ? 200 : 400} className="h-full w-full [&_img]:object-[50%_20%]" /> : <span>{initials(name)}</span>}
    </span>
  )
}

const ROLES: Record<Role, string> = { author: 'Auteur', artist: 'Artiste', narrator: 'Narration', host: 'Animation', guest: 'Invité' }
const MANY: Record<Role, string> = { author: 'Auteurs', artist: 'Artistes', narrator: 'Narrateurs', host: 'Animateurs', guest: 'Invités' }
export const roleName = (r: Role) => t(ROLES[r])
export const rolesName = (r: Role) => t(MANY[r])

export interface Maker { id: number; name: string; portrait: string | null; blurhash: string | null; roles: Role[] }
/** One entry for each person: a mangaka who writes and draws is one badge. */
export function together(people: Credited[]): Maker[] {
  const by = new Map<number, Maker>()
  for (const p of people) { const m = by.get(p.id); if (!m) by.set(p.id, { ...p, roles: [p.role] }); else if (!m.roles.includes(p.role)) m.roles.push(p.role) }
  return [...by.values()]
}

/**
 * Who made it, next to the title: a face and a name, that open the page of the person. `names` is what is written on the book, for when the people are
 * not known yet or the device is offline. `onAdd` is there for an administrator.
 */
export function Makers({ people, names, onAdd, max = 4 }: { people?: Credited[]; names: [Role, string | null | undefined][]; onAdd?: () => void; max?: number }) {
  const all = people && people.length > 0 ? together(people) : null
  const plain = all ? [] : names.flatMap(([role, list]) => (list ?? '').split(/[,;]/).map(n => n.trim()).filter(Boolean).map(name => ({ role, name })))
  const what = (roles: Role[]) => (roles[0] === 'author' ? (roles.length > 1 ? roles.map(roleName).join(', ') : null) : roles.map(roleName).join(', '))
  const count = all?.length ?? plain.length
  if (count === 0 && !onAdd) return null
  return (
    <div className="makers">
      {all?.slice(0, max).map(m => (
        <Link key={m.id} to="/person/$id" params={{ id: String(m.id) }} className="maker">
          <Portrait name={m.name} k={m.portrait} hash={m.blurhash} size={34} className="shrink-0" />
          <span className="truncate">{m.name}</span>{what(m.roles) && <small>{what(m.roles)}</small>}
        </Link>
      ))}
      {plain.slice(0, max).map(p => <span key={p.role + p.name} className="maker"><Portrait name={p.name} k={null} size={34} className="shrink-0" /><span className="truncate">{p.name}</span>{p.role !== 'author' && <small>{roleName(p.role)}</small>}</span>)}
      {count > max && <button className="maker maker-more" onClick={() => document.getElementById('people')?.scrollIntoView({ behavior: 'smooth', block: 'center' })}>+{count - max}</button>}
      {onAdd && (count === 0
        ? <button className="maker maker-add" onClick={onAdd}><Plus size={17} />{t('Ajouter un auteur')}</button>
        : <button className="maker maker-add maker-more" onClick={onAdd} title={t('Auteurs et artistes')} aria-label={t('Auteurs et artistes')}><Plus size={17} /></button>)}
    </div>
  )
}

/** The people of a book: who wrote it, who drew it, who reads it, who was invited. */
export function PeopleRow({ people }: { people: Credited[] }) {
  if (people.length === 0) return null
  // One role only: said once, in the title.
  const kinds = [...new Set(people.map(p => p.role))]
  return (
    <Row inside id="people" title={kinds.length === 1 ? rolesName(kinds[0]) : kinds.map((k, n) => (n === 0 ? rolesName(k) : rolesName(k).toLocaleLowerCase())).join(', ')}>
        {together(people).map(p => (
          <Link key={p.id} to="/person/$id" params={{ id: String(p.id) }} className="person w-24 text-center">
            <Portrait name={p.name} k={p.portrait} hash={p.blurhash} size={84} className="mx-auto" />
            <span className="mt-2.5 line-clamp-2 text-[.88rem] font-semibold leading-tight">{p.name}</span>
            {kinds.length > 1 && <span className="mt-0.5 block text-[.8rem] leading-tight text-dim">{p.roles.map(roleName).join(', ')}</span>}
          </Link>
        ))}
    </Row>
  )
}

export function PersonPoster({ p }: { p: PersonCard }) {
  return (
    <Link to="/person/$id" params={{ id: String(p.id) }} className="person block text-center">
      <Portrait name={p.name} k={p.portrait} hash={p.blurhash} size="100%" className="aspect-square !h-auto text-3xl" />
      <span className="mt-3 line-clamp-2 text-[.94rem] font-semibold leading-snug">{p.name}</span>
      <span className="mt-0.5 block text-[.82rem] text-dim">{tn('{n} livre', '{n} livres', p.books)}</span>
    </Link>
  )
}

/** "Bram Stoker, Alan Cumming" with a link for each name that has a page. */
export function NameLinks({ names, people, role, max = 9 }: { names: string; people?: Credited[]; role: Role; max?: number }) {
  const key = (s: string) => s.normalize('NFD').replace(/[^\p{L}\p{N}]/gu, '').toLowerCase()
  const mine = (people ?? []).filter(p => p.role === role)
  const list = names.split(/[,;]/).map(s => s.trim()).filter(Boolean).slice(0, max)
  return <>{list.map((n, i) => {
    const p = mine.find(x => key(x.name) === key(n)) ?? (list.length === 1 && mine.length === 1 ? mine[0] : undefined)
    return <span key={n + i}>{i > 0 && ', '}{p ? <Link to="/person/$id" params={{ id: String(p.id) }} className="hover:text-accent hover:underline">{p.name}</Link> : n}</span>
  })}</>
}
