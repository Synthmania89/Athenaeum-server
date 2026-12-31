// ------------------------------------------------------------------ lands and skies that are made up, and pieces of the real Earth: all of it can be changed afterwards

/** What a land can be like, for whoever starts from nothing. */
const LANDS = {
  continent: ['Un continent', 'Des royaumes, des montagnes et de longues rivières.', 'mountain', { tone: 'green', ratio: 1.35, wide: 60 }],
  archipelago: ['Un archipel', 'Des îles, des ports et beaucoup de mer.', 'ship', { tone: 'green', ratio: 1.5, wide: 48 }],
  north: ['Un royaume du Nord', 'Il neige en haut, et on se chauffe en bas.', 'castle', { tone: 'north', ratio: .8, cold: [.12, .62], wide: 56 }],
  desert: ['Un monde de sable', 'Des dunes, quelques puits, et des villes loin l\'une de l\'autre.', 'compass', { tone: 'dry', ratio: 1.4, wide: 54 }],
  jungle: ['Une terre sauvage', 'Une forêt que personne n\'a traversée.', 'trees', { tone: 'jungle', ratio: 1.2, wide: 44 }],
  island: ['Une île', 'Petite, haute, avec un secret au milieu.', 'waves', { tone: 'green', ratio: 1.25, wide: 28 }],
}

/** Noise that is the same for the same seed: soft hills between points taken by chance. */
function noiseOf(seed) {
  const r = dice(seed), N = 256, v = Float32Array.from({ length: N * N }, r), at = (x, y) => v[(y & 255) * N + (x & 255)], one = (x, y) => { const i = Math.floor(x), j = Math.floor(y), a = x - i, b = y - j, s0 = a * a * (3 - 2 * a), t = b * b * (3 - 2 * b); return (at(i, j) * (1 - s0) + at(i + 1, j) * s0) * (1 - t) + (at(i, j + 1) * (1 - s0) + at(i + 1, j + 1) * s0) * t }
  return (x, y, oct = 5) => { let s0 = 0, k = .5, n = 0; for (let o = 0; o < oct; o++) { s0 += one(x, y) * k; n += k; k *= .5; x = x * 2.03 + 17.1; y = y * 2.03 + 9.7 } return s0 / n }
}
/** The outlines of where a field is above a height: rings of points, from 0 to 1. */
function outlines(f, w, h, level, least = 12) {
  const g = new Float32Array((w + 2) * (h + 2)).fill(level - 1), G = (i, j) => g[(j + 1) * (w + 2) + i + 1]; for (let j = 0; j < h; j++) for (let i = 0; i < w; i++) g[(j + 1) * (w + 2) + i + 1] = f[j * w + i]
  const next = new Map(), key = (x, y) => `${x.toFixed(3)},${y.toFixed(3)}`, seg = (a, b) => { const k = key(...a); (next.get(k) ?? next.set(k, []).get(k)).push([a, b]) }, cut = (a, b) => clamp((level - a) / (b - a || 1e-9), 0, 1)
  for (let j = -1; j < h; j++) for (let i = -1; i < w; i++) {
    const a = G(i, j), b = G(i + 1, j), c = G(i + 1, j + 1), d = G(i, j + 1), n = (a > level ? 8 : 0) | (b > level ? 4 : 0) | (c > level ? 2 : 0) | (d > level ? 1 : 0); if (!n || n === 15) continue
    const T = [i + cut(a, b), j], R = [i + 1, j + cut(b, c)], B = [i + cut(d, c), j + 1], L = [i, j + cut(a, d)]
    for (const [p, q] of { 1: [[B, L]], 2: [[R, B]], 3: [[R, L]], 4: [[T, R]], 5: [[T, L], [B, R]], 6: [[T, B]], 7: [[T, L]], 8: [[L, T]], 9: [[B, T]], 10: [[L, B], [R, T]], 11: [[R, T]], 12: [[L, R]], 13: [[B, R]], 14: [[L, B]] }[n]) seg(p, q)
  }
  const rings = []; for (const list of next.values()) while (list.length) { const [a, b] = list.pop(), ring = [a]; let at = b; for (let guard = 0; guard < 20000; guard++) { ring.push(at); const l = next.get(key(...at)); if (!l?.length) break; at = l.pop()[1]; if (key(...at) === key(...a)) break } if (ring.length >= least) rings.push(ring.flatMap(([x, y]) => [+clamp((x + .5) / w, 0, 1).toFixed(4), +clamp((y + .5) / h, 0, 1).toFixed(4)])) }
  return rings.sort((a, b) => areaOf(b) - areaOf(a))
}
const thinned = (p, tol) => { const n = p.length / 2; if (n < 5) return p; const keep = new Uint8Array(n); keep[0] = keep[n - 1] = 1; const stack = [[0, n - 1]]; while (stack.length) { const [a, b] = stack.pop(); let far = 0, at = -1; const dx = p[b * 2] - p[a * 2], dy = p[b * 2 + 1] - p[a * 2 + 1], l = Math.hypot(dx, dy) || 1e-9; for (let i = a + 1; i < b; i++) { const d = l < 1e-7 ? Math.hypot(p[i * 2] - p[a * 2], p[i * 2 + 1] - p[a * 2 + 1]) : Math.abs((p[i * 2] - p[a * 2]) * dy - (p[i * 2 + 1] - p[a * 2 + 1]) * dx) / l; if (d > far) { far = d; at = i } } if (far > tol) { keep[at] = 1; stack.push([a, at], [at, b]) } } const o = []; for (let i = 0; i < n; i++) if (keep[i]) o.push(p[i * 2], p[i * 2 + 1]); return o }

/** Names that nobody has heard: syllables of one family for a land, so that its towns sound like neighbours. */
const TONGUES = [[['Al', 'Bel', 'Cor', 'Dor', 'El', 'Fen', 'Gal', 'Hal', 'Il', 'Lor', 'Mor', 'Nar', 'Or', 'Sil', 'Tir', 'Val'], ['a', 'e', 'i', 'o', 'an', 'en', 'ar', 'el', 'or', ''], ['dor', 'mir', 'wen', 'las', 'rion', 'thas', 'ven', 'dal', 'nor', 'reth', 'lin', 'gard']], [['Bra', 'Dun', 'Gor', 'Hro', 'Kar', 'Krag', 'Rag', 'Skar', 'Stor', 'Thor', 'Ulf', 'Vig', 'Ygg'], ['', '', 'e', 'a', 'un', 'en'], ['heim', 'vik', 'gard', 'fell', 'borg', 'dal', 'stad', 'ness', 'holm', 'mark']], [['Ash', 'Black', 'Cold', 'Deep', 'East', 'Fair', 'Grey', 'High', 'Iron', 'Long', 'Oak', 'Raven', 'Red', 'Silver', 'Stone', 'White', 'Winter'], [''], ['ford', 'haven', 'water', 'moor', 'field', 'gate', 'keep', 'wood', 'bridge', 'hollow', 'mere', 'port']], [['Az', 'Bar', 'Has', 'Ish', 'Jal', 'Kha', 'Maz', 'Naj', 'Qar', 'Sah', 'Tar', 'Zah'], ['a', 'i', 'u', 'ah', 'ir'], ['ra', 'dan', 'bad', 'mir', 'sha', 'rim', 'zar', 'tan', 'qat', 'nur']]]
function namesOf(r, family) { const [a, b, c] = TONGUES[family ?? Math.floor(r() * TONGUES.length)], had = new Set(), pick = l => l[Math.floor(r() * l.length)]; return () => { for (let i = 0; i < 40; i++) { const n = pick(a) + pick(b) + pick(c); if (!had.has(n)) { had.add(n); return n } } return `${pick(a)}${had.size}` } }

/** A land that nobody has walked on yet: its coasts, its heights, its rivers from the snow to the sea, its towns and the roads between them. */
function makeLand(kind, seed) {
  const [, , , look] = LANDS[kind] ?? LANDS.continent, ratio = look.ratio, w = ratio >= 1 ? 190 : Math.round(190 * ratio), h = Math.round(w / ratio), r = dice(`${kind}${seed}`), n = noiseOf(`${seed}a`), m = noiseOf(`${seed}b`), f = new Float32Array(w * h), k = 5.2 / Math.max(w, h)
  const hearts = kind === 'archipelago' ? Array.from({ length: 13 }, (_, i) => [.1 + (i % 5) * .2 + (r() - .5) * .14, .16 + Math.floor(i / 5) * .32 + (r() - .5) * .22, .035 + r() * .1]) : kind === 'island' ? [[.5, .5, .3]] : kind === 'north' ? [[.5, .12, .5], [.45 + r() * .15, .5, .34], [.4 + r() * .25, .78, .22]] : [[.38 + r() * .1, .5, .34], [.62 + r() * .1, .42 + r() * .2, .27], [.5, .72, .16], [.88, .18 + r() * .6, .06]]
  for (let j = 0; j < h; j++) for (let i = 0; i < w; i++) { const x = (i + .5) / w, y = (j + .5) / h, X = x + (m(i * k * 1.4, j * k * 1.4, 3) - .5) * .2, Y = y + (m(i * k * 1.4 + 40, j * k * 1.4, 3) - .5) * .2; let v = 0; for (const [a, b, s0] of hearts) v = Math.max(v, 1 - Math.hypot((X - a) * Math.min(ratio, 1.2), (Y - b) / Math.max(1, 1 / ratio * .8)) / (s0 * 1.75)); const edge = Math.min(x, 1 - x, kind === 'north' ? 1 : y, 1 - y); f[j * w + i] = v + (n(i * k * 1.7, j * k * 1.7, 6) - .5) * .95 - Math.max(0, .055 - edge) * 14 }
  const level = kind === 'archipelago' ? .42 : .27, shapes = [], rings = outlines(f, w, h, level, 14).filter(p => areaOf(p) > .00045), sample = (g, x, y) => g[clamp(Math.floor(y * h), 0, h - 1) * w + clamp(Math.floor(x * w), 0, w - 1)]
  // A ring whose middle is under water is a lake in the ring that holds it.
  for (const p of rings) { const holder = rings.find(q => q !== p && areaOf(q) > areaOf(p) && insideOf(q, p[0], p[1])); shapes.push({ kind: holder ? 'lake' : 'land', points: thinned(p, .0009) }) }
  const wet = (x, y) => x <= 0 || y <= 0 || x >= 1 || y >= 1 || sample(f, x, y) <= level
  // How far each point is from the sea, step by step.
  const far = new Float32Array(w * h).fill(1e9), todo = []; for (let i = 0; i < w * h; i++) if (f[i] <= level) { far[i] = 0; todo.push(i) } for (let q = 0; q < todo.length; q++) { const i = todo[q], x = i % w; for (const j of [x ? i - 1 : -1, x < w - 1 ? i + 1 : -1, i - w, i + w]) if (j >= 0 && j < w * h && far[j] > far[i] + 1) { far[j] = far[i] + 1; todo.push(j) } }
  const ridge = new Float32Array(w * h), wood = new Float32Array(w * h); for (let j = 0; j < h; j++) for (let i = 0; i < w; i++) { const q = j * w + i, a = 1 - Math.abs(m(i * k * 1.15 + 9, j * k * 1.15 + 3, 4) * 2 - 1); ridge[q] = far[q] < 5 ? 0 : a * smooth0(4, 15, far[q]); wood[q] = far[q] < 2 ? 0 : n(i * k * 2.4 + 70, j * k * 2.4 + 20, 4) - (ridge[q] > .86 ? .4 : 0) }
  const high = kind === 'desert' ? .935 : kind === 'archipelago' || kind === 'island' ? .8 : .9; for (const p of outlines(ridge, w, h, high, 10).filter(p => areaOf(p) > .0007).slice(0, 14)) shapes.push({ kind: 'mountain', points: thinned(p, .0016), size: areaOf(p) > .006 ? 4 : areaOf(p) > .002 ? 3 : 2 })
  const woods = { desert: .74, jungle: .47, north: .57 }[kind] ?? .585; for (const p of outlines(wood, w, h, woods, 10).filter(p => areaOf(p) > .0006).slice(0, 26)) shapes.push({ kind: 'forest', points: thinned(p, .0016) })
  if (kind === 'desert') for (const p of outlines(Float32Array.from(far, (v, i) => v * (.6 + n(i % w * k * 1.2, Math.floor(i / w) * k * 1.2, 3))), w, h, 9, 12).filter(p => areaOf(p) > .003).slice(0, 5)) shapes.push({ kind: 'desert', points: thinned(p, .002) })
  // Rivers go down to the sea, the shortest way that the hills leave them.
  const mounts = shapes.filter(v => v.kind === 'mountain'), rivers = []
  for (const v of mounts) for (let t = 0; t < (v.size ?? 2) - (kind === 'desert' ? 2 : 1); t++) {
    let i = Math.floor(r() * v.points.length / 2) * 2, x = v.points[i], y = v.points[i + 1]; const line = [x, y]; let turn = r() * 6
    for (let s0 = 0; s0 < 400 && !wet(x, y); s0++) { let best = null, bd = 1e9; for (let a = 0; a < 12; a++) { const X = x + Math.cos(a * .5236 + turn) * 1.6 / w, Y = y + Math.sin(a * .5236 + turn) * 1.6 / h, d = wet(X, Y) ? -1 : sample(far, X, Y) + n(X * 21, Y * 21, 3) * 5 + sample(ridge, X, Y) * 3; if (d < bd) { bd = d; best = [X, Y] } } [x, y] = best; turn += .3; line.push(x, y); if (rivers.some(q => { for (let j = 0; j < q.length; j += 2) if (Math.hypot((q[j] - x) * ratio, q[j + 1] - y) < .006) return true })) break }
    if (line.length > 14) rivers.push(line)
  }
  for (const p of rivers.sort((a, b) => b.length - a.length).slice(0, 12)) shapes.push({ kind: 'river', points: thinned(p.map(v => +v.toFixed(4)), .0012), size: p.length > 50 ? 3 : 2 })
  // Towns: where a river meets the sea first, then along the shores and the rivers, never too near to one another.
  const spots = [], free = (x, y, d) => !wet(x, y) && spots.every(q => Math.hypot((q[0] - x) * ratio, q[1] - y) > d) && sample(ridge, x, y) < high - .05, put = (x, y, kind0, d) => { if (free(x, y, d)) spots.push([x, y, kind0]) }
  for (const p of rivers) { const j = Math.max(0, p.length - 8); put(p[j], p[j + 1], spots.length < 3 ? 'city' : 'port', .11) }
  for (let t = 0; t < 900 && spots.length < (kind === 'desert' ? 11 : 24); t++) { const x = r(), y = r(), d = sample(far, x, y); if (d < 1.5) continue; put(x, y, d < 5 ? r() < .6 ? 'port' : 'village' : sample(ridge, x, y) > .6 ? r() < .7 ? 'castle' : 'tower' : ['village', 'village', 'castle', 'ruin', 'temple', 'city'][Math.floor(r() * 6)], .085) }
  const family = { north: 1, desert: 3 }[kind], word = namesOf(r, family), places = spots.map(([x, y, kind0]) => ({ id: uid(), x: +x.toFixed(4), y: +y.toFixed(4), z: 0, name: word(), kind: kind0, when: null, ...(kind === 'desert' ? { look: 'south' } : {}) }))
  // Countries, as those who live there would share them: each around its largest town, with a border that nobody drew straight.
  const heads = places.filter(p => p.kind === 'city').slice(0, 6); if (heads.length > 1) heads.forEach((c, i) => { const g = Float32Array.from({ length: w * h }, (_, q) => { const x = (q % w + .5) / w + (n(q % w * k * 2, Math.floor(q / w) * k * 2, 3) - .5) * .14, y = (Math.floor(q / w) + .5) / h + (n(q % w * k * 2 + 30, Math.floor(q / w) * k * 2, 3) - .5) * .14, d = o => Math.hypot((o.x - x) * ratio, o.y - y); return f[q] <= level - .1 ? -1 : Math.min(...heads.filter(o => o !== c).map(d)) - d(c) }); const ring = outlines(g, w, h, 0, 10)[0]; if (ring) shapes.push({ kind: 'realm', points: thinned(ring, .002), name: word(), color: REALM_INKS[(i + Math.floor(seed)) % REALM_INKS.length] }) })
  // Roads: from town to town, the nearest first, over land.
  const big = places.filter(p => ['city', 'port', 'castle'].includes(p.kind)), joined = big.slice(0, 1), lines = [], over = (a, b) => { const p = [a.x, a.y], bend = (r() - .5) * .16, twist = (r() - .5) * .13; for (let t = 1; t < 9; t++) { const q = t / 9, c = Math.sin(q * Math.PI) * bend + Math.sin(q * Math.PI * 2) * twist * .5 + Math.sin(q * Math.PI * 3) * twist * .4, x = a.x + (b.x - a.x) * q - (b.y - a.y) * c, y = a.y + (b.y - a.y) * q + (b.x - a.x) * c; if (wet(x, y) || sample(ridge, x, y) > high) return null; p.push(+x.toFixed(4), +y.toFixed(4)) } return [...p, b.x, b.y] }
  for (const p of big.slice(1)) { const to = joined.map(o => [o, Math.hypot((o.x - p.x) * ratio, o.y - p.y)]).sort((a, b) => a[1] - b[1]).slice(0, 3); for (const [o] of to) { const l = over(o, p); if (l) { shapes.push({ kind: 'road', points: l, size: o.kind === 'city' || p.kind === 'city' ? 1 : 2 }); break } } joined.push(p) }
  return { type: 'map', back: 'drawn', ratio: +ratio.toFixed(4), seed, wide: look.wide, tone: look.tone, cold: look.cold ?? null, shapes, places, lines, people: [], ties: [] }
}
const smooth0 = (a, b, v) => { v = clamp((v - a) / (b - a), 0, 1); return v * v * (3 - 2 * v) }

/**
 * A piece of the real Earth between two longitudes and two latitudes, as a land that can be walked on, and `at(lon, lat)`, where a place of it stands on the sheet. `E`
 * is earth.json: hundredths of a degree.
 */
function earthLand(E, [west, south, east, north], { tone, detail = 1 } = {}) {
  const world = east - west > 200, my = l => (world ? l : Math.log(Math.tan(Math.PI / 4 + clamp(l, -84, 84) * Math.PI / 360)) * 180 / Math.PI), top = my(north), low = my(south), ratio = (east - west) / (top - low), at = (lon, lat) => [((lon < west - 1e-9 ? lon + 360 : lon) - west) / (east - west), (top - my(lat)) / (top - low)]
  const put = p => { const o = []; for (let i = 0; i < p.length; i += 2) { const lon = p[i] / 100, q = at(lon, p[i + 1] / 100); o.push((lon - west) / (east - west) + (east > 180 && lon < west - 180 + (east - 180) / 2 ? 360 / (east - west) : 0), q[1]) } return o }
  // What passes the edge is cut there, a little outside of what is seen.
  const cut = (p, closed) => { const M = .02; let q = []; for (let i = 0; i < p.length; i += 2) q.push([p[i], p[i + 1]]); if (!closed) { const out = []; let run = []; for (const a of q) { if (a[0] > -M && a[0] < 1 + M && a[1] > -M && a[1] < 1 + M) run.push(a); else { if (run.length > 1) out.push(run); run = [] } } if (run.length > 1) out.push(run); return out }
    for (const [ax, lim, s0] of [[0, -M, 1], [0, 1 + M, -1], [1, -M, 1], [1, 1 + M, -1]]) { const n = []; for (let i = 0; i < q.length; i++) { const a = q[i], b = q[(i + 1) % q.length], A0 = (a[ax] - lim) * s0 >= 0, B0 = (b[ax] - lim) * s0 >= 0; if (A0) n.push(a); if (A0 !== B0) { const t = (lim - a[ax]) / (b[ax] - a[ax]); n.push([a[0] + (b[0] - a[0]) * t, a[1] + (b[1] - a[1]) * t]) } } q = n; if (q.length < 3) return [] } return [q] }
  const tol = .0007 / detail, shapes = [], add = (kind, p, closed, least, more) => { for (const q of cut(put(p), closed)) { const f = thinned(q.flat().map(v => +v.toFixed(4)), tol); if (f.length >= (closed ? 6 : 4) && (!closed || areaOf(f) > least)) shapes.push({ kind, points: f, ...more }) } }
  for (const p of E.land) add('land', p, true, .00001); for (const p of E.lakes) add('lake', p, true, .00003)
  const wide = east - west; for (const [r, p] of E.rivers) if (r <= (wide > 200 ? 3 : wide > 90 ? 4 : wide > 45 ? 5 : wide > 20 ? 6 : 7)) add('river', p, false, 0, { size: r < 3 ? 3 : r < 6 ? 2 : 1 })
  for (const [r, p] of E.mountains) add('mountain', p, true, .0002, { size: r <= 2 ? 4 : r <= 4 ? 3 : 2 }); for (const p of E.deserts) add('desert', p, true, .0008); for (const p of E.swamps) add('swamp', p, true, .0003)
  // Snow begins where it does: around the polar circle, and further north by the sea.
  const y = l => (top - my(l)) / (top - low), cold = north > 55 ? [+y(72).toFixed(3), +y(56).toFixed(3)] : null
  return { sheet: { type: 'map', back: 'drawn', ratio: +ratio.toFixed(4), wide: (east - west) / Math.min(ratio, 1) < 5 ? 36 : (east - west) / Math.min(ratio, 1) < 14 ? 42 : east - west < 30 ? 50 : east - west < 70 ? 58 : 72, tone: tone ?? 'green', cold, shapes, places: [], lines: [], people: [], ties: [] }, at }
}

/** A sky that nobody has seen: suns, their worlds, and the lanes between those that are near. */
function makeSky(seed, count = 26) {
  const r = dice(`sky${seed}`), word = namesOf(r, 0), places = [], systems = {}
  for (let i = 0; i < count; i++) { let x, y, z, n = 0; do { const a = r() * 6.283, d = 2 + Math.sqrt(r()) * 46; [x, y, z] = [Math.cos(a) * d, Math.sin(a) * d, (r() - .5) * 13] } while (n++ < 40 && places.some(p => Math.hypot(p.x - x, p.y - y, p.z - z) < 6)); const kind = ['M', 'K', 'K', 'G', 'G', 'F', 'A'][Math.floor(r() * 7)], id = uid(); places.push({ id, name: word(), kind, x: +x.toFixed(2), y: +y.toFixed(2), z: +z.toFixed(2), when: null }); systems[id] = { planets: makeWorlds(r, word) } }
  const lines = []; for (const p of places) for (const q of places.filter(o => o !== p).sort((a, b) => Math.hypot(a.x - p.x, a.y - p.y, a.z - p.z) - Math.hypot(b.x - p.x, b.y - p.y, b.z - p.z)).slice(0, 2)) if (!lines.some(l => l.stops.includes(p.id) && l.stops.includes(q.id))) lines.push({ id: uid(), name: '', kind: 'road', points: [], stops: [p.id, q.id], color: '#7f9ad0', when: null, until: null })
  return { type: 'stars', back: 'empty', places, lines, people: [], ties: [], sky: { systems } }
}
/** The worlds of a sun: rock near it, one or two that are alive, giants further, and ice. */
function makeWorlds(r, word) {
  const out = [], pick = l => l[Math.floor(r() * l.length)], n = 3 + Math.floor(r() * 5); let au = .3 + r() * .3
  for (let i = 0; i < n; i++) {
    const zone = au < .6 ? 'hot' : au < 1.9 ? 'mild' : 'cold', k = zone === 'hot' ? pick(['rock', 'lava', 'rock']) : zone === 'mild' ? pick(['terra', 'terra', 'dry', 'rock']) : pick(['gas', 'gas', 'ice', 'dead']), seed = Math.floor(r() * 9999)
    const p = { n: word(), k, au: +au.toFixed(2), seed, r: +(k === 'gas' ? 6 + r() * 6 : k === 'ice' ? 3 + r() * 1.5 : .4 + r() * 1.1).toFixed(2) }
    if (k === 'terra') { p.sea = +(.35 + r() * .5).toFixed(2); p.tint = pick(['mild', 'eden', 'jungle', 'ocean', 'cold', 'fern', 'quilt']); if (r() < .4) p.lights = 1 } else if (k === 'rock') p.tint = pick(['grey', 'brown', 'mars']); else if (k === 'gas') { p.tint = pick(['jupiter', 'saturn', 'cream', 'candy', 'odin']); if (r() < .35) p.ring = r() < .5 ? 'wide' : 1 } else if (k === 'ice') p.tint = pick(['uranus', 'neptune'])
    if (k === 'gas' || r() < .35) p.moons = Array.from({ length: k === 'gas' ? 1 + Math.floor(r() * 3) : 1 }, (_, j) => ({ n: '', k: 'rock', r: +(.15 + r() * .2).toFixed(2), d: j + 1, tint: pick(['grey', 'white', 'brown']), seed: seed + j + 1 }))
    out.push(p); if (i === Math.floor(n / 2) && r() < .6) { au *= 1.6; out.push({ belt: 1, au: +au.toFixed(2) }) } au *= 1.55 + r() * .5
  }
  return out
}
