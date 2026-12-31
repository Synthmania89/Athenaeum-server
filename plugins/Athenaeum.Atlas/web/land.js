// ------------------------------------------------------------------ a land drawn from its outlines

/** The pieces of a drawn map: how each one is called, its colour on the flat map, and whether it is closed. */
const PIECES = { land: ['Terre', '#a9a86a', true], lake: ['Lac', '#7fa9ad', true], mountain: ['Montagnes', '#8d7f69', true], forest: ['Forêt', '#64803f', true], swamp: ['Marais', '#7d8a5c', true], desert: ['Désert', '#dcb877', true], snow: ['Neiges', '#e6edf0', true], realm: ['Pays', '#b98f5c', true], river: ['Rivière', '#5f97a3', false], road: ['Route', '#8a5f3b', false], wall: ['Muraille', '#6f6657', false] }
const TONES = { green: ['Prairies', '#97a457'], dry: ['Terres sèches', '#c9a766'], red: ['Terre rouge', '#b56c45'], jungle: ['Jungle', '#5d8747'], north: ['Lande', '#929c74'] }
const toneOf = sheet => (TONES[sheet.tone] ?? TONES.green)[1]
const REALM_INKS = ['#9fae5e', '#c2a45c', '#8a9f6b', '#b98f5c', '#7f9a78', '#ad9b5a', '#a7b06a', '#94885c']
const mix = (a, b, t) => { const f = s => [1, 3, 5].map(i => parseInt(s.slice(i, i + 2), 16)), x = f(a), y = f(b); return `#${x.map((v, i) => Math.round(v + (y[i] - v) * t).toString(16).padStart(2, '0')).join('')}` }
/** How large the land is in the units of the engine, where a mountain is one high and a town half a unit wide. */
const sizeOf = sheet => { const r = clamp(sheet.ratio || 1.5, .3, 4), w = clamp(sheet.wide || 62, 18, 90); return r >= 1 ? [w, w / r] : [w * r, w] }
/** A coast as the sea has left it: what was drawn with a few points gets its coves and its capes, always the same ones. */
function worn(p, W, H) {
  const n = p.length / 2; if (n > 6000) return p; const o = [], out = (x, y) => x <= 0 || y <= 0 || x >= W || y >= H, chance = (x, y) => { const v = Math.sin(x * 127.1 + y * 311.7) * 43758.5453; return v - Math.floor(v) - .5 }
  const cut = (ax, ay, bx, by, deep) => { const l = Math.hypot(bx - ax, by - ay); if (l < .3 || !deep) return; const d = chance(ax + bx, ay + by) * Math.min(.34, 1.6 / l), mx = (ax + bx) / 2 - (by - ay) * d, my = (ay + by) / 2 + (bx - ax) * d; cut(ax, ay, mx, my, deep - 1); o.push(mx, my); cut(mx, my, bx, by, deep - 1) }
  for (let i = 0; i < p.length; i += 2) { const j = (i + 2) % p.length; o.push(p[i], p[i + 1]); if (out(p[i], p[i + 1]) && out(p[j], p[j + 1])) continue; cut(p[i], p[i + 1], p[j], p[j + 1], 5) } return o
}
const middleOf = p => { let a = 0, x = 0, y = 0; for (let i = 0; i < p.length; i += 2) { const j = (i + 2) % p.length, c = p[i] * p[j + 1] - p[j] * p[i + 1]; a += c; x += (p[i] + p[j]) * c; y += (p[i + 1] + p[j + 1]) * c } if (Math.abs(a) < 1e-9) return [p[0], p[1]]; return [x / a / 3, y / a / 3] }
/** The same outline, always turning the same way: two that overlap are then one land. */
const turned = p => { let a = 0; for (let i = 0; i < p.length; i += 2) { const j = (i + 2) % p.length; a += p[i] * p[j + 1] - p[j] * p[i + 1] } if (a >= 0) return p; const o = []; for (let i = p.length - 2; i >= 0; i -= 2) o.push(p[i], p[i + 1]); return o }
const areaOf = p => { let a = 0; for (let i = 0; i < p.length; i += 2) { const j = (i + 2) % p.length; a += p[i] * p[j + 1] - p[j] * p[i + 1] } return Math.abs(a / 2) }
const insideOf = (p, x, y) => { let c = false; for (let i = 0, j = p.length - 2; i < p.length; j = i, i += 2) if (p[i + 1] > y !== p[j + 1] > y && x < (p[j] - p[i]) * (y - p[i + 1]) / (p[j + 1] - p[i + 1]) + p[i]) c = !c; return c }
/** A line through its points without a corner, in as few more points as it takes. */
function smoothed(p, closed) {
  const n = p.length / 2; if (n < 3 || n > 220) return p; const o = [], P = i => (closed ? (i + n) % n : clamp(i, 0, n - 1)), last = closed ? n : n - 1
  for (let i = 0; i < last; i++) { const [a, b, c, d] = [P(i - 1), P(i), P(i + 1), P(i + 2)], k = n > 90 ? 2 : 5; for (let s = 0; s < k; s++) { const t = s / k; for (const e of [0, 1]) { const [A0, B0, C0, D0] = [p[a * 2 + e], p[b * 2 + e], p[c * 2 + e], p[d * 2 + e]]; o.push(.5 * (2 * B0 + (C0 - A0) * t + (2 * A0 - 5 * B0 + 4 * C0 - D0) * t * t + (3 * B0 - A0 - 3 * C0 + D0) * t * t * t)) } } }
  if (!closed) o.push(p[p.length - 2], p[p.length - 1]); return o
}

/** The flat map: a sheet painted by hand, for the editor, the cards, and the devices that draw nothing in relief. */
function paintLand(sheet, W = 1600) {
  const H = Math.round(W / sheet.ratio), cv = document.createElement('canvas'); cv.width = W; cv.height = H; const c = cv.getContext('2d'), u = W / 1000, r = dice(sheet.id || 'land'), all = sheet.shapes ?? [], of = k => all.filter(v => v.kind === k), tone = toneOf(sheet)
  const path = (v, closed) => { const q = new Path2D(), p = closed ? turned(v.points) : v.points; for (let i = 0; i < p.length; i += 2) i ? q.lineTo(p[i] * W, p[i + 1] * H) : q.moveTo(p[i] * W, p[i + 1] * H); if (closed) q.closePath(); return q }
  c.lineJoin = c.lineCap = 'round'; const sea = c.createLinearGradient(0, 0, 0, H); sea.addColorStop(0, '#9dbcb8'); sea.addColorStop(1, '#8fb3b4'); c.fillStyle = sea; c.fillRect(0, 0, W, H)
  const lands = of('land').map(v => path(v, true)), coast = new Path2D(); for (const l of lands) coast.addPath(l)
  // The waters lighten as they come near the shore, in three lines, as on old maps.
  for (const [w, a] of [[46, .1], [30, .14], [17, .2], [8, .3]]) { c.strokeStyle = `rgba(236,240,222,${a})`; c.lineWidth = w * u; c.stroke(coast) }
  c.strokeStyle = 'rgba(52,36,18,.88)'; c.lineWidth = 3.8 * u; c.stroke(coast); c.save(); c.clip(coast); c.fillStyle = tone; c.fillRect(0, 0, W, H)
  for (const v of of('realm')) { c.fillStyle = v.color ?? REALM_INKS[of('realm').indexOf(v) % REALM_INKS.length]; c.globalAlpha = .8; c.fill(path(v, true)); c.globalAlpha = 1 }
  for (const [k, ink] of [['desert', '#dfbf83'], ['snow', '#eaf0f2'], ['swamp', '#7f8d5f']]) for (const v of of(k)) { c.save(); c.filter = `blur(${8 * u}px)`; c.fillStyle = ink; c.fill(path(v, true)); c.restore() }
  if (sheet.cold) { const g = c.createLinearGradient(0, sheet.cold[0] * H, 0, sheet.cold[1] * H); g.addColorStop(0, 'rgba(236,242,245,.95)'); g.addColorStop(1, 'rgba(236,242,245,0)'); c.fillStyle = g; c.fillRect(0, 0, W, H) }
  for (let i = 0; i < 2600; i++) { c.fillStyle = r() < .5 ? 'rgba(80,60,20,.05)' : 'rgba(255,248,214,.07)'; c.beginPath(); c.ellipse(r() * W, r() * H, (4 + r() * 26) * u, (1 + r() * 5) * u, -.4, 0, 7); c.fill() }
  c.restore()
  for (const v of of('lake')) { const q = path(v, true); c.fillStyle = '#8fb3b4'; c.fill(q); c.strokeStyle = 'rgba(62,44,24,.6)'; c.lineWidth = 1.4 * u; c.stroke(q) }
  for (const v of of('river')) { c.strokeStyle = '#6f9ca3'; c.lineWidth = (1.1 + (v.size ?? 2) * .55) * u; c.stroke(path(v)) }
  for (const v of of('road')) { c.strokeStyle = 'rgba(112,70,36,.8)'; c.lineWidth = 2 * u; c.setLineDash([7 * u, 5 * u]); c.stroke(path(v)); c.setLineDash([]) }
  // Trees and mountains stand up, those behind first.
  const stand = [], scatter = (v, gap, put) => { const p = v.points, xs = p.filter((_, i) => !(i % 2)), ys = p.filter((_, i) => i % 2), a = Math.min(...xs), b = Math.max(...xs), t = Math.min(...ys), e = Math.max(...ys), dx = gap * u / W, dy = gap * u * .62 / H; let row = 0; for (let y = t; y <= e; y += dy, row++) for (let x = a + (row % 2) * dx / 2; x <= b; x += dx) { const X = x + (r() - .5) * dx * .6, Y = y + (r() - .5) * dy * .5; if (insideOf(p, X, Y)) stand.push([Y * H, X * W, put, .8 + r() * .5]) } }
  const tree = (x, y, k) => { const s0 = 6.5 * u * k; c.fillStyle = 'rgba(40,44,20,.25)'; c.beginPath(); c.ellipse(x + s0 * .5, y, s0 * .9, s0 * .3, 0, 0, 7); c.fill(); c.fillStyle = '#5b7539'; c.beginPath(); c.arc(x, y - s0 * .9, s0 * .72, 0, 7); c.fill(); c.fillStyle = 'rgba(190,205,120,.55)'; c.beginPath(); c.arc(x - s0 * .22, y - s0 * 1.12, s0 * .34, 0, 7); c.fill(); c.strokeStyle = 'rgba(38,46,20,.75)'; c.lineWidth = .8 * u; c.beginPath(); c.arc(x, y - s0 * .9, s0 * .72, 0, 7); c.stroke() }
  const mount = high => (x, y, k) => { const s0 = (15 + high * 4) * u * k, w = s0 * .78; c.fillStyle = '#cdbf9d'; c.beginPath(); c.moveTo(x - w, y); c.lineTo(x - w * .16, y - s0); c.lineTo(x + w * .1, y - s0 * .92); c.lineTo(x + w, y); c.closePath(); c.fill(); c.fillStyle = 'rgba(88,70,48,.55)'; c.beginPath(); c.moveTo(x - w * .16, y - s0); c.lineTo(x + w * .1, y - s0 * .92); c.lineTo(x + w, y); c.lineTo(x + w * .12, y); c.lineTo(x - w * .02, y - s0 * .5); c.closePath(); c.fill(); if (high > 2) { c.fillStyle = 'rgba(250,250,244,.9)'; c.beginPath(); c.moveTo(x - w * .16, y - s0); c.lineTo(x - w * .4, y - s0 * .68); c.lineTo(x - w * .1, y - s0 * .74); c.lineTo(x + w * .02, y - s0 * .6); c.lineTo(x + w * .1, y - s0 * .92); c.closePath(); c.fill() } c.strokeStyle = 'rgba(58,42,24,.85)'; c.lineWidth = 1.1 * u; c.beginPath(); c.moveTo(x - w, y); c.lineTo(x - w * .16, y - s0); c.lineTo(x + w * .1, y - s0 * .92); c.lineTo(x + w, y); c.stroke() }
  for (const v of of('forest')) scatter(v, 11, tree); for (const v of of('mountain')) scatter(v, 24 + (v.size ?? 3) * 3, mount(v.size ?? 3)); stand.sort((a, b) => a[0] - b[0]); for (const [y, x, put, k] of stand.slice(0, 9000)) put(x, y, k)
  for (const v of of('wall')) { c.strokeStyle = '#4b4238'; c.lineWidth = 5 * u; c.stroke(path(v)); c.strokeStyle = '#d9cfb8'; c.lineWidth = 2.4 * u; c.setLineDash([5 * u, 4 * u]); c.stroke(path(v)); c.setLineDash([]) }
  return cv
}

/** A road goes round what is in its way: between two far points, it wanders. */
function wander(p) { const o = [p[0], p[1]], chance = (x, y) => { const v = Math.sin(x * 91.7 + y * 47.3) * 24634.63; return v - Math.floor(v) - .5 }, cut = (ax, ay, bx, by) => { const l = Math.hypot(bx - ax, by - ay); if (l < 1.6) return; const d = chance(ax + bx, ay + by) * .3, mx = (ax + bx) / 2 - (by - ay) * d, my = (ay + by) / 2 + (bx - ax) * d; cut(ax, ay, mx, my); o.push(mx, my); cut(mx, my, bx, by) }; for (let i = 0; i + 3 < p.length; i += 2) { cut(p[i], p[i + 1], p[i + 2], p[i + 3]); o.push(p[i + 2], p[i + 3]) } return smoothed(o) }

/** The same map for the engine: its outlines in its units, and what stands on them as the story goes. */
/** What a town can look like, when its climate is not enough to say it. */
const LOOKS = { '': 'Selon le climat', north: 'Pierre grise', south: 'Toits plats', pale: 'Pierre pâle', dark: 'Pierre noire', red: 'Briques rouges', skycastle: 'Nid d\'aigle', seastacks: 'Rochers dans la mer', lighthouse: 'Grande tour', canals: 'Canaux', rivercastle: 'Château au bord de l\'eau', whitecastle: 'Palais blanc', desertcity: 'Cité du désert', bridge: 'Pont fortifié', rock: 'Dans le roc', blackruin: 'Ruines géantes' }
const BUILT = { city: 'City', port: 'Town', village: 'Other', castle: 'Castle', tower: 'Castle', temple: 'Town', ruin: 'Ruin' }
function reliefOf(sheet, story, now) {
  const [W, H] = sizeOf(sheet), put = p => p.map((v, i) => v * (i % 2 ? H : W)), all = sheet.shapes ?? [], of = k => all.filter(v => v.kind === k), closed = v => { const p = put(v.points); return smoothed(p, true) }, tones = { '*': toneOf(sheet) }, realms = []
  const wash = (v, ink) => { const n = `r${realms.length}`; realms.push({ n, p: put(v.points) }); tones[n] = ink }
  of('realm').forEach((v, i) => wash(v, mix(v.color ?? REALM_INKS[i % REALM_INKS.length], toneOf(sheet), .25))); for (const l of sheet.lines) if (l.kind === 'area') wash(l, mix(l.color ?? '#b98f5c', toneOf(sheet), .55)); for (const v of of('desert')) wash(v, '#deb473'); for (const v of of('snow')) wash(v, '#e4ebee')
  const seen = p => !story || story.at(p.when) <= now + 1e-6
  return { map: {
    size: [W, H], land: of('land').map(v => ({ p: worn(put(v.points), W, H) })), lakes: of('lake').map(v => ({ p: worn(put(v.points), W, H) })), rivers: [...of('river')].map(v => ({ n: (v.size ?? 2) > 2 ? v.name || 'x' : null, p: put(v.points) })), roads: [...of('road').map(v => ({ s: v.size ?? 2, p: wander(put(v.points)) })), ...sheet.lines.filter(l => l.kind === 'road' && l.points.length > 3).map(l => ({ s: 2, p: wander(put(l.points)) }))], walls: of('wall').map(v => ({ p: put(v.points) })),
    mountains: of('mountain').map(v => ({ s: clamp(v.size ?? 3, 2, 4), p: put(v.points) })), forests: of('forest').map(v => ({ p: closed(v) })), swamps: of('swamp').map(v => ({ p: closed(v) })), realms,
    places: sheet.places.filter(seen).filter(p => p.x >= 0 && p.x <= 1 && p.y >= 0 && p.y <= 1).map(p => ({ n: p.id, x: p.x * W, y: p.y * H, t: BUILT[p.kind] ?? 'None', look: p.look, own: p })),
  }, tones, W, H }
}
