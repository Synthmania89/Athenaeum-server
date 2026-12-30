import { useLayoutEffect, useRef, useState, type ReactNode } from 'react'
import { useCardSize } from '../cardSize'

/**
 * How many covers stand side by side, and the room between them. The size chosen in the profile is what is aimed at: the number of columns that comes closest to it is
 * taken, then the covers share the width, so that they can never touch. The room between them grows with them. On a phone there are two, up to the largest sizes.
 */
export function fitCards(width: number, square: boolean, scale: number, base?: number) {
  const small = window.innerWidth < 640
  const want = (base ?? (small ? (square ? 156 : 144) : square ? 184 : 164)) * scale
  const gap = Math.round((small ? 14 : 20) * (.55 + .45 * scale))
  const cols = Math.max(1, Math.round((width + gap) / (want + gap)))
  // Alone in its row, a cover does not become a wall.
  const real = Math.min((width - gap * (cols - 1)) / cols, want * 1.45)
  return { cols, gap, real, rowGap: Math.round(gap * 1.4) }
}

/** Covers in rows, each as wide as its column. Every child is a card, or an element with a card inside. */
export function CardGrid({ square = false, base, className = '', children }: { square?: boolean; base?: number; className?: string; children: ReactNode }) {
  const box = useRef<HTMLDivElement>(null), scale = useCardSize()
  const [width, setWidth] = useState(0)
  useLayoutEffect(() => {
    const el = box.current
    if (!el) return
    const look = () => setWidth(el.clientWidth); look()
    const ro = new ResizeObserver(look); ro.observe(el)
    return () => ro.disconnect()
  }, [])
  const f = fitCards(width || 1200, square, scale, base)
  return <div ref={box} className={`card-grid ${className}`} style={{ gridTemplateColumns: `repeat(${f.cols}, minmax(0, ${Math.round(f.real * 100) / 100}px))`, columnGap: f.gap, rowGap: f.rowGap }}>{children}</div>
}
