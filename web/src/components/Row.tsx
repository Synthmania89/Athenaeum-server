import { Link } from '@tanstack/react-router'
import { ChevronLeft, ChevronRight } from 'lucide-react'
import { useRef, type ReactNode } from 'react'
import { t } from '../i18n'

/** A titled horizontal row with arrow buttons. */
export function Row({ title, to, params, children }: { title: string; to?: string; params?: Record<string, string>; children: ReactNode }) {
  const ref = useRef<HTMLDivElement>(null)
  const scroll = (dir: number) => ref.current?.scrollBy({ left: dir * ref.current.clientWidth * 0.85, behavior: 'smooth' })
  return (
    <section className="group/row mb-8">
      <div className="mb-3 flex items-center justify-between px-4 sm:px-8">
        {to
          ? <Link to={to} params={params} className="flex items-center gap-1 text-lg font-bold text-fg hover:text-accent sm:text-xl">{title}<ChevronRight size={20} /></Link>
          : <h2 className="text-lg font-bold text-fg sm:text-xl">{title}</h2>}
        <div className="hidden gap-1 opacity-0 transition-opacity group-hover/row:opacity-100 sm:flex">
          <button className="btn btn-ghost btn-icon h-8 w-8" onClick={() => scroll(-1)} aria-label={t('Précédent')}><ChevronLeft size={18} /></button>
          <button className="btn btn-ghost btn-icon h-8 w-8" onClick={() => scroll(1)} aria-label={t('Suivant')}><ChevronRight size={18} /></button>
        </div>
      </div>
      <div ref={ref} className="row-scroll scroll-px-4 px-4 sm:scroll-px-8 sm:px-8">{children}</div>
    </section>
  )
}
