// ================================================================== the boxes of the page, and what gathers on them
// Nothing is added to the page: a box that is recognised gets an attribute, and the style sheet draws the pile on its free ::before or
// ::after. It works from what the box looks like (round corners, a background, a border), so it also finds those of other plugins.

const Ledges = (() => {
  const SKIP = 'button, input, select, textarea, label, svg, img, canvas, nav, header, footer, dialog, video, table, pre, [role=dialog], [role=menu], [role=tablist], .bar, .deck, .dock, .pop, .segments, .letters, .chip, .ath-badges, [data-no-seasons]'
  const FORMS = [[0, 0], [0, 38], [26, 0], [0, 0], [8, 20], [0, 0], [44, 0]]   // hundredths left bare on each side
  const known = new Map(), on = new Map()   // class names already judged; boxes that carry a pile
  let seen = null, watch = null, active = false, timer = 0, queue = [], busy = 0, small = 0

  const clear = c => !c || c === 'transparent' || /,\s*0\)$|\/\s*0\)$/.test(c)
  /** Does something of this class look like a box? Asked once for each class: the answer is the same for all. */
  function boxy(el) {
    const key = `${el.tagName} ${typeof el.className === 'string' ? el.className : ''}`
    let v = known.get(key)
    if (v !== undefined) return v
    if (el.classList.contains('card-img')) v = true
    else {
      const s = getComputedStyle(el)
      v = parseFloat(s.borderTopLeftRadius) >= 6 && !s.borderTopLeftRadius.includes('%') && s.position !== 'fixed' && s.display !== 'inline' && s.display !== 'contents'
        && (!clear(s.backgroundColor) || s.backgroundImage !== 'none' || (parseFloat(s.borderTopWidth) > 0 && !clear(s.borderTopColor) && s.borderTopStyle !== 'none'))
    }
    if (known.size > 4000) known.clear()
    known.set(key, v)
    return v
  }
  const free = (el, which) => { const c = getComputedStyle(el, `::${which}`).content; return c === 'none' || c === 'normal' }
  /** Where the pile of this box can be drawn: on the box itself, on the parent that has its shape, or inside when it cuts what sticks out. */
  function seat(el) {
    const s = getComputedStyle(el), cuts = s.overflowX !== 'visible' || s.overflowY !== 'visible', r = el.getBoundingClientRect()
    const side = e => (e.dataset.seasons ? null : free(e, 'after') ? 'after' : free(e, 'before') ? 'before' : null)
    // A box that is not positioned must not become the frame of children placed against something further up.
    const sits = (e, c) => c.position !== 'static' || ![...e.children].some(x => getComputedStyle(x).position === 'absolute')
    const radius = parseFloat(s.borderTopLeftRadius) || 0
    // Nothing stays on a ball or on a pill.
    if (radius > r.height * .4) return null
    if (!cuts && sits(el, s)) { const w = side(el); if (w) return { host: el, side: w, r, radius, still: s.position === 'static' } }
    const p = el.parentElement
    if (p && p.firstElementChild === el) {
      const q = p.getBoundingClientRect(), c = getComputedStyle(p)
      if (Math.abs(q.top - r.top) < 1.5 && Math.abs(q.width - r.width) < 2.5 && c.overflowX === 'visible' && c.display !== 'inline' && c.display !== 'contents' && sits(p, c)) {
        const w = side(p); if (w) return { host: p, side: w, r, radius, lifts: p.classList.contains('card'), still: c.position === 'static' }
      }
    }
    if (cuts && sits(el, s)) { const w = side(el); if (w) return { host: el, side: w, r, radius, inside: true, still: s.position === 'static' } }
    return null
  }
  /** Room above the box before something cuts: a row that scrolls sideways also cuts at its top. */
  function room(el, top) {
    for (let p = el.parentElement; p && p !== document.body; p = p.parentElement) {
      const s = getComputedStyle(p)
      if (s.overflowY !== 'visible' || s.overflowX !== 'visible') return top - p.getBoundingClientRect().top
    }
    return 99
  }
  const hash = s => { let n = 7; for (let i = 0; i < s.length; i++) n = (n * 31 + s.charCodeAt(i)) >>> 0; n = Math.imul(n ^ n >>> 15, 2246822519); return (n ^ n >>> 13) >>> 0 }

  function settle(entries) {
    const ready = []
    for (const e of entries) {
      const el = e.target
      if (!e.isIntersecting || !active) continue
      const b = e.boundingClientRect
      if (b.width < 84 || b.height < 54) { if (b.width) seen.unobserve(el); continue }
      seen.unobserve(el)
      if (on.has(el) || el.closest('[data-seasons]') || el.closest(SKIP)) continue
      const s = seat(el)
      if (!s) continue
      // One in seven stays bare: a street where the snow is not the same on every roof.
      const n = hash((el.closest('a')?.getAttribute('href') ?? '') + el.className + el.childElementCount + Math.round(b.width) + (el.closest('a') ? '' : el.textContent.slice(0, 40)))
      if (el.classList.contains('card-img') && n % 7 === 0) continue
      ready.push({ ...s, n, room: s.inside ? 0 : room(s.host, s.r.top) })
    }
    // Everything was read above, everything is written here: the browser works out the page once.
    for (const { host, side, radius, lifts, inside, still, n, room: up } of ready) {
      if (host.dataset.seasons) continue
      const top = inside ? 0 : Math.max(0, Math.min(12, Math.floor(up) - 1))
      host.style.setProperty('--fete-up', `${top}px`)
      // Some lie over the whole box, others on one side of it only.
      const edge = Math.round(Math.min(14, 2 + radius * .55)), [l, right] = FORMS[(n >>> 3) % FORMS.length]
      host.style.setProperty('--fete-l', `calc(${edge}px + ${l}%)`); host.style.setProperty('--fete-r', `calc(${edge}px + ${right}%)`)
      host.style.setProperty('--fete-x', `${-(n % 28) * 20}px`)
      host.dataset.seasons = side
      if (lifts) host.dataset.seasonsLift = ''
      if (still) host.dataset.seasonsStill = ''
      on.set(host, { up: top })
    }
    if (ready.length) later()
  }

  /** New pieces of page, looked at when the browser has a moment, a few hundred at a time. */
  function look(root) {
    if (!active || root.nodeType !== 1 || !root.isConnected) return
    queue.push(document.createTreeWalker(root, NodeFilter.SHOW_ELEMENT, { acceptNode: n => (n.matches(SKIP) ? NodeFilter.FILTER_REJECT : NodeFilter.FILTER_ACCEPT) }))
    busy ||= idle(work)
  }
  const idle = f => (window.requestIdleCallback ? requestIdleCallback(f, { timeout: 800 }) : setTimeout(() => f({ timeRemaining: () => 6 }), 60))
  function work(deadline) {
    busy = 0
    let n = 0
    while (queue.length) {
      const walker = queue[0]
      let el = walker.currentNode
      if (n++ > 60 && (n > 900 || deadline.timeRemaining() < 2)) { busy = idle(work); return }
      if (el.nodeType === 1 && el.isConnected && !el.matches(SKIP) && boxy(el)) seen.observe(el)
      if (!el.isConnected || !walker.nextNode()) queue.shift()
    }
  }

  /** The top edges on screen, for what falls. Read when the page rests, never while it scrolls. */
  function measure() {
    timer = 0
    if (!active) return
    const list = [], high = innerHeight
    for (const [host, m] of on) {
      if (!host.isConnected) { on.delete(host); continue }
      const r = host.getBoundingClientRect()
      if (r.bottom > 0 && r.top < high && r.width) list.push({ x1: r.left + 8, x2: r.right - 8, y: r.top - m.up * .3 })
    }
    const deck = document.querySelector('.deck')?.getBoundingClientRect()
    if (deck?.height) list.push({ x1: deck.left + 14, x2: deck.right - 14, y: deck.top - 1 })
    Sky.ledges(list)
  }
  const later = (ms = 250) => { if (active) { clearTimeout(timer); timer = setTimeout(measure, ms) } }
  window.addEventListener('scroll', () => later(200), { passive: true })
  window.addEventListener('resize', () => later(400))

  // The pointer brushes a box: a little falls off, and it gathers again.
  document.addEventListener('pointerover', e => {
    if (!active || e.pointerType !== 'mouse' || performance.now() - small < 250) return
    const host = e.target.closest?.('[data-seasons]')
    if (!host || host.dataset.seasonsShaken != null || host.contains(e.relatedTarget)) return
    small = performance.now()
    const r = host.getBoundingClientRect(), y = r.top
    if (host.dataset.seasonsLift == null && e.clientY > y + 46) return
    host.dataset.seasonsShaken = ''
    Sky.shake(r.left + 10, r.right - 10, y)
    setTimeout(() => { delete host.dataset.seasonsShaken }, 2600)
  }, { passive: true })

  return {
    start() {
      if (active) return
      active = true
      const root = document.getElementById('root') ?? document.body
      seen = new IntersectionObserver(settle, { rootMargin: '120px' })
      watch = new MutationObserver(list => { for (const m of list) for (const n of m.addedNodes) look(n); later(400) })
      watch.observe(root, { childList: true, subtree: true })
      look(root)
    },
    stop() {
      active = false; queue = []; clearTimeout(timer)
      seen?.disconnect(); watch?.disconnect()
      for (const host of on.keys()) { for (const k of ['seasons', 'seasonsLift', 'seasonsStill', 'seasonsShaken']) delete host.dataset[k]; for (const v of ['--fete-up', '--fete-l', '--fete-r', '--fete-x']) host.style.removeProperty(v) }
      on.clear(); Sky.ledges([])
    },
    measure: later,
    count: () => on.size,
  }
})()
