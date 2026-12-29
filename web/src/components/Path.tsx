import { Link } from '@tanstack/react-router'
import { ChevronRight } from 'lucide-react'
import type { GroupLink } from '../api'
import { t } from '../i18n'

/** Where a page is: its library, then the author, the studio or the collection it is in. Each one is a page. */
export function Path({ library, within }: { library: { id: number; name: string }; within: GroupLink[] }) {
  return (
    <nav className="path" aria-label={t('Où il se trouve')}>
      <Link to="/library/$id" params={{ id: String(library.id) }}>{library.name}</Link>
      {[...within].reverse().map(g => <span key={g.id}><ChevronRight size={15} className="flip" aria-hidden />{g.personId != null
        ? <Link to="/person/$id" params={{ id: String(g.personId) }}>{g.name}</Link>
        : <Link to="/group/$id" params={{ id: String(g.id) }}>{g.name}</Link>}</span>)}
    </nav>
  )
}
