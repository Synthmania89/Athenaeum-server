// ------------------------------------------------------------------ a surface that is dragged and zoomed, with the mouse, the fingers or the keys

/**
 * `box` holds `world`, which is as large as `size()` says. Calls `on` after each move with the scale, for what must keep its size. Returns ways to look
 * at a place. A touch that did not move is given to `tap`, with its place from 0 to 1.
 */
function surface(box, world, size, { on = () => {}, tap = null, max = 14, whole = false } = {}) {
  let k = 1, x = 0, y = 0, min = 1, raf = 0, moving = false; const fingers = new Map(); let from = null, moved = 0
  const place = () => { raf = 0; world.style.transform = `translate(${x}px,${y}px) scale(${k})`; world.style.setProperty('--k', String(1 / k)); on(k / min, k) }
  const go = () => { raf ||= requestAnimationFrame(place) }
  const hold = () => { const [w, hh] = size(), bw = box.clientWidth, bh = box.clientHeight, W = w * k, H = hh * k, m = 60; x = W <= bw ? (bw - W) / 2 : clamp(x, bw - W - m, m); y = H <= bh ? (bh - H) / 2 : clamp(y, bh - H - m, m) }
  const fit = () => { const [w, hh] = size(); if (!box.clientWidth) return; min = Math.min(box.clientWidth / w, box.clientHeight / hh); const cover = Math.max(box.clientWidth / w, box.clientHeight / hh); k = whole ? min : Math.min(cover, min * 1.9); x = (box.clientWidth - w * k) / 2; y = (box.clientHeight - hh * k) / 2; hold(); go() }
  const zoom = (f, cx = box.clientWidth / 2, cy = box.clientHeight / 2) => { const n = clamp(k * f, min * .92, min * max); x = cx - (cx - x) * n / k; y = cy - (cy - y) * n / k; k = n; hold(); go() }
  /** Slides to a place, unless motion is not wanted. */
  const look = (px, py, scale) => {
    const [w, hh] = size(), K = clamp(scale ? min * scale : Math.max(k, min * 2.2), min, min * max), X = box.clientWidth / 2 - px * w * K, Y = box.clientHeight / 2 - py * hh * K, a = [x, y, k], t0 = performance.now(), T = calm() ? 1 : 650
    const step = t => { const p = Math.min(1, (t - t0) / T), e = 1 - (1 - p) ** 3; k = a[2] * (K / a[2]) ** e; const q = a[2] === K ? e : (k - a[2]) / (K - a[2]); x = a[0] + (X - a[0]) * q; y = a[1] + (Y - a[1]) * q; hold(); place(); if (p < 1 && !moving) requestAnimationFrame(step) }
    moving = false; requestAnimationFrame(step)
  }
  const spot = e => { const r = box.getBoundingClientRect(), [w, hh] = size(); return [(e.clientX - r.left - x) / k / w, (e.clientY - r.top - y) / k / hh] }
  const mid = () => { const p = [...fingers.values()]; return [(p[0].x + p[1].x) / 2, (p[0].y + p[1].y) / 2, Math.hypot(p[0].x - p[1].x, p[0].y - p[1].y)] }
  box.onpointerdown = e => { if (e.button > 0 || e.target.closest('[data-hold]')) return; fingers.set(e.pointerId, { x: e.clientX, y: e.clientY }); moving = true; if (fingers.size === 1) { moved = 0; from = e.target } else from = mid() }
  box.onpointermove = e => {
    const f = fingers.get(e.pointerId); if (!f) return
    const dx = e.clientX - f.x, dy = e.clientY - f.y
    if (fingers.size === 1) { moved += Math.abs(dx) + Math.abs(dy); if (moved > 5) { if (!box.hasPointerCapture(e.pointerId)) box.setPointerCapture(e.pointerId); x += dx; y += dy; hold(); go() } }
    f.x = e.clientX; f.y = e.clientY
    if (fingers.size === 2) { const m = mid(), r = box.getBoundingClientRect(); moved = 99; if (Array.isArray(from)) { zoom(m[2] / from[2], m[0] - r.left, m[1] - r.top); x += m[0] - from[0]; y += m[1] - from[1]; hold(); go() } from = m }
  }
  const up = e => { if (!fingers.delete(e.pointerId)) return; if (!fingers.size) { moving = false; if (e.type === 'pointerup' && moved <= 5 && tap && !from?.closest?.('[data-tap]')) tap(spot(e), e) } else from = null }
  box.onpointerup = up; box.onpointercancel = up
  // Nothing is stopped on the page behind until the map itself moves.
  box.addEventListener('wheel', e => { e.preventDefault(); const r = box.getBoundingClientRect(); zoom(Math.exp(-e.deltaY * (e.deltaMode ? .05 : .0016)), e.clientX - r.left, e.clientY - r.top) }, { passive: false })
  box.ondblclick = e => { if (e.target.closest('[data-tap], [data-hold]')) return; const r = box.getBoundingClientRect(); zoom(1.8, e.clientX - r.left, e.clientY - r.top) }
  box.tabIndex = 0
  box.onkeydown = e => { if (e.target !== box) return; const d = { ArrowLeft: [70, 0], ArrowRight: [-70, 0], ArrowUp: [0, 70], ArrowDown: [0, -70] }[e.key]; if (d) { x += d[0]; y += d[1]; hold(); go() } else if (e.key === '+' || e.key === '=') zoom(1.35); else if (e.key === '-') zoom(1 / 1.35); else if (e.key === '0') fit(); else return; e.preventDefault(); e.stopPropagation() }
  const ro = new ResizeObserver(() => { if (!box.clientWidth) return; const [w, hh] = size(), m = Math.min(box.clientWidth / w, box.clientHeight / hh); if (Math.abs(m - min) / min > .01) fit() }); ro.observe(box); fit()
  return { fit, zoom, look, spot, scale: () => k / min, end: () => { ro.disconnect(); cancelAnimationFrame(raf) } }
}
const zoomButtons = v => h('div.at-zoom', { 'data-hold': '' }, button('', tr('Agrandir'), 'plus', () => v().zoom(1.5)), button('', tr('Réduire'), 'minus', () => v().zoom(1 / 1.5)), button('', tr('Voir en entier'), 'maximize', () => v().fit()))

// ------------------------------------------------------------------ up to where the story is told

/**
 * The line at the foot of a sheet: how far the story is told here. It begins where the person is, goes back freely, and asks once before it goes
 * further than what was read. It does not show when there is no book, or nothing that depends on it.
 */
function storyLine(story, onMove) {
  let value = story.mine, agreed = false
  const max = story.count, words = h('b'), hint = h('small'), range = h('input', { type: 'range', min: 0, max, step: .005, 'aria-label': tr('Jusqu\'où l\'histoire est racontée') }), me = h('i.at-me', { title: tr('Là où vous êtes') })
  const show = () => { range.value = value; words.textContent = story.say(value); hint.textContent = value > story.mine + .004 ? tr('plus loin que votre lecture') : value < story.mine - .004 ? tr('avant l\'endroit où vous êtes') : tr('là où vous êtes'); el.dataset.far = value > story.mine + .004; el.style.setProperty('--at', `${value / max * 100}%`); me.style.setProperty('--me', `${story.mine / max * 100}%`) }
  const set = async v => {
    if (v > story.mine + .004 && !agreed) { range.value = story.mine; value = story.mine; show(); onMove(value); if (!await A.ui.confirm({ title: tr('Aller plus loin que votre lecture ?'), text: tr('La suite de l\'histoire se verra : des lieux, des voyages, peut-être la fin.'), yes: tr('Voir quand même') })) return; agreed = true; value = v; show(); onMove(value); return }
    value = v; show(); onMove(value)
  }
  range.oninput = () => { const v = +range.value; if (v > story.mine + .004 && !agreed) return; value = v; show(); onMove(value) }
  range.onchange = () => { void set(+range.value) }
  const back = button('.at-back', tr('Revenir là où vous êtes'), 'undo', () => { value = story.mine; show(); onMove(value) })
  const el = h('div.at-line', { 'data-hold': '' }, h('div', ic('book'), words, hint, back), h('div.at-range', me, ...story.steps.slice(1).map((_, i) => h('i.at-tick', { style: { '--t': `${(i + 1) / max * 100}%` } })), range))
  show()
  return { el, get: () => value, /** The reader went on: the line follows, unless it was moved on purpose. */ follow: () => { const was = value; if (Math.abs(value - (el.mine ?? story.mine)) < .02) value = story.mine; el.mine = story.mine; show(); if (value !== was) onMove(value) }, all: () => { value = max; agreed = true; show() } }
}

/** What a place, a journey or somebody has to say, in a small card over the sheet. */
function note(box, x, close) {
  box.querySelector('.at-note')?.remove(); if (!x) return
  const el = h('section.at-note', { 'data-hold': '', role: 'dialog', 'aria-label': x.name }, h('header', x.icon && h('span.at-medal', { style: { '--ink': x.color ?? null } }, ic(x.icon)), h('div', h('b', x.name || tr('Sans nom')), x.under && h('small', x.under)), x.edit && button('', tr('Modifier'), 'pencil', () => { el.remove(); x.edit() }), button('', tr('Fermer'), 'x', () => { el.remove(); close?.() })), h('div.at-note-body', x.body ?? (x.text ? h('p', x.text) : null), x.more))
  box.append(el); return el
}
