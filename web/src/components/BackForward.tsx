import { ChevronLeft, ChevronRight } from 'lucide-react'
import { useSyncExternalStore } from 'react'
import { t } from '../i18n'

// A browser has its own buttons to go back and forward. The Windows and Linux apps, and the site installed as an app, have none: these are theirs.

const platform = (window as unknown as { AthenaeumApp?: { platform?: string } }).AthenaeumApp?.platform
const inApp = platform === 'windows' || platform === 'linux'
const needed = inApp || (platform == null && matchMedia('(display-mode: standalone) and (pointer: fine)').matches)

type History = { back: () => void; forward: () => void; location: { state: unknown }; subscribe: (on: (e: { action: { type: string } }) => void) => () => void }

/** Where we are among the pages that were opened, and which one was the last. Kept while the window is open: a page may be loaded again. */
const KEY = 'ath.nav.last'
let place = { at: 0, last: 0 }, pages: History | null = null
const watchers = new Set<() => void>()
const index = () => (pages?.location.state as { __TSR_index?: number } | undefined)?.__TSR_index ?? 0
function moved(last: number) {
  place = { at: index(), last: Math.max(index(), last) }
  try { sessionStorage.setItem(KEY, String(place.last)) } catch { /* off */ }
  watchers.forEach(f => f())
}
const go = (way: -1 | 1) => { if (way < 0 ? place.at > 0 : place.at < place.last) { if (way < 0) pages?.back(); else pages?.forward() } }

/** Alt and an arrow, and the two buttons on the side of a mouse, as in a browser. Everywhere in the app, also in a book. */
export function followPages(history: History) {
  if (!needed) return
  pages = history
  let kept = 0
  try { kept = Number(sessionStorage.getItem(KEY)) || 0 } catch { /* off */ }
  moved(kept)
  // A new page forgets those that were ahead.
  history.subscribe(({ action }) => moved(action.type === 'PUSH' ? 0 : place.last))
  if (!inApp) return
  window.addEventListener('keydown', e => {
    if (!e.altKey || e.ctrlKey || e.metaKey || e.shiftKey || (e.key !== 'ArrowLeft' && e.key !== 'ArrowRight')) return
    e.preventDefault(); e.stopImmediatePropagation(); go(e.key === 'ArrowLeft' ? -1 : 1)
  }, true)
  // 3 and 4 are the side buttons. The web view may know them too: it is stopped, so that one click is one page.
  for (const name of ['mousedown', 'auxclick'] as const) window.addEventListener(name, e => { if (e.button === 3 || e.button === 4) e.preventDefault() }, true)
  window.addEventListener('mouseup', e => { if (e.button !== 3 && e.button !== 4) return; e.preventDefault(); e.stopImmediatePropagation(); go(e.button === 3 ? -1 : 1) }, true)
}

export function BackForward() {
  const { at, last } = useSyncExternalStore(f => { watchers.add(f); return () => watchers.delete(f) }, () => place)
  if (!needed) return null
  const back = t('Page précédente'), on = t('Page suivante')
  return (
    <div className="flex shrink-0 items-center">
      <button type="button" className="btn btn-icon h-10 w-9 hover:bg-fg/10" disabled={at <= 0} onClick={() => go(-1)} title={`${back} (Alt+←)`} aria-label={back}><ChevronLeft size={22} className="flip" /></button>
      <button type="button" className="btn btn-icon h-10 w-9 hover:bg-fg/10" disabled={at >= last} onClick={() => go(1)} title={`${on} (Alt+→)`} aria-label={on}><ChevronRight size={22} className="flip" /></button>
    </div>
  )
}
