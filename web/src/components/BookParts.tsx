import { useLayoutEffect, useRef, useState, type ReactNode } from 'react'
import { useSyncExternalStore } from 'react'
import { useLook } from '../cardSize'
import { t } from '../i18n'
import { savePref } from '../userPrefs'

const KEY = 'ath.book.page'
export type BookWay = 'long' | 'tabs'
const listen = (f: () => void) => { window.addEventListener('ath:prefs', f); return () => window.removeEventListener('ath:prefs', f) }
const said = () => { try { return localStorage.getItem(KEY) ?? '' } catch { return '' } }
/** The page of a book, from top to bottom, or in tabs that fit on the screen. Who likes compact pages gets the tabs until they say otherwise. */
export function useBookWay(): [BookWay, (v: BookWay) => void] {
  const own = useSyncExternalStore(listen, said), { density } = useLook()
  return [own === 'long' || own === 'tabs' ? own : density === 'compact' ? 'tabs' : 'long', v => savePref(KEY, v)]
}

export interface BookPart { id: string; name: string; body: ReactNode }
/** Every part is drawn, and those where nothing came are not named: what is in them is asked for on the way, or comes from a plugin. */
export function BookParts({ parts }: { parts: BookPart[] }) {
  const [way] = useBookWay(), box = useRef<HTMLDivElement>(null), [full, setFull] = useState<string[]>([]), [on, setOn] = useState(parts[0].id)
  useLayoutEffect(() => {
    const el = box.current; if (!el) return
    const look = () => { const now = [...el.children].filter(c => (c as HTMLElement).dataset.part && [...c.children].some(x => x.childElementCount > 0 || x.textContent!.trim())).map(c => (c as HTMLElement).dataset.part!); setFull(was => was.join() === now.join() ? was : now) }
    look(); const o = new MutationObserver(look); o.observe(el, { childList: true, subtree: true }); return () => o.disconnect()
  }, [])
  const tabs = way === 'tabs', shown = full.includes(on) ? on : full[0] ?? parts[0].id, named = parts.filter(p => full.includes(p.id))
  return (
    <div className={tabs ? 'book-tabs' : undefined}>
      {tabs && named.length > 1 && <div className="segments mb-6" role="tablist">{named.map(p => <button key={p.id} role="tab" aria-selected={shown === p.id} onClick={() => setOn(p.id)}>{t(p.name)}</button>)}</div>}
      <div ref={box}>{parts.map(p => <div key={p.id} data-part={p.id} hidden={tabs && p.id !== shown}>{p.body}</div>)}</div>
    </div>
  )
}
