// ------------------------------------------------------------------ charts of stars, in three dimensions

/**
 * The nearest stars and some famous ones: name, right ascension in hours, declination in degrees, distance in light-years, and spectral class, which says
 * the colour. Measured positions, rounded: they turn around the Sun as they really stand.
 */
const NEAR = [['Sol', 0, 0, 0, 'G2'], ['Proxima Centauri', 14.495, -62.68, 4.25, 'M5'], ['Alpha Centauri', 14.66, -60.83, 4.34, 'G2'], ['Barnard', 17.963, 4.69, 5.96, 'M4'], ['Luhman 16', 10.822, -53.32, 6.5, 'L7'], ['Wolf 359', 10.941, 7.01, 7.86, 'M6'], ['Lalande 21185', 11.055, 35.97, 8.31, 'M2'], ['Sirius', 6.752, -16.72, 8.66, 'A1'], ['Luyten 726-8', 1.65, -17.95, 8.79, 'M5'], ['Ross 154', 18.83, -23.84, 9.7, 'M3'], ['Ross 248', 23.698, 44.18, 10.31, 'M5'], ['Epsilon Eridani', 3.549, -9.46, 10.45, 'K2'], ['Lacaille 9352', 23.098, -35.85, 10.72, 'M0'], ['Ross 128', 11.796, .8, 11.01, 'M4'], ['EZ Aquarii', 22.643, -15.3, 11.11, 'M5'], ['61 Cygni', 21.115, 38.75, 11.4, 'K5'], ['Procyon', 7.655, 5.22, 11.46, 'F5'], ['Struve 2398', 18.713, 59.63, 11.49, 'M3'], ['Groombridge 34', .306, 44.02, 11.62, 'M1'], ['DX Cancri', 8.497, 26.78, 11.68, 'M6'], ['Epsilon Indi', 22.056, -56.79, 11.87, 'K5'], ['Tau Ceti', 1.734, -15.94, 11.91, 'G8'], ['GJ 1061', 3.6, -44.51, 11.98, 'M5'], ['YZ Ceti', 1.208, -17, 12.12, 'M4'], ['Luyten', 7.457, 5.23, 12.35, 'M3'], ['Teegarden', 2.883, 16.88, 12.5, 'M6'], ['Kapteyn', 5.195, -45.02, 12.83, 'M1'], ['Lacaille 8760', 21.288, -38.87, 12.95, 'M0'], ['Kruger 60', 22.467, 57.7, 13.07, 'M3'], ['Ross 614', 6.49, -2.81, 13.36, 'M4'], ['Wolf 1061', 16.505, -12.66, 14.05, 'M3'], ['Van Maanen', .82, 5.39, 14.07, 'D'], ['Gliese 1', .09, -37.36, 14.17, 'M1'], ['TZ Arietis', 2.003, 13.05, 14.59, 'M4'], ['Wolf 424', 12.555, 9.02, 14.6, 'M5'], ['Gliese 687', 17.607, 68.34, 14.84, 'M3'], ['Gliese 674', 17.478, -46.9, 14.85, 'M3'], ['LHS 292', 10.803, -11.34, 14.89, 'M6'], ['Gliese 876', 22.888, -14.26, 15.24, 'M3'], ['Groombridge 1618', 10.19, 49.45, 15.89, 'K7'], ['AD Leonis', 10.327, 19.87, 16.19, 'M3'], ['Gliese 832', 21.56, -49.01, 16.2, 'M2'], ['40 Eridani', 4.255, -7.65, 16.33, 'K0'], ['EV Lacertae', 22.78, 44.33, 16.47, 'M3'], ['70 Ophiuchi', 18.092, 2.5, 16.71, 'K0'], ['Altair', 19.847, 8.87, 16.73, 'A7'], ['Eta Cassiopeiae', .818, 57.82, 19.3, 'G0'], ['36 Ophiuchi', 17.255, -26.6, 19.5, 'K2'], ['82 Eridani', 3.332, -43.07, 19.7, 'G8'], ['Delta Pavonis', 20.145, -66.18, 19.9, 'G8'], ['Gliese 581', 15.325, -7.72, 20.5, 'M3'], ['Xi Bootis', 14.857, 19.1, 21.9, 'G7'], ['Gliese 667', 17.317, -34.99, 23.6, 'K3'], ['Beta Hydri', .43, -77.25, 24.3, 'G2'], ['Vega', 18.616, 38.78, 25, 'A0'], ['Fomalhaut', 22.961, -29.62, 25.1, 'A3'], ['Pollux', 7.755, 28.03, 33.8, 'K0'], ['Denebola', 11.818, 14.57, 35.9, 'A3'], ['Arcturus', 14.261, 19.18, 36.7, 'K1'], ['TRAPPIST-1', 23.108, -5.04, 40.7, 'M8'], ['55 Cancri', 8.877, 28.33, 41, 'G8'], ['Capella', 5.278, 46, 42.9, 'G3'], ['47 Ursae Majoris', 10.991, 40.43, 45.3, 'G1'], ['51 Pegasi', 22.958, 20.77, 50.6, 'G5'], ['Castor', 7.577, 31.89, 51, 'A1'], ['Aldebaran', 4.599, 16.51, 65, 'K5'], ['Regulus', 10.139, 11.97, 79, 'B8']]
const SPECTRUM = { O: '#9bb0ff', B: '#aabfff', A: '#cad7ff', F: '#f8f7ff', G: '#fff1d0', K: '#ffc98a', M: '#ff9a62', L: '#d9583a', D: '#e8efff' }
/** The name of a star, ours or one of the map. */
const sunny = p => (p.name === 'Soleil' && !p.names ? tr('Soleil') : called(p))
const KNOWN_STARS = NEAR.map(([name, ra, dec, d, cls]) => { const a = ra * Math.PI / 12, b = dec * Math.PI / 180; return { id: `sol${name.replace(/\W/g, '').toLowerCase()}`, name: name === 'Sol' ? 'Soleil' : name, x: d * Math.cos(b) * Math.cos(a), y: d * Math.cos(b) * Math.sin(a), z: d * Math.sin(b), kind: cls[0], real: true } })
const STAR_KINDS = { O: 'Bleue', A: 'Blanche', G: 'Jaune', K: 'Orange', M: 'Rouge', D: 'Naine blanche', world: 'Monde habité', station: 'Station', danger: 'Danger' }
const starInk = p => p.color ?? SPECTRUM[p.kind] ?? { world: '#7fd6a2', station: '#8fc7ff', danger: '#ff7f7f' }[p.kind] ?? '#fff1d0'

/** A chart that turns under the hand. Two stars, one after the other, and it says how far, and how long at the speed that is chosen. */
function starsView(box, x, sheet, story, line, edit) {
  const canvas = h('canvas.at-sky'), c = canvas.getContext('2d'); box.append(canvas)
  let yaw = .6, pitch = .42, zoom = 1, cx = 0, cy = 0, cz = 0, W = 0, H = 0, raf = 0, picked = null, second = null, drift = !calm() && !edit, last = 0, shown = [], speed = pref('speed', .1)
  const bg = Array.from({ length: 260 }, (() => { const r = dice('sky'); return () => [r() * 2 * Math.PI, Math.acos(2 * r() - 1), r()] })())
  const around = sheet.back === 'solar' ? SOLAR.filter(p => p.n).map((p, i) => ({ id: `sun${i}`, name: tr(p.n), kind: p.r > 3 ? 'K' : 'M', x: Math.cos(i * 2.4) * p.au, y: Math.sin(i * 2.4) * p.au, z: 0, real: true })) : []
  const stars = () => [...(sheet.back === 'real' ? KNOWN_STARS : sheet.back === 'solar' ? [KNOWN_STARS[0], ...around] : []), ...sheet.places.filter(p => edit || !line || story.at(p.when) <= line.get() + 1e-6)]
  const radius = () => { const d = stars().map(p => Math.hypot(p.x - cx, p.y - cy, p.z - cz)).sort((a, b) => a - b); return Math.max(4, d[Math.floor(d.length * .72)] ?? 12) }
  let R = radius()
  const spin = (px, py, pz) => { const a = Math.cos(yaw), b = Math.sin(yaw), e = Math.cos(pitch), f = Math.sin(pitch), X = px * a - py * b, Y = px * b + py * a; return [X, pz * e - Y * f, Y * e + pz * f] }
  const project = p => { const k = Math.min(W, H) / 2 / R * .82 * zoom, [X, Y, D] = spin(p.x - cx, p.y - cy, p.z - cz), depth = 1 / (1 + D / (R * 3.2)); return depth <= 0.05 || depth > 6 ? null : [W / 2 + X * k * depth, H / 2 - Y * k * depth, depth, D, k * depth] }
  function paint(t = 0) {
    raf = 0; if (!box.isConnected) return
    if (drift) { yaw += Math.min(60, t - last) * .00006; raf = requestAnimationFrame(paint) } last = t
    const q = devicePixelRatio || 1; if (canvas.width !== Math.round(W * q)) { canvas.width = W * q; canvas.height = H * q } c.setTransform(q, 0, 0, q, 0, 0)
    const g = c.createRadialGradient(W / 2, H / 2, 0, W / 2, H / 2, Math.max(W, H) * .75); g.addColorStop(0, '#141b33'); g.addColorStop(1, '#05070f'); c.fillStyle = g; c.fillRect(0, 0, W, H)
    c.fillStyle = '#fff'; for (const [a, b, m] of bg) { const [X, Y, D] = spin(Math.sin(b) * Math.cos(a), Math.sin(b) * Math.sin(a), Math.cos(b)); if (D < 0) continue; c.globalAlpha = .1 + m * .35; c.fillRect(W / 2 + X * W * .8, H / 2 - Y * W * .8, m > .85 ? 1.6 : 1, m > .85 ? 1.6 : 1) } c.globalAlpha = 1
    // The plane of the middle, with a ring every so many light-years: it says what is up and what is down.
    const step = [1, 2, 5, 10, 20, 50, 100].find(v => R / zoom / v < 4.5) ?? 200; c.lineWidth = 1; c.font = '11px system-ui, sans-serif'
    for (let r = step; r <= R * 1.5 / Math.sqrt(zoom); r += step) { c.strokeStyle = 'rgba(140,170,230,.17)'; c.beginPath(); for (let i = 0; i <= 72; i++) { const p = project({ x: cx + r * Math.cos(i * Math.PI / 36), y: cy + r * Math.sin(i * Math.PI / 36), z: cz }); if (p) i ? c.lineTo(p[0], p[1]) : c.moveTo(p[0], p[1]) } c.stroke(); const p = project({ x: cx + r, y: cy, z: cz }); if (p) { c.fillStyle = 'rgba(160,185,235,.5)'; c.fillText(tr(sheet.back === 'solar' ? '{n} ua' : '{n} al', { n: num(r) }), p[0] + 4, p[1] - 3) } }
    const all = stars(), by = new Map(all.map(p => [p.id, p])), now = line?.get() ?? story.count; shown = all.map(p => ({ p, at: project(p) })).filter(v => v.at).sort((a, b) => a.at[2] - b.at[2])
    for (const l of sheet.lines) {
      const part = edit ? 1 : gone(l, story, now); if (part < 0) continue
      const pts = l.stops.map(id => by.get(id)).filter(Boolean); c.strokeStyle = l.color ?? '#e6b85c'; c.lineWidth = l.kind === 'road' ? 1.2 : 2.2; c.setLineDash(l.kind === 'sea' ? [2, 7] : l.kind === 'road' ? [] : [8, 6]); if (!calm()) c.lineDashOffset = -t / 45
      const legs = pts.length - 1; for (let i = 0; i < legs; i++) { const u = clamp(part * legs - i, 0, 1); if (u <= 0) break; const a = project(pts[i]), b = project({ x: pts[i].x + (pts[i + 1].x - pts[i].x) * u, y: pts[i].y + (pts[i + 1].y - pts[i].y) * u, z: pts[i].z + (pts[i + 1].z - pts[i].z) * u }); if (a && b) { c.beginPath(); c.moveTo(a[0], a[1]); c.lineTo(b[0], b[1]); c.stroke() } } c.setLineDash([])
    }
    if (picked && second) { const a = project(picked), b = project(second); if (a && b) { c.strokeStyle = 'rgba(255,255,255,.75)'; c.lineWidth = 1.3; c.beginPath(); c.moveTo(a[0], a[1]); c.lineTo(b[0], b[1]); c.stroke() } }
    const busy = []
    for (const { p, at: [X, Y, d] } of shown) {
      const foot = project({ x: p.x, y: p.y, z: cz }); if (foot && d > .55) { c.strokeStyle = 'rgba(140,170,230,.14)'; c.lineWidth = 1; c.beginPath(); c.moveTo(X, Y); c.lineTo(foot[0], foot[1]); c.stroke() }
      const ink = starInk(p), r = clamp((p.kind === 'A' || p.kind === 'B' || p.kind === 'O' ? 4.2 : p.kind === 'M' || p.kind === 'L' || p.kind === 'D' ? 2.2 : 3.2) * d * (p.real ? 1 : 1.35), 1.2, 11), on = p === picked || p === second || p.id === picked?.id
      const halo = c.createRadialGradient(X, Y, 0, X, Y, r * 4.5); halo.addColorStop(0, ink); halo.addColorStop(.22, `${ink.slice(0, 7)}88`); halo.addColorStop(1, 'transparent'); c.globalAlpha = clamp(d, .35, 1); c.fillStyle = halo; c.beginPath(); c.arc(X, Y, r * 4.5, 0, 7); c.fill(); c.fillStyle = '#fff'; c.beginPath(); c.arc(X, Y, r * .75, 0, 7); c.fill(); c.globalAlpha = 1
      if (on) { c.strokeStyle = '#fff'; c.lineWidth = 1.5; c.beginPath(); c.arc(X, Y, r + 7, 0, 7); c.stroke() }
      busy.push([X, Y, r, p, d, on])
    }
    // Names, the nearest first, where there is room for them.
    const taken = []; c.font = '600 12px system-ui, sans-serif'
    for (const [X, Y, r, p, d, on] of busy.reverse()) { const name = sunny(p), w = c.measureText(name).width, L = [X + r + 6, Y - 8, w, 16]; if (!on && (d < .62 || taken.some(o => L[0] < o[0] + o[2] && o[0] < L[0] + L[2] && L[1] < o[1] + o[3] && o[1] < L[1] + L[3]))) continue; taken.push(L); c.globalAlpha = on ? 1 : clamp(d - .15, .4, .95); c.fillStyle = p.real ? '#c9d6f2' : '#ffe7b3'; c.fillText(name, L[0], Y + 4) } c.globalAlpha = 1
    if (!raf && sheet.lines.length && !calm()) raf = requestAnimationFrame(paint)
  }
  const go = () => { raf ||= requestAnimationFrame(paint) }
  const nearest = e => { const r = box.getBoundingClientRect(), X = e.clientX - r.left, Y = e.clientY - r.top; let best = null; for (const v of shown) { const d = Math.hypot(v.at[0] - X, v.at[1] - Y); if (d < 24 && (!best || d < best.d)) best = { d, p: v.p } } return best?.p ?? null }
  const far = (a, b) => Math.hypot(a.x - b.x, a.y - b.y, a.z - b.z)
  function tell() {
    if (!picked) { box.querySelector('.at-note')?.remove(); return }
    const sun = KNOWN_STARS[0], d = far(picked, sun), k = STAR_KINDS[picked.kind] ?? ({ B: 'Bleue', F: 'Blanche', L: 'Naine brune' })[picked.kind]
    const years = second ? far(picked, second) / speed : 0
    note(box, { name: sunny(picked), icon: 'star', color: starInk(picked), under: [k && tr(k), sheet.back === 'real' && picked.id !== sun.id ? tr('à {n} années-lumière du Soleil', { n: num(d, 1) }) : null].filter(Boolean).join(', '), text: noted(picked),
      more: second ? h('div.at-trip', h('p', tr('Jusqu\'à {name} : {n} années-lumière.', { name: sunny(second), n: num(far(picked, second), 1) })), h('p', h('b', years < 1 ? many(Math.max(1, Math.round(years * 12)), '{n} mois', '{n} mois') : many(Math.round(years), '{n} an', '{n} ans')), ' ', tr('de voyage')), h('label', tr('Vitesse'), h('input', { type: 'range', min: 1, max: 100, value: speed * 100, oninput: e => { speed = e.target.value / 100; A.prefs.set('speed', JSON.stringify(speed)); const y = far(picked, second) / speed; e.target.closest('.at-trip').querySelector('b').textContent = y < 1 ? many(Math.max(1, Math.round(y * 12)), '{n} mois', '{n} mois') : many(Math.round(y), '{n} an', '{n} ans'); e.target.nextSibling.textContent = tr('{n} % de la lumière', { n: e.target.value }) } }), h('output', tr('{n} % de la lumière', { n: Math.round(speed * 100) })))) : h('p.at-dim', tr('Touchez une autre étoile pour la distance.')) }, () => { picked = second = null; go() })
  }
  const fingers = new Map(); let moved = 0, pinch = 0
  box.onpointerdown = e => { if (e.target.closest('[data-hold]')) return; fingers.set(e.pointerId, [e.clientX, e.clientY]); box.setPointerCapture(e.pointerId); if (fingers.size === 1) moved = 0; drift = false }
  box.onpointermove = e => { const f = fingers.get(e.pointerId); if (!f) return; const dx = e.clientX - f[0], dy = e.clientY - f[1]; moved += Math.abs(dx) + Math.abs(dy); f[0] = e.clientX; f[1] = e.clientY; if (fingers.size === 1) { yaw += dx * .006; pitch = clamp(pitch + dy * .006, -1.5, 1.5) } else { const [a, b] = [...fingers.values()], d = Math.hypot(a[0] - b[0], a[1] - b[1]); if (pinch) zoom = clamp(zoom * d / pinch, .25, 40); pinch = d } go() }
  box.onpointerup = box.onpointercancel = e => { if (!fingers.delete(e.pointerId)) return; pinch = 0; if (moved > 7 || e.type !== 'pointerup' || fingers.size) return; const p = nearest(e); if (edit) { edit.star(p); return } if (!p) { picked = second = null } else if (!picked || second) { picked = p; second = null } else if (p !== picked) second = p; tell(); go() }
  box.addEventListener('wheel', e => { e.preventDefault(); drift = false; zoom = clamp(zoom * Math.exp(-e.deltaY * (e.deltaMode ? .05 : .0014)), .25, 40); go() }, { passive: false })
  box.ondblclick = e => { const p = nearest(e); if (p) { cx = p.x; cy = p.y; cz = p.z; R = radius(); go() } }
  box.tabIndex = 0; box.onkeydown = e => { if (e.target !== box) return; const d = { ArrowLeft: [-.12, 0], ArrowRight: [.12, 0], ArrowUp: [0, -.1], ArrowDown: [0, .1] }[e.key]; if (d) { yaw += d[0]; pitch = clamp(pitch + d[1], -1.5, 1.5) } else if (e.key === '+' || e.key === '=') zoom *= 1.3; else if (e.key === '-') zoom /= 1.3; else return; drift = false; e.preventDefault(); e.stopPropagation(); go() }
  const ro = new ResizeObserver(() => { W = box.clientWidth; H = box.clientHeight; canvas.style.width = `${W}px`; canvas.style.height = `${H}px`; canvas.width = 0; go() }); ro.observe(box)
  const v = { zoom: f => { zoom = clamp(zoom * f, .25, 40); go() }, fit: () => { cx = cy = cz = 0; zoom = 1; R = radius(); yaw = .6; pitch = .42; go() } }
  box.append(zoomButtons(() => v)); canvas.setAttribute('role', 'img'); canvas.setAttribute('aria-label', called(sheet) || tr('Carte d\'étoiles'))
  return { draw: go, pick: p => { picked = p; second = null; tell(); go() }, look: p => { cx = p.x; cy = p.y; cz = p.z; go() }, mark: p => { picked = p; go() }, end: () => { ro.disconnect(); cancelAnimationFrame(raf); raf = 0 } }
}
