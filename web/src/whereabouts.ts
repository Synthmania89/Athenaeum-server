// Back to a page is back to the same place in it: as far down, and with each shelf where it was. A page is often short at first, until its books are there: it is
// tried again for a moment, and given up as soon as somebody moves the page.

interface Place { y: number; lanes: Record<string, number> }
interface History { location: { state: unknown }; subscribe: (on: (e: { action: { type: string } }) => void) => () => void }

const places = new Map<string, Place>()
const LANES = '.lane-run, .row-scroll'
const names = () => { const seen: Record<string, number> = {}; return [...document.querySelectorAll<HTMLElement>(LANES)].map(el => { const n = el.getAttribute('aria-label') ?? ''; seen[n] = (seen[n] ?? 0) + 1; return [`${n}#${seen[n]}`, el] as const }) }

export function rememberPlaces(history: History) {
  const key = () => { const s = history.location.state as { __TSR_key?: string; key?: string }; return s?.__TSR_key ?? s?.key ?? '' }
  let here = key(), frame = 0, back = 0
  const keep = () => {
    frame = 0
    if (back) return
    const lanes: Place['lanes'] = {}
    for (const [n, el] of names()) if (el.scrollLeft) lanes[n] = el.scrollLeft
    places.set(here, { y: window.scrollY, lanes })
    if (places.size > 60) places.delete(places.keys().next().value!)
  }
  window.addEventListener('scroll', () => { if (!frame && !back) frame = requestAnimationFrame(keep) }, { capture: true, passive: true })

  const stop = () => { clearInterval(back); back = 0 }
  for (const e of ['wheel', 'touchstart', 'pointerdown', 'keydown']) window.addEventListener(e, stop, { capture: true, passive: true })

  history.subscribe(({ action }) => {
    cancelAnimationFrame(frame); frame = 0; stop()
    here = key()
    const to = places.get(here)
    if (!to || action.type === 'PUSH' || action.type === 'REPLACE') return
    const until = performance.now() + 2500, done = new Set<string>()
    back = window.setInterval(() => {
      for (const [n, el] of names()) {
        const x = to.lanes[n]
        if (x == null || done.has(n) || el.scrollWidth - el.clientWidth < Math.abs(x) - 2) continue
        el.style.scrollBehavior = 'auto'; el.scrollLeft = x; el.style.scrollBehavior = ''; done.add(n)
      }
      const room = document.documentElement.scrollHeight - window.innerHeight
      if (Math.abs(window.scrollY - to.y) > 1 && room >= to.y - 2) window.scrollTo({ top: to.y, behavior: 'instant' })
      if (performance.now() > until) stop()
    }, 40)
  })
}
