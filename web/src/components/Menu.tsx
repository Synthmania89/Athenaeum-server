import { MoreVertical, type LucideIcon } from 'lucide-react'
import { useEffect, useRef, useState, type ReactNode } from 'react'
import { t } from '../i18n'

export interface MenuLine { label: string; Icon?: LucideIcon; run: () => void; danger?: boolean; off?: boolean; hint?: string }
/** A "⋮" and what it opens. The lines are given in groups, with a line between them. The arrows and Escape work. */
export function DotsMenu({ groups, label, children, className = 'btn btn-ghost btn-icon h-9 w-9' }: { groups: (MenuLine | null | false | undefined)[][]; label?: string; children?: ReactNode; className?: string }) {
  const [open, setOpen] = useState<{ x: number; y: number; up: boolean } | null>(null), button = useRef<HTMLButtonElement>(null), box = useRef<HTMLDivElement>(null)
  useEffect(() => { if (!open) return; box.current?.querySelector<HTMLElement>('[role=menuitem]')?.focus({ preventScroll: true }); const close = () => setOpen(null); window.addEventListener('scroll', close, { passive: true }); window.addEventListener('resize', close); return () => { window.removeEventListener('scroll', close); window.removeEventListener('resize', close) } }, [open])
  const show = () => { const r = button.current!.getBoundingClientRect(), rtl = document.dir === 'rtl'; setOpen({ x: rtl ? r.left : innerWidth - r.right, y: r.bottom + 6 > innerHeight * .62 ? innerHeight - r.top + 6 : r.bottom + 6, up: r.bottom + 6 > innerHeight * .62 }) }
  const move = (e: React.KeyboardEvent) => {
    if (e.key === 'Escape') { e.stopPropagation(); setOpen(null); button.current?.focus(); return }
    if (e.key !== 'ArrowDown' && e.key !== 'ArrowUp') return
    e.preventDefault(); const all = [...box.current!.querySelectorAll<HTMLElement>('[role=menuitem]:not(:disabled)')], n = all.indexOf(document.activeElement as HTMLElement)
    all[(n + (e.key === 'ArrowDown' ? 1 : -1) + all.length) % all.length]?.focus()
  }
  const some = groups.map(g => g.filter((x): x is MenuLine => !!x)).filter(g => g.length)
  if (!some.length) return null
  return (
    <>
      <button ref={button} type="button" className={className} aria-haspopup="menu" aria-expanded={!!open} title={label ?? t('Plus')} aria-label={label ?? t('Plus')} onClick={e => { e.preventDefault(); e.stopPropagation(); if (open) setOpen(null); else show() }}>{children ?? <MoreVertical size={18} />}</button>
      {open && <div className="fixed inset-0 z-[65] max-sm:bg-black/50" onClick={e => { e.preventDefault(); e.stopPropagation(); setOpen(null) }}>
        <div ref={box} role="menu" className="dots pop fade-in" onKeyDown={move} style={innerWidth < 640 ? undefined : { [document.dir === 'rtl' ? 'left' : 'right']: Math.max(8, open.x), [open.up ? 'bottom' : 'top']: open.y }}>
          {some.map((g, i) => <div key={i} role="group">{g.map(l => <button key={l.label} type="button" role="menuitem" disabled={l.off} title={l.hint} className={`entry ${l.danger ? 'entry-danger' : ''}`} onClick={e => { e.preventDefault(); e.stopPropagation(); setOpen(null); l.run() }}>{l.Icon && <l.Icon size={17} />}{l.label}</button>)}</div>)}
        </div>
      </div>}
    </>
  )
}
