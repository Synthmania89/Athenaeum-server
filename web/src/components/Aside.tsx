import { X } from 'lucide-react'
import { useEffect, useRef, useSyncExternalStore } from 'react'
import { ext, useExt, type AsideTool, type Beside } from '../ext'
import { t } from '../i18n'
import { Svg } from './ExtSlots'

// What a plugin puts beside a book that is open or that is listened to: a map, the people of the story. One at a time. In a reader the page makes room
// for it, at its side on a wide screen and above it on a phone, so that both are read together.

let open: { id: string; tool: AsideTool; at: Beside } | null = null
const subs = new Set<() => void>()
const set = (v: typeof open) => { open = v; subs.forEach(s => s()) }
const useOpen = () => useSyncExternalStore(cb => { subs.add(cb); return () => { subs.delete(cb) } }, () => open)

/** The buttons for it, in the bar of a reader or of the player. */
export function AsideButtons({ at, className, size = 19 }: { at: Beside; className: string; size?: number }) {
  useExt(); const now = useOpen()
  return <>{ext.tools(at).map(([id, tool]) => { const on = now?.id === id && now.at.where === at.where; return (
    <button key={id} type="button" className={`${className} ${on ? 'text-accent' : ''}`} aria-pressed={on} title={tool.label} aria-label={tool.label} onClick={() => set(on ? null : { id, tool, at })}><span className="ath-tool" style={{ width: size, height: size }}><Svg html={tool.icon} /></span></button>) })}</>
}

export function AsideHost({ where, itemId }: { where: Beside['where']; itemId: number | null }) {
  const now = useOpen(), shown = now?.at.where === where && now.at.itemId === itemId ? now : null, box = useRef<HTMLDivElement>(null)
  useEffect(() => {
    if (!shown || !box.current) return
    const el = box.current; el.replaceChildren(); let end: void | (() => void)
    try { end = shown.tool.render(el, shown.at, () => set(null)) } catch (e) { console.warn('[Athenaeum plugin] aside', e) }
    return () => { if (typeof end === 'function') end() }
  }, [shown])
  useEffect(() => { document.documentElement.dataset.aside = shown ? where : ''; return () => { document.documentElement.dataset.aside = '' } }, [shown, where])
  // Another book, or another page: it closes.
  useEffect(() => () => { if (open?.at.where === where) set(null) }, [where, itemId])
  if (!shown) return null
  return (
    <aside className="aside" data-where={where} aria-label={shown.tool.label} onKeyDown={e => { if (e.key === 'Escape') { e.stopPropagation(); set(null) } }}>
      <header><Svg html={shown.tool.icon} /><b>{shown.tool.label}</b><button type="button" onClick={() => set(null)} title={t('Fermer')} aria-label={t('Fermer')}><X size={18} /></button></header>
      <div ref={box} className="aside-body" />
    </aside>
  )
}
