import { Link } from '@tanstack/react-router'
import type { Credited, PersonCard, Role } from '../api'
import { t, tn } from '../i18n'
import { Img } from './Img'

const initials = (name: string) => { const w = name.split(/\s+/).filter(Boolean); return ((w[0]?.[0] ?? '') + (w.length > 1 ? w[w.length - 1][0] : '')).toUpperCase() }

/** A round portrait; without one, the initials on the colours of the theme. */
export function Portrait({ name, k, hash, size, className = '' }: { name: string; k: string | null; hash?: string | null; size: number | string; className?: string }) {
  return (
    <span className={`portrait ${className}`} style={{ width: size, height: size }} aria-hidden>
      {k ? <Img k={k} hash={hash} width={typeof size === 'number' && size <= 100 ? 200 : 400} className="h-full w-full [&_img]:object-[50%_20%]" /> : <span>{initials(name)}</span>}
    </span>
  )
}

export const roleName = (r: Role) => t(r === 'narrator' ? 'Narration' : 'Auteur')

/** The people of a book: who wrote it, who reads it. */
export function PeopleRow({ people }: { people: Credited[] }) {
  if (people.length === 0) return null
  // One role only: said once, in the title.
  const two = new Set(people.map(p => p.role)).size > 1
  return (
    <section className="mt-9">
      <h2 className="sect-title mb-4">{two ? t('Auteurs et narrateurs') : people[0].role === 'narrator' ? t('Narrateurs') : t('Auteurs')}</h2>
      <div className="row-scroll -mx-1 gap-x-5 px-1 pb-1 pt-1">
        {people.map(p => (
          <Link key={`${p.role}${p.id}`} to="/person/$id" params={{ id: String(p.id) }} className="person w-24 text-center">
            <Portrait name={p.name} k={p.portrait} hash={p.blurhash} size={84} className="mx-auto" />
            <span className="mt-2.5 line-clamp-2 text-[.88rem] font-semibold leading-tight">{p.name}</span>
            {two && <span className="mt-0.5 block text-[.8rem] text-dim">{roleName(p.role)}</span>}
          </Link>
        ))}
      </div>
    </section>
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
  const list = names.split(',').map(s => s.trim()).filter(Boolean).slice(0, max)
  return <>{list.map((n, i) => {
    const p = mine.find(x => key(x.name) === key(n)) ?? (list.length === 1 && mine.length === 1 ? mine[0] : undefined)
    return <span key={n + i}>{i > 0 && ', '}{p ? <Link to="/person/$id" params={{ id: String(p.id) }} className="hover:text-accent hover:underline">{p.name}</Link> : n}</span>
  })}</>
}
