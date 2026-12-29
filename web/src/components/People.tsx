import { Link } from '@tanstack/react-router'
import { Plus, X } from 'lucide-react'
import type { ReactNode } from 'react'
import type { Credited, PersonCard, Role } from '../api'
import { t, tn } from '../i18n'
import { Img } from './Img'
import { Row } from './Row'

const initials = (name: string) => { const w = name.split(/\s+/).filter(Boolean); return ((w[0]?.[0] ?? '') + (w.length > 1 ? w[w.length - 1][0] : '')).toUpperCase() }

/** A round portrait; without one, the initials on the colours of the theme. */
export function Portrait({ name, k, hash, size, className = '', studio }: { name: string; k: string | null; hash?: string | null; size: number | string; className?: string; /** A sign rather than a face. */ studio?: boolean }) {
  return (
    <span className={`portrait ${studio ? 'portrait-studio' : ''} ${className}`} style={{ width: size, height: size }} aria-hidden>
      {k ? <Img k={k} hash={hash} width={typeof size === 'number' && size <= 100 ? 200 : 400} className="h-full w-full [&_img]:object-[50%_20%]" /> : <span>{initials(name)}</span>}
    </span>
  )
}

const ROLES: Record<Role, string> = { author: 'Auteur', artist: 'Artiste', narrator: 'Narration', host: 'Animation', guest: 'Invité', studio: 'Studio' }
const MANY: Record<Role, string> = { author: 'Auteurs', artist: 'Artistes', narrator: 'Narrateurs', host: 'Animateurs', guest: 'Invités', studio: 'Studios' }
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
 * The people of a book: who wrote it, who drew it, who reads it, who was invited. `names` is what is written on the book, for when the people are not
 * known yet or the device is offline. `onAdd` is there for an administrator.
 */
export function PeopleRow({ people, names, onAdd, onOut }: { people?: Credited[]; names: [Role, string | null | undefined][]; onAdd?: () => void; /** For an administrator: the X on somebody. */ onOut?: (p: Maker) => void }) {
  const known = people && people.length > 0 ? together(people) : null
  const written = known ? [] : names.flatMap(([role, list]) => (list ?? '').split(/[,;]/).map(n => n.trim()).filter(Boolean).map(name => ({ role, name })))
  // One role only: said once, in the title.
  const kinds = [...new Set(known ? people!.map(p => p.role) : written.map(p => p.role))]
  if (kinds.length === 0 && !onAdd) return null
  const face = (name: string, k: string | null, hash: string | null, roles: Role[]) => <>
    <Portrait name={name} k={k} hash={hash} size={84} className="mx-auto" />
    <span className="mt-2.5 line-clamp-2 text-[.88rem] font-semibold leading-tight">{name}</span>
    {kinds.length > 1 && <span className="mt-0.5 block text-[.8rem] leading-tight text-dim">{roles.map(roleName).join(', ')}</span>}
  </>
  return (
    <Row inside id="people" title={kinds.length < 2 ? rolesName(kinds[0] ?? names[0][0]) : kinds.map((k, n) => (n === 0 ? rolesName(k) : rolesName(k).toLocaleLowerCase())).join(', ')}>
      {known?.map(p => <div key={p.id} className="person-out"><Link to="/person/$id" params={{ id: String(p.id) }} className="person w-24 text-center">{face(p.name, p.portrait, p.blurhash, p.roles)}</Link>
        {onOut && <button type="button" onClick={() => onOut(p)} title={t('Retirer {name}', { name: p.name })} aria-label={t('Retirer {name}', { name: p.name })}><X size={14} /></button>}</div>)}
      {written.map(p => <span key={p.role + p.name} className="w-24 text-center">{face(p.name, null, null, [p.role])}</span>)}
      {onAdd && (
        <button className="person person-add w-24 text-center" onClick={onAdd}>
          <span className="portrait mx-auto" style={{ width: 84, height: 84 }} aria-hidden><Plus size={26} /></span>
          <span className="mt-2.5 block text-[.88rem] font-semibold leading-tight text-dim">{t('Ajouter')}</span>
        </button>
      )}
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

/** The people in the panel of facts, one line for each role, with a link when they have a page. `names`: what is written on the book, until they are known. */
export function peopleRows(people: Credited[] | undefined, names: [Role, string | null | undefined][]): [string, ReactNode][] {
  return names.map(([role, list]) => {
    const known = (people ?? []).filter(p => p.role === role)
    const written = (list ?? '').split(/[,;]/).map(n => n.trim()).filter(Boolean)
    const some = known.length > 0 ? known.slice(0, 6).map(p => <Link key={p.id} to="/person/$id" params={{ id: String(p.id) }} className="hover:text-accent hover:underline">{p.name}</Link>) : written.slice(0, 6).map(n => <span key={n}>{n}</span>)
    return [rolesName(role), some.length > 0 && <>{some.map((x, i) => <span key={i}>{i > 0 && ', '}{x}</span>)}</>]
  })
}
