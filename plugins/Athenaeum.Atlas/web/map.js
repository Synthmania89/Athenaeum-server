// ------------------------------------------------------------------ a map

/** What can stand on it: the drawing, its colour, and the layer it is turned off with. */
const KINDS = {
  city: ['Ville', 'landmark', '#8a4b2a', 'towns'], village: ['Village', 'house', '#8a5a2a', 'towns'], castle: ['Château', 'castle', '#6b3a5a', 'towns'], port: ['Port', 'anchor', '#2c5f7a', 'towns'], camp: ['Camp', 'tent', '#6f6a2c', 'towns'],
  mountain: ['Montagne', 'mountain', '#5c5348', 'nature'], forest: ['Forêt', 'trees', '#4a6a34', 'nature'], cave: ['Grotte', 'cave', '#4d4238', 'nature'], water: ['Eau', 'waves', '#2f6b80', 'nature'],
  temple: ['Lieu sacré', 'church', '#7a6320', 'places'], ruin: ['Ruine', 'ruin', '#6d6152', 'places'], tower: ['Tour', 'tower', '#54506e', 'places'], treasure: ['Trésor', 'gem', '#1f7a66', 'places'], place: ['Lieu', 'pin', '#a03a2c', 'places'],
  region: ['Région', 'area', '#6a5636', 'areas'],
  battle: ['Bataille', 'swords', '#a02a2a', 'events'], death: ['Mort', 'skull', '#3a3634', 'events'], event: ['Événement', 'flag', '#b06a18', 'events'],
}
const LAYERS = { towns: 'Villes', nature: 'Nature', places: 'Lieux', events: 'Événements', journeys: 'Voyages', areas: 'Régions' }
const LINES = { journey: ['Voyage', 'route', '#a5341f', 'journeys'], road: ['Route', 'route', '#7b5a34', 'journeys'], sea: ['Traversée', 'ship', '#2c5f7a', 'journeys'], area: ['Région', 'area', '#7a6a9a', 'areas'] }

/** How far a journey has gone at that moment, from 0 to 1; below zero, it has not begun. */
const gone = (l, story, now) => { const a = story.at(l.when), b = l.until ? story.at(l.until) : a; return now + 1e-6 < a ? -1 : b > a ? clamp((now - a) / (b - a), 0, 1) : 1 }
/** The line through points, rounded at its corners, and its length in the units of the map. */
function trace(p, W, H, closed) {
  const q = []; for (let i = 0; i + 1 < p.length; i += 2) q.push([p[i] * W, p[i + 1] * H]); if (q.length < 2) return ''
  const f = v => v.toFixed(1); if (closed) { const m = (a, b) => [(a[0] + b[0]) / 2, (a[1] + b[1]) / 2], c0 = m(q[q.length - 1], q[0]); return `M${f(c0[0])} ${f(c0[1])}${q.map((a, i) => { const c = m(a, q[(i + 1) % q.length]); return `Q${f(a[0])} ${f(a[1])} ${f(c[0])} ${f(c[1])}` }).join('')}Z` }
  let d = `M${f(q[0][0])} ${f(q[0][1])}`; for (let i = 1; i < q.length - 1; i++) { const c = i === q.length - 2 ? q[i + 1] : [(q[i][0] + q[i + 1][0]) / 2, (q[i][1] + q[i + 1][1]) / 2]; d += `Q${f(q[i][0])} ${f(q[i][1])} ${f(c[0])} ${f(c[1])}` }
  return q.length === 2 ? `${d}L${f(q[1][0])} ${f(q[1][1])}` : d
}

/**
 * Draws a map in `box`, and keeps it alive: dragged, zoomed, its layers turned on and off, its journeys as far as the story is told, and mist over what
 * has not been reached. `edit`: what the editor wants to know, when it is open.
 */
function mapView(box, x, sheet, story, line, edit) {
  const W = 1000; let H = Math.round(W / sheet.ratio), off = new Set(pref(`off.${sheet.id}`, [])), now = line?.get() ?? story.count, chosen = null, view = null
  const world = h('div.at-world'), overlay = s('svg', { class: 'at-over', preserveAspectRatio: 'none' }), marks = h('div.at-marks'), ground0 = sheet.back === 'picture' && sheet.picture ? h('img.at-ground', { src: pictureUrl(x.world.id, sheet.picture), alt: called(sheet), draggable: 'false', onload: e => { const r = e.target.naturalWidth / e.target.naturalHeight; if (Math.abs(r - sheet.ratio) > .01) { sheet.ratio = r; H = Math.round(W / r); size(); view.fit(); draw(); edit?.changed?.() } } }) : ground(sheet)
  const size = () => { world.style.width = `${W}px`; world.style.height = `${H}px`; overlay.setAttribute('viewBox', `0 0 ${W} ${H}`) }
  size(); world.append(ground0, overlay, marks); box.append(world)
  const fogId = `at${uid()}`, hidden = v => story.at(v) > now + 1e-6
  const anyMoment = () => [...sheet.places, ...sheet.lines].some(v => v.when || v.until)

  function draw() {
    now = line?.get() ?? story.count; const known = sheet.places.filter(p => edit || !hidden(p.when)), ways = sheet.lines.filter(l => l.kind !== 'area'), areas = sheet.lines.filter(l => l.kind === 'area' && (edit || !hidden(l.when)))
    overlay.replaceChildren()
    if (!off.has('areas')) for (const a of areas) { const c = a.color ?? LINES.area[2]; overlay.append(s('path', { d: trace(a.points, W, H, true), fill: c, 'fill-opacity': chosen === a.id ? .34 : .19, stroke: c, 'stroke-width': 1.6, 'stroke-dasharray': '2 5', 'vector-effect': 'non-scaling-stroke', 'data-tap': '', class: 'at-area', onclick: () => pick(a) })) }
    const heads = []
    if (!off.has('journeys')) for (const l of ways) {
      const part = edit ? 1 : gone(l, story, now); if (part < 0) continue
      const d = trace(l.points, W, H), c = l.color ?? LINES[l.kind]?.[2] ?? LINES.journey[2], main = s('path', { d, fill: 'none', stroke: c, 'stroke-width': l.kind === 'road' ? 2 : 3.2, 'stroke-linecap': 'round', 'stroke-linejoin': 'round', 'vector-effect': 'non-scaling-stroke', class: 'at-way' }), n = main.getTotalLength?.() ?? 0
      const hit = s('path', { d, fill: 'none', stroke: 'transparent', 'stroke-width': 18, 'vector-effect': 'non-scaling-stroke', 'data-tap': '', class: 'at-hit', onclick: () => pick(l) })
      const under = s('path', { d, fill: 'none', stroke: '#fff7e2', 'stroke-width': l.kind === 'road' ? 4 : 6.5, 'stroke-linecap': 'round', 'vector-effect': 'non-scaling-stroke', opacity: .65 })
      if (part < 1) { const g = s('clipPath', { id: `${fogId}${l.id}` }); overlay.append(g); const pts = []; for (let i = 0; i <= 80; i++) { const p = main.getPointAtLength(n * part * i / 80); pts.push(`${p.x.toFixed(1)} ${p.y.toFixed(1)}`) } for (const e of [main, under, hit]) e.setAttribute('d', `M${pts.join('L')}`); g.remove(); const e = main.getPointAtLength(main.getTotalLength()); heads.push([e.x / W, e.y / H, c]) }
      if (l.kind === 'sea') main.setAttribute('stroke-dasharray', '1 8'); else if (l.kind === 'journey') main.setAttribute('stroke-dasharray', '9 6')
      overlay.append(under, main, hit)
    }
    // The mist lies over what the story has not told, and opens around what it has.
    if (!edit && line && anyMoment() && now < story.count - 1e-6 && pref('mist', true)) {
      const m = s('mask', { id: fogId }, s('rect', { width: W, height: H, fill: '#fff' })), hole = (cx, cy, r) => m.append(s('circle', { cx, cy, r, fill: `url(#${fogId}h)` }))
      overlay.append(s('defs', {}, s('radialGradient', { id: `${fogId}h` }, s('stop', { 'stop-color': '#000' }), s('stop', { offset: .55, 'stop-color': '#000' }), s('stop', { offset: 1, 'stop-color': '#000', 'stop-opacity': 0 })), s('filter', { id: `${fogId}f`, x: 0, y: 0, width: 1, height: 1 }, s('feTurbulence', { type: 'fractalNoise', baseFrequency: .009, numOctaves: 3, seed: 3 }), s('feColorMatrix', { values: '0 0 0 0 .84  0 0 0 0 .82  0 0 0 0 .75  0 0 0 1.05 .2' })), m))
      for (const p of known) hole(p.x * W, p.y * H, 125)
      for (const l of ways) { const part = gone(l, story, now); if (part <= 0) continue; const e = s('path', { d: trace(l.points, W, H) }), n = e.getTotalLength(); for (let i = 0; i <= n * part; i += 45) { const p = e.getPointAtLength(i); hole(p.x, p.y, 85) } }
      for (const a of areas) for (let i = 0; i + 1 < a.points.length; i += 2) hole(a.points[i] * W, a.points[i + 1] * H, 90)
      overlay.append(s('rect', { width: W, height: H, filter: `url(#${fogId}f)`, mask: `url(#${fogId})`, class: 'at-mist' }))
    }
    if (edit?.over) overlay.append(...edit.over(W, H))
    marks.replaceChildren(...known.filter(p => !off.has(KINDS[p.kind]?.[3] ?? 'places')).map(p => { const k = KINDS[p.kind] ?? KINDS.place
      const el = h('button.at-mark', { type: 'button', 'data-tap': '', 'data-kind': p.kind, 'data-new': !edit && line && p.when && now - story.at(p.when) < .06, 'aria-pressed': String(chosen === p.id), style: { left: `${p.x * 100}%`, top: `${p.y * 100}%`, '--ink': p.color ?? k[2] }, onclick: () => pick(p) }, h('i', ic(k[1])), h('span', called(p))); if (edit) edit.drag?.(el, p, () => view); return el }),
      ...heads.map(([hx, hy, c]) => h('i.at-head', { style: { left: `${hx * 100}%`, top: `${hy * 100}%`, '--ink': c } })), ...(edit?.handles?.() ?? []))
  }
  function pick(p) {
    if (edit) { edit.pick(p); return }
    chosen = p.id; draw(); const isLine = !!p.points, k = isLine ? LINES[p.kind] ?? LINES.journey : KINDS[p.kind] ?? KINDS.place, t = story.at(p.when)
    const told = (p.told ?? []).filter(f => !hidden(f.when)); note(box, { name: called(p), icon: k[1], color: p.color ?? k[2], under: [tr(k[0]), t > 0 ? story.say(t) : null].filter(Boolean).join(', '), text: noted(p), more: told.length > 0 && h('div.at-facts', told.map(f => h('p', stated(f), f.when && h('small', story.say(story.at(f.when)))))) }, () => { chosen = null; draw() })
  }
  const layers = () => { const used = Object.keys(LAYERS).filter(l => sheet.places.some(p => (KINDS[p.kind]?.[3] ?? 'places') === l) || l === 'areas' && sheet.lines.some(v => v.kind === 'area') || l === 'journeys' && sheet.lines.some(v => v.kind !== 'area')); if (used.length < 2) return null
    const list = h('div.at-layers', { hidden: true }, used.map(l => h('label', h('input', { type: 'checkbox', checked: !off.has(l), onchange: e => { e.target.checked ? off.delete(l) : off.add(l); A.prefs.set(`off.${sheet.id}`, JSON.stringify([...off])); draw() } }), tr(LAYERS[l]))), line && anyMoment() && h('label', h('input', { type: 'checkbox', checked: pref('mist', true), onchange: e => { A.prefs.set('mist', JSON.stringify(e.target.checked)); draw() } }), tr('La brume')))
    return h('div.at-tools', { 'data-hold': '' }, button('', tr('Calques'), 'layers', () => { list.hidden = !list.hidden }), list) }
  view = surface(box, world, () => [W, H], { on: rel => { box.dataset.near = rel > 2.4 ? 'close' : rel > 1.35 ? 'mid' : 'far' }, tap: edit ? (p, e) => edit.tap(p, e) : () => { if (chosen) { chosen = null; box.querySelector('.at-note')?.remove(); draw() } } })
  box.append(zoomButtons(() => view)); const tools = !edit && layers(); if (tools) box.append(tools)
  draw()
  return { draw, view: () => view, pick, /** The ground was drawn otherwise. */ repaint: () => { const g = ground(sheet); world.replaceChild(g, world.firstChild) }, look: p => view.look(p.x ?? p.points[0], p.y ?? p.points[1]), end: () => view.end() }
}
