import { Link } from '@tanstack/react-router'
import { ChevronLeft, ChevronRight } from 'lucide-react'
import { useEffect, useRef, useState, type ReactNode } from 'react'
import { t } from '../i18n'

/** A titled row that scrolls sideways; its two arrows show when there is more to see. `inside`: in a column of a page, which has its own margins. */
export function Row({ id, title, to, params, search, inside, children }: { id?: string; title: ReactNode; to?: string; params?: Record<string, string>; search?: Record<string, string>; inside?: boolean; children: ReactNode }) {
  const ref = useRef<HTMLDivElement>(null)
  const [more, setMore] = useState(false)
  useEffect(() => {
    const el = ref.current
    if (!el) return
    const look = () => setMore(el.scrollWidth > el.clientWidth + 4)
    look()
    const ro = new ResizeObserver(look)
    ro.observe(el)
    return () => ro.disconnect()
  }, [children])
  // Opened on the one that counts: the book of this page, in a series of forty.
  useEffect(() => {
    const el = ref.current, on = el?.querySelector<HTMLElement>('[aria-current=true]')
    if (!el || !on) return
    const a = on.getBoundingClientRect(), b = el.getBoundingClientRect()
    if (a.right > b.right || a.left < b.left) el.scrollBy({ left: a.left - b.left - (b.width - a.width) / 2 })
  }, [])
  const scroll = (dir: number) => { const el = ref.current; if (el) el.scrollBy({ left: dir * (getComputedStyle(el).direction === 'rtl' ? -1 : 1) * el.clientWidth * 0.85, behavior: 'smooth' }) }
  return (
    <section id={id} className={inside ? 'mt-10' : 'mb-9'}>
      <div className={`mb-3.5 flex items-center justify-between gap-4 ${inside ? '' : 'px-4 sm:px-8'}`}>
        <h2 className="sect-title min-w-0">
          {to ? <Link to={to} params={params} search={search as never} className="group/title inline-flex items-center gap-1.5 hover:text-accent">{title}<ChevronRight size={19} className="flip shrink-0 text-dim transition group-hover/title:text-accent" /></Link> : title}
        </h2>
        {more && (
          <div className="hidden shrink-0 gap-1.5 sm:flex">
            <button className="btn btn-ghost btn-icon h-9 w-9" onClick={() => scroll(-1)} aria-label={t('Précédent')}><ChevronLeft size={18} className="flip" /></button>
            <button className="btn btn-ghost btn-icon h-9 w-9" onClick={() => scroll(1)} aria-label={t('Suivant')}><ChevronRight size={18} className="flip" /></button>
          </div>
        )}
      </div>
      {/* Room above and below the covers, for the one that lifts. */}
      <div ref={ref} className={`row-scroll -my-3 py-3 ${inside ? '-mx-1.5 scroll-px-1.5 px-1.5' : 'scroll-px-4 px-4 sm:scroll-px-8 sm:px-8'}`}>{children}</div>
    </section>
  )
}
