import { GripVertical } from 'lucide-react'
import { useRef, useState, type KeyboardEvent, type PointerEvent, type ReactNode } from 'react'
import { t } from '../i18n'

export interface Ordered { key: string; label: ReactNode; name: string; end?: ReactNode; dim?: boolean }

/** Lines that are put in order by dragging them, with a mouse or a finger. With the keyboard: the handle, then the arrows. */
export function OrderList({ items, onOrder }: { items: Ordered[]; onOrder: (keys: string[]) => void }) {
  const box = useRef<HTMLUListElement>(null)
  const [held, setHeld] = useState<string | null>(null)
  const keys = items.map(i => i.key)
  const put = (key: string, to: number) => {
    const from = keys.indexOf(key)
    if (from < 0 || to < 0 || to >= keys.length || from === to) return
    const next = keys.filter(k => k !== key)
    next.splice(to, 0, key)
    onOrder(next)
  }
  const down = (e: PointerEvent<HTMLButtonElement>, key: string) => { if (e.button > 0) return; e.currentTarget.setPointerCapture(e.pointerId); setHeld(key) }
  const move = (e: PointerEvent) => {
    if (!held || !box.current) return
    // Past the middle of a line, the one that is held takes its place.
    const lines = [...box.current.children] as HTMLElement[], at = keys.indexOf(held)
    const over = lines.findIndex(l => { const r = l.getBoundingClientRect(); return e.clientY >= r.top && e.clientY < r.bottom })
    if (over < 0 || over === at) return
    const r = lines[over].getBoundingClientRect()
    if (over > at ? e.clientY > r.top + r.height / 2 : e.clientY < r.top + r.height / 2) put(held, over)
  }
  const key = (e: KeyboardEvent, k: string) => {
    if (e.key !== 'ArrowUp' && e.key !== 'ArrowDown') return
    e.preventDefault()
    put(k, keys.indexOf(k) + (e.key === 'ArrowUp' ? -1 : 1))
  }
  return (
    <ul ref={box} className="order">
      {items.map(i => (
        <li key={i.key} data-held={held === i.key} data-dim={i.dim}>
          <button type="button" className="order-grip" aria-label={`${i.name} : ${t('glisser, ou flèches haut et bas')}`} title={t('Glisser pour changer l\'ordre')}
            onPointerDown={e => down(e, i.key)} onPointerMove={move} onPointerUp={() => setHeld(null)} onPointerCancel={() => setHeld(null)} onKeyDown={e => key(e, i.key)}><GripVertical size={17} /></button>
          <span className="min-w-0 flex-1">{i.label}</span>{i.end}
        </li>
      ))}
    </ul>
  )
}
