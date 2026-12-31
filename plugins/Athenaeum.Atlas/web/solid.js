// ------------------------------------------------------------------ a drawn map in relief: names, travellers and tools over the engine

const HEAVY = { ratio: 2, fields: 20, whole: 1792, near: 2048, grid: 360, gridNear: 620, trees: .118, cell: 288, grass: 190, layers: 4, tiles: 4, pace: 6 }, MIDDLE = { ratio: 1.6, fields: 16, whole: 1408, near: 1408, grid: 280, gridNear: 420, trees: .14, cell: 224, grass: 130, layers: 3, tiles: 3, pace: 4 }, LIGHT = { ratio: 1.5, fields: 12, whole: 896, near: 896, grid: 200, gridNear: 260, trees: .19, cell: 160, grass: 90, layers: 2, tiles: 2, pace: 2 }
const RANKS = { city: 1, port: 2, castle: 2, temple: 3, tower: 3, village: 3, ruin: 3, mountain: 2, forest: 2, water: 2, battle: 2, event: 2, death: 3, treasure: 2, cave: 3, camp: 3, place: 3 }

/** The legs of a journey, each from a moment to another, in the units of the engine. */
function legsOf(l, story, W, H) {
  const p = l.points.map((v, i) => v * (i % 2 ? H : W)), n = p.length / 2, soft = smoothed(p), k = soft === p ? 1 : n > 90 ? 2 : 5, start = l.when ? story.at(l.when) : -1, end = l.until ? story.at(l.until) : start; if (n < 2) return []
  const marks = [[0, start], ...(l.stages ?? []).map(g => [clamp(g.point, 0, n - 1), story.at(g.when)]), [n - 1, end]].sort((a, b) => a[0] - b[0] || a[1] - b[1]), legs = []
  for (let i = 0; i + 1 < marks.length; i++) { const [a, t] = marks[i], [b, e] = marks[i + 1]; if (b > a) legs.push({ a: t, b: Math.max(e, t + 1e-4), p: soft.slice(a * k * 2, b * k * 2 + 2) }) }
  return legs
}

/**
 * The map as somebody painted it on a sheet of parchment, with its mountains standing: one flies over it, turns it, comes down to the roofs. `line`: how far the story
 * is told. `quiet`: a window on a page, without tools and with the wheel left to the page, until it is entered.
 */
function solidView(box, x, sheet, story, line, { quiet = false, quality } = {}) {
  let v = null, dead = false, now = line?.get() ?? story.mine, chosen = null, built = '', off = new Set(pref(`off.${sheet.id}`, [])), queued = null, mist = pref('mist', true), night = pref('night', null), labels = [], chips = new Map(), W = 1, H = 1
  const names = h('div.at-names', { 'aria-hidden': 'true' }), wait = h('p.at-wait', h('i'), tr('La carte se peint…')); box.classList.add('at-solid'); if (quiet) box.classList.add('at-quiet'); box.append(h('div.at-stage', names), wait); const stage = box.firstElementChild
  const timed = moments(sheet).length > 0, seen = p => story.at(p.when) <= now + 1e-6
  const put = (text, cls, X, Y, rank, up, own) => { if (!text) return; const e = h(`span.at-n.at-n-${cls}`, text); names.append(e); labels.push({ e, x: X, y: Y, rank, up, cls, own, w: 0, t: 0 }) }
  function name() {
    names.replaceChildren(); labels = []; chips = new Map()
    const put2 = (v0, cls, rank, up = 0) => { const [a, b] = middleOf(v0.points); put(called(v0), cls, a * W, b * H, rank, up) }
    for (const v0 of sheet.shapes ?? []) if (v0.name || v0.names) { if (v0.kind === 'realm') put2(v0, 'realm', areaOf(v0.points) > .02 ? 0 : 1); else if (v0.kind === 'land') put2(v0, 'land', areaOf(v0.points) > .02 ? 0 : 2); else if (v0.kind === 'river') { const i = Math.floor(v0.points.length / 4) * 2; put(called(v0), 'sea', v0.points[i] * W, v0.points[i + 1] * H, 4, 0) } else if (v0.kind !== 'road') put2(v0, v0.kind === 'lake' ? 'sea' : 'land', (v0.size ?? 2) >= 4 ? 1 : 2, v0.kind === 'mountain' ? .6 : 0) }
    if (!off.has('areas')) for (const l of sheet.lines) if (l.kind === 'area' && seen(l)) put2(l, 'realm', areaOf(l.points) > .01 ? 0 : 1)
    for (const p of sheet.places) if (seen(p) && !off.has(KINDS[p.kind]?.[3] ?? 'places')) {
      const k = KINDS[p.kind] ?? KINDS.place, stands = BUILT[p.kind], land = p.kind === 'water' ? 'sea' : p.kind === 'region' ? 'realm' : p.kind === 'forest' || p.kind === 'mountain' ? 'land' : null, rank = p.rank ?? RANKS[p.kind] ?? 3
      if (land) { put(called(p), land, p.x * W, p.y * H, rank, land === 'land' ? .3 : 0, p); continue }
      const e = h(`button.at-n.at-n-${stands ? (p.kind === 'city' ? 'city' : 'town') : 'spot'}`, { type: 'button', tabindex: -1, 'data-hold': '', 'data-new': timed && p.when && now - story.at(p.when) < .06 && now < story.count, style: { '--ink': p.color ?? k[2] }, onclick: () => pick(p) }, !stands && h('i', ic(k[1])), h('b', called(p))); names.append(e); labels.push({ e, x: p.x * W, y: p.y * H, rank, up: stands ? .16 : .05, cls: stands ? 'place' : 'spot', own: p, w: 0, t: 0 })
    }
    if (!off.has('journeys')) for (const l of sheet.lines) if (l.kind === 'journey') { const e = h('button.at-who', { type: 'button', tabindex: -1, 'data-hold': '', title: called(l), 'aria-label': called(l), style: { '--ink': l.color ?? LINES.journey[2] }, onclick: () => pick(l) }, h('i', (called(l).trim()[0] ?? '•').toUpperCase())); names.append(e); chips.set(l.id, e) }
    labels.sort((a, b) => (a.cls === 'realm' ? .5 + a.rank : a.rank) - (b.cls === 'realm' ? .5 + b.rank : b.rank))
  }
  /** Names stand where there is room for them, the great ones first; those who travel are never hidden. */
  function place(c) {
    const f = c.far / v.limit * 118, max = f > 74 ? 1 : f > 36 ? 2 : f > 15 ? 3 : 5, bw = box.clientWidth, bh = box.clientHeight, taken = quiet ? [[0, bh - 170, Math.min(420, bw * .7), 170]] : []
    for (const [id, e] of chips) { const p = over(id) ? null : v.whereIs(id, now); if (!p) { e.style.display = 'none'; continue } const [X, Y, z] = v.screen(p[0], p[1], .1); if (z > 1 || X < -40 || Y < -40 || X > bw + 40 || Y > bh + 40) { e.style.display = 'none'; continue } let a = X; const b = Y - 28; while (taken.some(t => Math.abs(t[0] + t[2] / 2 - a) < 27 && Math.abs(t[1] + t[3] / 2 - b) < 27)) a += 29; taken.push([a - 14, b - 14, 28, 28]); e.style.display = ''; e.style.transform = `translate(${a.toFixed(1)}px,${b.toFixed(1)}px) translate(-50%,-50%)` }
    for (const o of labels) {
      const on = chosen && o.own === chosen, hide = !on && (o.cls === 'realm' ? f < 14 || o.rank > max : o.rank > max || o.cls === 'land' && f < 5); if (hide) { o.e.style.opacity = 0; o.e.style.pointerEvents = 'none'; continue }
      const [X, Y, z] = v.screen(o.x, o.y, o.up * Math.min(2, Math.max(.8, f / 15))); if (z > 1 || X < -90 || Y < -20 || X > bw + 90 || Y > bh + 30) { o.e.style.opacity = 0; o.e.style.pointerEvents = 'none'; continue }
      if (!o.w) { o.w = o.e.offsetWidth; o.t = o.e.offsetHeight } const a = X - o.w / 2, b = o.cls === 'place' || o.cls === 'spot' ? Y - o.t - 4 : Y - o.t / 2
      if (!on && taken.some(t => a < t[0] + t[2] + 3 && t[0] < a + o.w + 3 && b < t[1] + t[3] && t[1] < b + o.t)) { o.e.style.opacity = 0; o.e.style.pointerEvents = 'none'; continue } taken.push([a, b, o.w, o.t]); o.e.style.opacity = 1; o.e.style.pointerEvents = ''; o.e.style.transform = `translate(${a.toFixed(1)}px,${b.toFixed(1)}px)`
    }
  }
  /** In a long story, a road walked more than a book ago fades away, and so does who has not been heard of since. The one that is chosen shows all of hers. */
  const spans = new Map(sheet.lines.filter(l => l.kind === 'journey' || l.kind === 'sea').map(l => { const t = [l.when, l.until, ...(l.stages ?? []).map(g => g.when)].filter(Boolean).map(story.at); return [l.id, { l, from: Math.min(...t, Infinity), to: Math.max(...t, 0) }] })), last = Math.max(0, ...[...spans.values()].map(q => q.to)), long = last > 2
  const fade = () => { for (const [id, w] of Object.entries(v.ways)) { w.u.last.value = last; w.u.keep.value = long && chosen?.id !== id ? 1 : 1e6 } }
  /** The same person further on, or somebody whose part is over. */
  const over = id => { const q = spans.get(id), t = Math.min(now, last); return long && q && (t > q.to + 1 || [...spans.values()].some(o => o !== q && called(o.l) === called(q.l) && o.from > q.from && o.from <= now + 1e-6)) }
  function pick(p) {
    chosen = p; fade(); const isLine = !!p.points, k = isLine ? LINES[p.kind] ?? LINES.journey : KINDS[p.kind] ?? KINDS.place, t = story.at(p.when), known2 = (p.told ?? []).filter(seen)
    note(box, { name: called(p), icon: k[1], color: p.color ?? k[2], under: [tr(k[0]), t > 0 ? story.say(t) : null].filter(Boolean).join(', '), text: noted(p), more: known2.length > 0 && h('div.at-facts', known2.map(f => h('p', stated(f), f.when && h('small', story.say(story.at(f.when)))))) }, () => { chosen = null; if (v) fade(); v?.wake() })
    if (!isLine) fly(p.x * W, p.y * H, Math.min(v.eye.far, v.limit * .1)); else { const q = v.whereIs(p.id, now); if (q) fly(q[0], q[1], Math.min(v.eye.far, v.limit * .16)) } v.wake()
  }
  const fly = (X, Y, far) => { v.eye.x = clamp(X, 0, W); v.eye.y = clamp(Y, 0, H); v.eye.far = clamp(far, 1.7, v.limit); v.wake() }
  /** All of it, in the shape of this window; or where the travellers are now, and what surrounds them. */
  const whole = () => { const a = box.clientWidth / Math.max(1, box.clientHeight), k = quiet ? Math.min(H * 1.62, Math.max(W * 1.9 / a, H * .62)) : Math.max(H * 1.62, W * 1.72 / a); return [W / 2, H / 2 + H * .02, Math.min(v.limit, k)] }
  const here = () => { const ps = sheet.lines.filter(l => l.kind === 'journey' && l.when && !over(l.id)).map(l => v.whereIs(l.id, now)).filter(Boolean); if (!ps.length || now <= 0 || now >= story.count) return whole(); const xs = ps.map(p => p[0]), ys = ps.map(p => p[1]), a = Math.min(...xs), b = Math.max(...xs), c = Math.min(...ys), d = Math.max(...ys), k = box.clientWidth / Math.max(1, box.clientHeight); return [(a + b) / 2, (c + d) / 2 + 1, clamp(Math.max((d - c) * 1.9, (b - a) * 1.9 / k, v.limit * .2), 6, whole()[2])] }
  function draw() {
    now = line?.get() ?? story.mine; if (!v) return
    // Another town has come in the story: the land is painted again with it, once the hand has stopped.
    const known2 = sheet.places.filter(p => BUILT[p.kind] && seen(p)).map(p => p.id).join(); clearTimeout(queued); if (known2 !== built) queued = setTimeout(() => { if (!dead) start(true) }, 500)
    for (const [id, w] of Object.entries(v.ways)) { w.u.now.value = now; w.m.visible = !off.has('journeys') } fade(); v.mist(now / story.count, mist && timed && line && now < story.count - 1e-6 ? 1 : 0); name(); v.wake()
  }
  let E = null
  function start(again) {
    const eye = again && v ? { ...v.eye } : null; v?.end(); const r = reliefOf(sheet, story, now); [W, H] = [r.W, r.H]; built = r.map.places.filter(p => p.t !== 'None').map(p => p.own.id).join()
    const Q = quality ?? (weak() ? LIGHT : quiet || innerWidth < 1100 ? MIDDLE : HEAVY), journeys = {}, when = [], cold = sheet.cold ? [sheet.cold[0] * H, sheet.cold[1] * H] : null
    for (const l of sheet.lines) if (l.kind === 'journey' || l.kind === 'sea') { const legs = legsOf(l, story, W, H); if (!legs.length) continue; journeys[l.id] = { name: called(l), c: l.color ?? LINES[l.kind][2], start: [l.points[0] * W, l.points[1] * H], legs }; for (const g of legs) for (let i = 0; i < g.p.length; i += 2) when.push([g.p[i], g.p[i + 1], Math.max(0, g.a + (g.b - g.a) * i / Math.max(1, g.p.length - 2))]) }
    for (const p of sheet.places) when.push([p.x * W, p.y * H, Math.max(0, story.at(p.when))]); for (const l of sheet.lines) if (l.kind === 'area' && l.when) { const [a, b] = middleOf(l.points); when.push([a * W, b * H, Math.max(0, story.at(l.when))]) }
    const O = E.relief.ornaments, styles = ['north', 'clay', 'pale', 'gold', 'green', 'red', 'grey'], decor = [], sky = { green: 'clay', dry: 'south', red: 'red', jungle: 'green', north: 'north' }[sheet.tone] ?? 'clay'
    // A rose and a ship where there is only water.
    const F = (X, Y, R) => r.map.land.every(l => !insideOf(l.p, X, Y) && !insideOf(l.p, X - R, Y) && !insideOf(l.p, X + R, Y) && !insideOf(l.p, X, Y - R) && !insideOf(l.p, X, Y + R)), spot = (R, from) => { for (const [a, b] of from) { const X = a * W, Y = b * H; if (F(X, Y, R) && decor.every(d => Math.hypot(d.x - X, d.y - Y) > (d.w + R * 2) / 2 + 1)) return [X, Y] } return null }, s0 = Math.min(W, H)
    const corners = [[.1, .86], [.9, .86], [.1, .14], [.9, .14], [.12, .5], [.88, .5], [.5, .9], [.5, .1], [.3, .88], [.7, .88], [.3, .12], [.7, .12]]
    const rose = spot(s0 * .055, corners); if (rose) decor.push({ canvas: O.rose(tr('NESO')), x: rose[0], y: rose[1], w: s0 * .1, h: s0 * .1, o: .95 }); [[['#f3e4c0', '#cdb27f'], 3], [['#a8412f', '#6f2419'], 8]].forEach(([ink, k]) => { const q = spot(s0 * .032, corners.slice(k % 5).concat(corners)); if (q) decor.push({ canvas: O.ship(ink, k), x: q[0], y: q[1], w: s0 * .045, h: s0 * .045 }) })
    v = E.relief(stage, r.map, { quality: Q, tones: r.tones, style: p => (E.relief.looks.includes(p.look) ? p.look : null) ?? (cold && p.y < cold[0] + (cold[1] - cold[0]) * .45 ? 'ice' : cold && p.y < cold[1] ? 'north' : sky ?? styles[0]), frame: O.frame, journeys, when, count: story.count, decor, climate: cold ?? undefined })
    v.eye.night = night == null ? 0 : +night; v.on(place); if (eye) Object.assign(v.eye, eye); else { const [a, b, c] = quiet || line ? here() : whole(); Object.assign(v.eye, { x: a, y: b, far: c }) } v.jump(); draw()
  }
  void (async () => {
    try { E = await engines(); await document.fonts?.load?.("700 20px 'Literata Variable'").catch(() => {}); if (dead) return; await new Promise(r => setTimeout(r, 30)); if (dead) return; start(); wait.remove(); ready.done?.(v) }
    catch (e) { console.warn('[Atlas]', e); if (dead) return; wait.remove(); box.classList.remove('at-solid'); fall() }
  })()
  const ready = {}
  // No picture in three dimensions here: the same map, flat.
  let flat = null; const fall = () => { stage.remove(); toolsBox.remove(); flat = mapView(box, x, sheet, story, line, null) }
  const toggle = (n, icon, get, set) => { const b = button('', tr(n), icon, () => { set(); b.setAttribute('aria-pressed', String(!!get())) }); b.setAttribute('aria-pressed', String(!!get())); return b }
  const used = Object.keys(LAYERS).filter(l => sheet.places.some(p => (KINDS[p.kind]?.[3] ?? 'places') === l) || l === 'areas' && sheet.lines.some(q => q.kind === 'area') || l === 'journeys' && sheet.lines.some(q => q.kind === 'journey' || q.kind === 'sea'))
  const layers = h('div.at-layers', { hidden: true }, used.map(l => h('label', h('input', { type: 'checkbox', checked: !off.has(l), onchange: e => { e.target.checked ? off.delete(l) : off.add(l); A.prefs.set(`off.${sheet.id}`, JSON.stringify([...off])); draw() } }), tr(LAYERS[l]))), line && timed && h('label', h('input', { type: 'checkbox', checked: mist, onchange: e => { mist = e.target.checked; A.prefs.set('mist', JSON.stringify(mist)); draw() } }), tr('La brume')))
  const toolsBox = h('div.at-rack', { 'data-hold': '' }, h('div', button('', tr('Agrandir'), 'plus', () => { v.eye.far = Math.max(2.4, v.eye.far * .62); v.wake() }), button('', tr('Réduire'), 'minus', () => { v.eye.far = Math.min(v.limit, v.eye.far / .62); v.wake() }), button('', tr('Voir en entier'), 'maximize', () => { v.eye.yaw = 0; v.eye.tilt = 0; fly(...whole()) })),
    h('div', button('', tr('Tourner à gauche'), 'turn-left', () => { v.eye.yaw -= Math.PI / 8; v.wake() }), button('', tr('Tourner à droite'), 'turn-right', () => { v.eye.yaw += Math.PI / 8; v.wake() }), toggle('Vu d\'en haut', 'square', () => v?.eye.top, () => { v.eye.top = !v.eye.top; v.wake() }), toggle('La nuit', 'moon', () => v?.eye.night, () => { v.eye.night = v.eye.night ? 0 : 1; night = v.eye.night; A.prefs.set('night', JSON.stringify(night)); v.wake() })),
    (used.length > 1 || line && timed) && h('div.at-tools', button('', tr('Calques'), 'layers', () => { layers.hidden = !layers.hidden }), layers))
  if (!quiet) box.append(toolsBox)
  box.tabIndex = 0; const keys = e => { if (e.target !== box || !v) return; const s0 = v.eye.far * .07, k = { ArrowLeft: [-s0, 0], ArrowRight: [s0, 0], ArrowUp: [0, -s0], ArrowDown: [0, s0] }[e.key]; if (k) { v.eye.x = clamp(v.eye.x + k[0], 0, W); v.eye.y = clamp(v.eye.y + k[1], 0, H) } else if (e.key === '+' || e.key === '=') v.eye.far *= .75; else if (e.key === '-') v.eye.far = Math.min(v.limit, v.eye.far / .75); else return; v.wake(); e.preventDefault(); e.stopPropagation() }; box.addEventListener('keydown', keys)
  return {
    draw: () => (flat ? flat.draw() : draw()), pick: p => (flat ? flat.pick(p) : v && pick(p)), look: p => { if (flat) flat.look(p); else if (v) fly((p.x ?? p.points[0]) * W, (p.y ?? p.points[1]) * H, v.limit * .1) }, here: () => { if (v) fly(...here()) },
    ready: f => { if (v) f(v); else ready.done = f }, /** For a card of these proportions: from near enough that the parchment around it is not seen. */
    shot: (a = 1.6) => { if (!v) return null; const eye = { ...v.eye }, was = v.eye.yaw; Object.assign(v.eye, { x: W / 2, y: H / 2, far: Math.min(H * 1.02, W * 1.02 / a) }); v.jump(); const c = v.shot(), o = document.createElement('canvas'); o.width = c.width; o.height = c.height; const g = o.getContext('2d'); g.fillStyle = '#6b5a40'; g.fillRect(0, 0, o.width, o.height); g.drawImage(c, 0, 0); Object.assign(v.eye, eye, { yaw: was }); v.jump(); v.wake?.(); return o },
    engine: () => v,
    end: () => { dead = true; clearTimeout(queued); box.removeEventListener('keydown', keys); flat?.end(); v?.end(); v = null; box.classList.remove('at-solid', 'at-quiet') },
  }
}
