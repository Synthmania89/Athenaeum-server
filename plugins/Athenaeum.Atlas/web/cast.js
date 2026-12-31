// ------------------------------------------------------------------ the people of a story, as a sky: each a star, and a line between those who are bound

/** Finds each a place: those who are bound stand near, the others leave each other room. It comes out the same every time. */
function settle(people, ties, W, H) {
  const at = new Map(people.map((p, i) => { const r = dice(p.id), a = i * 2.39996, d = Math.sqrt((i + .6) / people.length) * .42; return [p.id, { x: p.x != null ? p.x * W : W / 2 + Math.cos(a) * d * W + r() * 8, y: p.y != null ? p.y * H : H / 2 + Math.sin(a) * d * H + r() * 8, fixed: p.x != null, vx: 0, vy: 0 }] })), all = [...at.values()], L = Math.sqrt(W * H / Math.max(4, people.length)) * .82
  for (let n = 0; n < 340; n++) {
    const heat = 1 - n / 340
    for (let i = 0; i < all.length; i++) for (let j = i + 1; j < all.length; j++) { const a = all[i], b = all[j]; let dx = a.x - b.x, dy = a.y - b.y; const d2 = Math.max(60, dx * dx + dy * dy), f = L * L * .5 / d2; dx *= f / Math.sqrt(d2) * 9; dy *= f / Math.sqrt(d2) * 9; a.vx += dx; a.vy += dy; b.vx -= dx; b.vy -= dy }
    for (const t of ties) { const a = at.get(t.a), b = at.get(t.b); if (!a || !b) continue; const dx = b.x - a.x, dy = b.y - a.y, d = Math.hypot(dx, dy) || 1, f = (d - L * .8) / d * .055; a.vx += dx * f; a.vy += dy * f; b.vx -= dx * f; b.vy -= dy * f }
    for (const p of all) { p.vx += (W / 2 - p.x) * .0022; p.vy += (H / 2 - p.y) * .0034; if (!p.fixed) { p.x = clamp(p.x + clamp(p.vx, -26, 26) * heat, 46, W - 46); p.y = clamp(p.y + clamp(p.vy, -26, 26) * heat, 40, H - 84) } p.vx *= .55; p.vy *= .55 }
  }
  return at
}

function castView(box, x, sheet, story, line, edit) {
  const W = 1000, H = 680, world = h('div.at-world.at-cast', { style: { width: `${W}px`, height: `${H}px` } }), lines = s('svg', { viewBox: `0 0 ${W} ${H}`, class: 'at-over' }), names = h('div.at-marks'); let chosen = null
  world.append(lines, names); box.classList.add('at-night'); box.append(h('div.at-dust', { 'aria-hidden': 'true' }), world)
  // Everybody has their place from the start, so that nobody moves when somebody new comes in.
  let at = settle(sheet.people, sheet.ties, W, H)
  const now = () => (edit ? 1e9 : line?.get() ?? story.count), known = v => story.at(v) <= now() + 1e-6, facts = p => p.facts.filter(f => edit || known(f.when))
  function draw() {
    if (sheet.people.some(p => !at.has(p.id))) at = settle(sheet.people, sheet.ties, W, H)
    const here = new Set(sheet.people.filter(p => edit || known(p.when)).map(p => p.id)), ties = sheet.ties.filter(t => here.has(t.a) && here.has(t.b) && (edit || known(t.when))), weight = p => ties.filter(t => t.a === p.id || t.b === p.id).length + facts(p).length * .6, near = chosen && new Set([chosen, ...ties.flatMap(t => (t.a === chosen ? [t.b] : t.b === chosen ? [t.a] : []))])
    lines.replaceChildren(...ties.map(t => { const a = at.get(t.a), b = at.get(t.b), on = chosen && (t.a === chosen || t.b === chosen), mx = (a.x + b.x) / 2, my = (a.y + b.y) / 2; return s('g', { class: 'at-tie', opacity: chosen && !on ? .15 : 1 }, s('line', { x1: a.x, y1: a.y, x2: b.x, y2: b.y, 'vector-effect': 'non-scaling-stroke', class: on ? 'at-on' : '' }), on && called(t) && s('text', { x: mx, y: my - 5, 'text-anchor': 'middle' }, called(t))) }))
    names.replaceChildren(...sheet.people.filter(p => here.has(p.id)).map(p => { const q = at.get(p.id), size = clamp(9 + weight(p) * 2.1, 10, 30), fresh = !edit && line && p.when && now() - story.at(p.when) < .06
      const el = h('button.at-soul', { type: 'button', 'data-tap': '', 'data-new': fresh, 'data-dim': chosen ? !near.has(p.id) : false, 'aria-pressed': String(chosen === p.id), style: { left: `${q.x}px`, top: `${q.y}px`, '--ink': p.color ?? '#ffe3a3', '--size': `${size}px` }, onclick: () => pick(p) }, h('i'), h('span', called(p))); if (edit) edit.dragSoul?.(el, p, q, () => view, draw); return el }))
    const n = sheet.people.length - here.size; more.textContent = n && !edit ? many(n, '{n} personnage n\'est pas encore entré', '{n} personnages ne sont pas encore entrés') : ''
  }
  function pick(p) {
    if (edit) { edit.pick(p); return }
    chosen = p.id; draw(); const ties = sheet.ties.filter(t => (t.a === p.id || t.b === p.id) && known(t.when)), name = id => sheet.people.find(v => v.id === id)
    note(box, { name: called(p), icon: 'star', color: p.color ?? '#ffe3a3', under: p.when ? tr('Entre : {when}', { when: story.say(story.at(p.when)) }) : null,
      body: [h('div.at-facts', facts(p).map(f => h('p', stated(f), f.when && h('small', story.say(story.at(f.when)))))), ties.length > 0 && h('ul.at-ties', ties.map(t => { const o = name(t.a === p.id ? t.b : t.a); return o && known(o.when) && h('li', h('button', { type: 'button', onclick: () => pick(o) }, called(o)), called(t) && h('small', called(t))) }))] }, () => { chosen = null; draw() })
  }
  const more = h('p.at-more', { 'data-hold': '' }), view = surface(box, world, () => [W, H], { max: 6, whole: true, on: rel => { box.dataset.near = rel > 1.3 ? 'close' : 'far' }, tap: edit ? (p, e) => edit.tap(p, e) : () => { chosen = null; box.querySelector('.at-note')?.remove(); draw() } })
  box.append(zoomButtons(() => view), more); draw()
  // While some are still to come, the view opens on those who are here, and not on the room kept for the others.
  const here = edit ? [] : sheet.people.filter(p => known(p.when)).map(p => at.get(p.id))
  if (here.length && here.length < sheet.people.length) {
    const xs = here.map(q => q.x), ys = here.map(q => q.y), l = Math.min(...xs), r = Math.max(...xs), t = Math.min(...ys), b = Math.max(...ys)
    requestAnimationFrame(() => view.look((l + r) / 2 / W, (t + b) / 2 / H, clamp(Math.min(W / (r - l + 260), H / (b - t + 240)), 1, 1.7)))
  }
  return { draw, pick, view: () => view, again: () => { at = settle(sheet.people, sheet.ties, W, H); draw() }, look: p => { const q = at.get(p.id); view.look(q.x / W, q.y / H, 1.8) }, end: () => view.end() }
}
