// ------------------------------------------------------------------ grounds that are drawn here: an island that nobody has seen, paper, the sea, the Earth

/** Smooth noise: hills that go on from one square to the next. */
function hills(seed) { const r = dice(seed), g = Array.from({ length: 4096 }, () => r()), at = (x, y) => g[((x & 63) + (y & 63) * 64)], f = t => t * t * (3 - 2 * t); return (x, y) => { const i = Math.floor(x), j = Math.floor(y), u = f(x - i), v = f(y - j); return (at(i, j) * (1 - u) + at(i + 1, j) * u) * (1 - v) + (at(i, j + 1) * (1 - u) + at(i + 1, j + 1) * u) * v } }

/** The lines where the ground comes out of the water at a height: closed, one after the other, in units of the grid. */
function contours(v, w, hh, level) {
  const segs = new Map(), key = (x, y) => `${x.toFixed(3)},${y.toFixed(3)}`, V = (x, y) => (x <= 0 || y <= 0 || x >= w - 1 || y >= hh - 1 ? -1 : v[y * w + x])
  const mid = (a, b, p, q) => { const t = (level - a) / (b - a || 1e-9); return [p[0] + (q[0] - p[0]) * t, p[1] + (q[1] - p[1]) * t] }
  for (let y = 0; y < hh - 1; y++) for (let x = 0; x < w - 1; x++) {
    const a = V(x, y), b = V(x + 1, y), c = V(x + 1, y + 1), d = V(x, y + 1), k = (a > level ? 8 : 0) | (b > level ? 4 : 0) | (c > level ? 2 : 0) | (d > level ? 1 : 0)
    if (k === 0 || k === 15) continue
    const T = () => mid(a, b, [x, y], [x + 1, y]), R = () => mid(b, c, [x + 1, y], [x + 1, y + 1]), B = () => mid(d, c, [x, y + 1], [x + 1, y + 1]), L = () => mid(a, d, [x, y], [x, y + 1])
    const add = (p, q) => segs.set(key(...p), [p, q]), S = { 1: [[B, L]], 2: [[R, B]], 3: [[R, L]], 4: [[T, R]], 5: [[T, L], [B, R]], 6: [[T, B]], 7: [[T, L]], 8: [[L, T]], 9: [[B, T]], 10: [[L, B], [R, T]], 11: [[R, T]], 12: [[L, R]], 13: [[B, R]], 14: [[L, B]] }[k]
    for (const [p, q] of S) add(p(), q())
  }
  const rings = []
  while (segs.size) { const [k0, [p, q]] = segs.entries().next().value; segs.delete(k0); const ring = [p]; let at = q; for (let n = 0; n < 9000; n++) { ring.push(at); const next = segs.get(key(...at)); if (!next) break; segs.delete(key(...at)); at = next[1] } if (ring.length > 8) rings.push(ring) }
  return rings
}
const smooth = (ring, k) => { const p = ring.map(([x, y]) => [x * k, y * k]), m = (a, b) => [(a[0] + b[0]) / 2, (a[1] + b[1]) / 2], f = v => v.toFixed(1); let d = ''; p.forEach((q, i) => { const n = p[(i + 1) % p.length], c = m(q, n); d += i ? `Q${f(q[0])} ${f(q[1])} ${f(c[0])} ${f(c[1])}` : `M${f(c[0])} ${f(c[1])}` }); return `${d}Z` }

/** An island with its mountains, its woods and its rivers. The same seed gives the same one, everywhere and always. */
function island(seed, ratio) {
  const W = 1000, H = Math.round(W / ratio), gw = 132, k = W / (gw - 1), gh = Math.ceil(H / k) + 1, n1 = hills(`${seed}a`), n2 = hills(`${seed}b`), r = dice(`${seed}c`), v = new Float32Array(gw * gh), pull = .55 + r() * .3, ox = r() * 50, oy = r() * 50
  for (let y = 0; y < gh; y++) for (let x = 0; x < gw; x++) { const dx = (x / gw - .5) * 2.1, dy = (y / gh - .5) * 2.1, far = Math.pow(dx * dx + dy * dy, .9), q = n1(x / 17 + ox, y / 17 + oy) * .56 + n2(x / 8 + ox, y / 8 + oy) * .28 + n1(x / 3.6 + oy, y / 3.6 + ox) * .16; v[y * gw + x] = q * 1.35 - far * pull - .12 }
  const at = (px, py) => v[clamp(Math.round(py / k), 0, gh - 1) * gw + clamp(Math.round(px / k), 0, gw - 1)], land = contours(v, gw, gh, .18), coast = land.map(x => smooth(x, k)).join(''), g = s('g', {})
  // Three rings in the water, as on old charts.
  for (const [wd, o] of [[34, .1], [21, .16], [10, .26]]) g.append(s('path', { d: coast, fill: 'none', stroke: '#5b6f73', 'stroke-width': wd, 'stroke-linejoin': 'round', opacity: o }))
  g.append(s('path', { d: coast, fill: 'url(#at-land)', stroke: '#5a4630', 'stroke-width': 2.2, 'stroke-linejoin': 'round' }), s('path', { d: contours(v, gw, gh, .34).map(x => smooth(x, k)).join(''), fill: '#cdb98a', opacity: .55 }), s('path', { d: contours(v, gw, gh, .47).map(x => smooth(x, k)).join(''), fill: '#b79f70', opacity: .5 }))
  const put = [], free = (x, y, d) => put.every(p => (p[0] - x) ** 2 + (p[1] - y) ** 2 > d * d)
  const peaks = [], woods = []
  for (let i = 0; i < 5200 && peaks.length < 120; i++) { const x = r() * W, y = r() * H, q = at(x, y); if (q > .43 && free(x, y, 25)) { put.push([x, y]); peaks.push([x, y, .7 + (q - .43) * 3]) } }
  for (let i = 0; i < 5200 && woods.length < 260; i++) { const x = r() * W, y = r() * H, q = at(x, y); if (q > .23 && q < .41 && n2(x / 95 + 9, y / 95 + 4) > .53 && free(x, y, 13)) { put.push([x, y]); woods.push([x, y]) } }
  // Water goes down from the mountains, always to the lowest neighbour.
  for (let i = 0; i < 6 && peaks.length; i++) { let [x, y] = peaks[Math.floor(r() * peaks.length)], d = `M${x.toFixed(1)} ${y.toFixed(1)}`, n = 0; for (; n < 90; n++) { let best = null; for (let a = 0; a < 16; a++) { const nx = x + Math.cos(a * Math.PI / 8) * 9, ny = y + Math.sin(a * Math.PI / 8) * 9, q = at(nx, ny) + r() * .015; if (!best || q < best[2]) best = [nx, ny, q] } if (best[2] > at(x, y) + .02) break; [x, y] = best; d += `L${x.toFixed(1)} ${y.toFixed(1)}`; if (at(x, y) < .17) break } if (n > 5 && at(x, y) < .2) g.append(s('path', { d, fill: 'none', stroke: '#6d8a92', 'stroke-width': 2.4, 'stroke-linecap': 'round', 'stroke-linejoin': 'round' })) }
  for (const [x, y, z] of [...peaks.map(p => [...p]), ...woods.map(p => [...p, 0])].sort((a, b) => a[1] - b[1])) {
    if (z) { const w = 13 * z, t = 19 * z; g.append(s('path', { d: `M${(x - w).toFixed(1)} ${y.toFixed(1)}L${(x - w * .1).toFixed(1)} ${(y - t).toFixed(1)}L${(x + w).toFixed(1)} ${y.toFixed(1)}`, fill: '#d9c79c', stroke: '#5a4630', 'stroke-width': 1.5, 'stroke-linejoin': 'round' }), s('path', { d: `M${(x - w * .1).toFixed(1)} ${(y - t).toFixed(1)}L${(x + w * .12).toFixed(1)} ${(y - t * .5).toFixed(1)}L${(x - w * .02).toFixed(1)} ${(y - t * .3).toFixed(1)}L${(x + w * .3).toFixed(1)} ${y.toFixed(1)}L${(x + w).toFixed(1)} ${y.toFixed(1)}Z`, fill: '#8d7650', opacity: .6 })) }
    else g.append(s('path', { d: `M${x.toFixed(1)} ${y.toFixed(1)}v-3m-5 -1a5 5.500 0 1 1 10 0z`, fill: '#8f9a63', stroke: '#565c36', 'stroke-width': 1 }))
  }
  return { w: W, h: H, el: g, land: (x, y) => at(x * W, y * H) > .2 }
}

/** The ground of a map that has no picture: an SVG of a thousand across. */
/** One floor of a place under the ground: rooms cut in the rock, corridors between them, doors, and a way down. The same number gives the same floor. */
function dungeon(seed, W, H) {
  const r = dice(`floor${seed}`), g = 25, cols = Math.floor((W - 90) / g), rows = Math.floor((H - 90) / g), ox = (W - cols * g) / 2, oy = (H - rows * g) / 2, rooms = [], free = (x, y, w, h0) => rooms.every(q => x > q[0] + q[2] + 1 || q[0] > x + w + 1 || y > q[1] + q[3] + 1 || q[1] > y + h0 + 1), P = 'M', out = s('g', {})
  for (let i = 0; i < 260 && rooms.length < 15; i++) { const w = 3 + Math.floor(r() * 6), h0 = 2 + Math.floor(r() * 5), x = 1 + Math.floor(r() * (cols - w - 2)), y = 1 + Math.floor(r() * (rows - h0 - 2)); if (free(x, y, w, h0)) rooms.push([x, y, w, h0]) }
  const mid = q => [q[0] + Math.floor(q[2] / 2), q[1] + Math.floor(q[3] / 2)], halls = [], done = [rooms[0]], left = rooms.slice(1); while (left.length) { let best = null; for (const a of done) for (const b of left) { const [ax, ay] = mid(a), [bx, by] = mid(b), d = Math.abs(ax - bx) + Math.abs(ay - by); if (!best || d < best[0]) best = [d, a, b] } halls.push([mid(best[1]), mid(best[2])]); done.push(best[2]); left.splice(left.indexOf(best[2]), 1) } for (let i = 0; i < 3; i++) halls.push([mid(rooms[Math.floor(r() * rooms.length)]), mid(rooms[Math.floor(r() * rooms.length)])])
  const cells = new Set(), dig = (x, y) => cells.add(`${x},${y}`); for (const [x, y, w, h0] of rooms) for (let i = 0; i < w; i++) for (let j = 0; j < h0; j++) dig(x + i, y + j); for (const [[ax, ay], [bx, by]] of halls) { for (let x = Math.min(ax, bx); x <= Math.max(ax, bx); x++) dig(x, ay); for (let y = Math.min(ay, by); y <= Math.max(ay, by); y++) dig(bx, y) }
  let floor = '', walls = '', lines = '', hatch = ''; for (const c of cells) { const [x, y] = c.split(',').map(Number), X = ox + x * g, Y = oy + y * g; floor += `M${X} ${Y}h${g}v${g}h${-g}z`; lines += `M${X} ${Y}h${g}M${X} ${Y}v${g}`; for (const [dx, dy, d] of [[0, -1, `M${X} ${Y}h${g}`], [0, 1, `M${X} ${Y + g}h${g}`], [-1, 0, `M${X} ${Y}v${g}`], [1, 0, `M${X + g} ${Y}v${g}`]]) if (!cells.has(`${x + dx},${y + dy}`)) { walls += d; for (let i = 0; i < 5; i++) { const a = r() * g, q = 5 + r() * 9; hatch += dx ? `M${X + (dx > 0 ? g : 0)} ${Y + a}l${dx * q} ${(r() - .5) * 9}` : `M${X + a} ${Y + (dy > 0 ? g : 0)}l${(r() - .5) * 9} ${dy * q}` } } }
  out.append(s('path', { d: hatch, stroke: '#4c3a26', 'stroke-width': 1.3, opacity: .65 }), s('path', { d: floor, fill: '#f4e8c8' }), s('path', { d: lines, stroke: '#b79c6c', 'stroke-width': .6, opacity: .55, fill: 'none' }), s('path', { d: walls, stroke: '#2f2113', 'stroke-width': 4, 'stroke-linecap': 'square', fill: 'none' }))
  const [a, b] = [mid(rooms[0]), mid(rooms.at(-1))], stairs = ([x, y], down) => { const X = ox + x * g, Y = oy + y * g; for (let i = 0; i < 4; i++) out.append(s('rect', { x: X + 3 + (down ? i * 1.6 : 0), y: Y + 3 + i * 5, width: g - 6 - (down ? i * 3.2 : 0), height: 3.4, fill: '#5a4630' })) }; stairs(a, false); stairs(b, true); return out
}

function ground(sheet) {
  if (sheet.back === 'drawn') { const c = paintLand(sheet); c.className = 'at-ground'; c.setAttribute('aria-hidden', 'true'); return c }
  const W = 1000, H = Math.round(W / sheet.ratio), id = `at${uid()}`, sea = sheet.back === 'sea' || sheet.back === 'earth'
  const defs = s('defs', {}, s('linearGradient', { id: 'at-land', x1: 0, y1: 0, x2: .4, y2: 1 }, s('stop', { 'stop-color': '#e9dab2' }), s('stop', { offset: 1, 'stop-color': '#d9c493' })),
    s('radialGradient', { id, cx: .5, cy: .45, r: .8 }, ...(sea ? [s('stop', { 'stop-color': '#a9c3c6' }), s('stop', { offset: 1, 'stop-color': '#6f959e' })] : sheet.back === 'island' ? [s('stop', { 'stop-color': '#c9cfbe' }), s('stop', { offset: 1, 'stop-color': '#98a99f' })] : [s('stop', { 'stop-color': '#efe3c4' }), s('stop', { offset: 1, 'stop-color': '#cfb988' })])),
    s('filter', { id: `${id}g`, x: 0, y: 0, width: 1, height: 1 }, s('feTurbulence', { type: 'fractalNoise', baseFrequency: .012, numOctaves: 4, seed: 7 }), s('feColorMatrix', { values: '0 0 0 0 .32  0 0 0 0 .24  0 0 0 0 .13  0 0 0 .55 -.2' })))
  const svg = s('svg', { viewBox: `0 0 ${W} ${H}`, class: 'at-ground', 'aria-hidden': 'true', preserveAspectRatio: 'none' }, defs, s('rect', { width: W, height: H, fill: `url(#${id})` }))
  if (sheet.back === 'island') svg.append(island(sheet.seed || 1, sheet.ratio).el)
  if (sheet.back === 'dungeon') svg.append(dungeon(sheet.seed || 1, W, H))
  if (sheet.back === 'earth') { const g = s('g', { transform: `scale(${W / EARTH.w} ${H / EARTH.h})` }, s('path', { d: EARTH.edge, fill: '#86a9b1', stroke: '#4f6a70', 'stroke-width': 1.5 }), s('path', { d: EARTH.grid, fill: 'none', stroke: '#e8dfc6', 'stroke-width': .6, opacity: .35 }), s('path', { d: EARTH.land, fill: 'none', stroke: '#5c7a81', 'stroke-width': 7, 'stroke-linejoin': 'round', opacity: .3 }), s('path', { d: EARTH.land, fill: 'url(#at-land)', stroke: '#5a4630', 'stroke-width': .9, 'stroke-linejoin': 'round' })); svg.append(g) }
  svg.append(s('rect', { width: W, height: H, filter: `url(#${id}g)`, opacity: sheet.back === 'earth' ? .16 : .3 }))
  if (sheet.back !== 'earth') { const m = 16; svg.append(s('rect', { x: m, y: m, width: W - 2 * m, height: H - 2 * m, fill: 'none', stroke: '#5a4630', 'stroke-width': 2.4, opacity: .7 }), s('rect', { x: m + 6, y: m + 6, width: W - 2 * m - 12, height: H - 2 * m - 12, fill: 'none', stroke: '#5a4630', 'stroke-width': .9, opacity: .6 })) }
  return svg
}
