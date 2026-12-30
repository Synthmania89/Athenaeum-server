import { ChevronDown } from 'lucide-react'
import { useEffect, useRef, useState, type ReactNode } from 'react'

const KEY = 'ath.folds'
const kept = (): Record<string, boolean> => { try { return JSON.parse(localStorage.getItem(KEY) ?? '{}') as Record<string, boolean> } catch { return {} } }
/** Which lines are open is a matter of this device: it is not sent anywhere. */
const keep = (id: string, open: boolean) => { try { localStorage.setItem(KEY, JSON.stringify({ ...kept(), [id]: open })) } catch { /* off */ } }

/**
 * A line that opens: what it is, what is chosen, and the rest only when somebody wants it. What is closed is not drawn, so that a page may hold a
 * hundred themes and stay light. `asked`: the address of the page points at it.
 */
export function Fold({ id, icon, title, value, children, asked, inside, start }: { id: string; icon?: ReactNode; title: ReactNode; value?: ReactNode; children: ReactNode; asked?: boolean; /** A line of a line. */ inside?: boolean; /** Open until it is closed. */ start?: boolean }) {
  const [open, setOpen] = useState(() => asked || (kept()[id] ?? start ?? false)), box = useRef<HTMLElement>(null)
  useEffect(() => {
    if (!asked) return
    setOpen(true)
    // The bar at the top covers the first lines of the page.
    requestAnimationFrame(() => { const top = box.current?.getBoundingClientRect().top ?? 0; if (top < 90 || top > window.innerHeight * .7) window.scrollBy({ top: top - 110, behavior: 'smooth' }) })
  }, [asked])
  return (
    <section ref={box} id={`fold-${id}`} className={inside ? 'fold fold-in' : 'fold surface'} data-open={open}>
      <button type="button" className="fold-head" aria-expanded={open} aria-controls={`fold-${id}-body`} onClick={() => { keep(id, !open); setOpen(!open) }}>
        {icon && <span className="text-accent">{icon}</span>}
        <span className="fold-title">{title}</span>
        {value != null && <span className="fold-value">{value}</span>}
        <ChevronDown size={18} className="fold-arrow" />
      </button>
      {open && <div id={`fold-${id}-body`} className="fold-body">{children}</div>}
    </section>
  )
}
