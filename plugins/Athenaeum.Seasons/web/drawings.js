// ================================================================== small drawings, made here from a few lines of path

const LEAD = '#221a2e'
const isLight = () => document.documentElement.dataset.tone === 'light'
/** The same numbers every time: what lies on a cover does not jump when the page is drawn again. */
const seeded = n => () => { n = (n * 1664525 + 1013904223) >>> 0; return n / 4294967296 }
const wave = (x, w, ...p) => p.reduce((s, [k, a, o]) => s + a * Math.sin((x / w) * k * 2 * Math.PI + o), 0)
const r1 = v => Math.round(v * 10) / 10

/** One piece, 20 across, around 0,0: what falls and what lies in the piles are the same things. `c`: its colour. */
const PIECES = {
  petal: c => `<path d="M0,9C-7,5-7,-5 0,-9C2,-6 7,3 0,9Z" fill="${c}"/><path d="M0,7C-1,2-1,-2 0,-6" stroke="#fff" stroke-opacity=".5" fill="none"/>`,
  blossom: c => [0, 72, 144, 216, 288].map(a => `<ellipse cy="-5.6" rx="3.9" ry="4.6" transform="rotate(${a})" fill="${c}"/>`).join('') + '<circle r="2.6" fill="#ffd05c"/>',
  heart: c => `<path d="M0,8C-12,-1-9,-9-4,-9C-1.5,-9 0,-7 0,-5C0,-7 1.5,-9 4,-9C9,-9 12,-1 0,8Z" fill="${c}"/><path d="M-5.5,-4.5Q-5,-6.5-3.2,-6.6" stroke="#fff" stroke-opacity=".8" stroke-width="1.5" stroke-linecap="round" fill="none"/>`,
  star: c => `<path d="M0,-9L2.6,-3.2L9,-2.8L4.2,1.4L5.8,7.6L0,4.2L-5.8,7.6L-4.2,1.4L-9,-2.8L-2.6,-3.2Z" fill="${c}"/>`,
  clover: c => `<path d="M0,0Q1,5-1,9" stroke="#2f7a38" stroke-width="1.8" fill="none"/>` + [0, 120, 240].map(a => `<path transform="rotate(${a})" d="M0,0C-6,-2-6,-9-2.5,-9C-1,-9 0,-7.5 0,-6.8C0,-7.5 1,-9 2.5,-9C6,-9 6,-2 0,0Z" fill="${c}"/>`).join(''),
  leaf: c => `<path d="M0,9C-1,6-6,7-8,3L-5,1L-9,-3L-4,-3.5L-4,-7L-1.5,-5L0,-10L1.5,-5L4,-7L4,-3.5L9,-3L5,1L8,3C6,7 1,6 0,9Z" fill="${c}"/><path d="M0,10V-5" stroke="${LEAD}" stroke-opacity=".45" fill="none"/>`,
  bat: c => `<path d="M10,-3C8,-6 4,-6 2.5,-3.5L1.2,-5.5L0,-4L-1.2,-5.5L-2.5,-3.5C-4,-6-8,-6-10,-3C-7.5,-3-6,-1.5-5.5,.5C-3.5,-.8-1.5,-.6 0,2C1.5,-.6 3.5,-.8 5.5,.5C6,-1.5 7.5,-3 10,-3Z" fill="${c}"/>`,
  page: c => `<path d="M-6,-8H4L7,-5V8H-6Z" fill="${c}"/><path d="M4,-8V-5H7M-3.5,-2H4M-3.5,1H4M-3.5,4H1.5" stroke="#8a7350" fill="none"/>`,
  strip: c => `<path d="M-3,-9H3V9H-3Z" fill="${c}"/><path d="M0,-6V5" stroke="#fff" stroke-opacity=".8" stroke-dasharray="2 1.5" fill="none"/>`,
  coin: c => `<circle r="7" fill="${c}"/><circle r="4.3" fill="none" stroke="#a8691a" stroke-opacity=".7"/>`,
  marigold: c => [0, 45, 90, 135, 180, 225, 270, 315].map(a => `<ellipse cy="-5.4" rx="3.1" ry="4" transform="rotate(${a})" fill="${c}"/>`).join('') + '<circle r="4" fill="#ff7a12"/><circle r="1.8" fill="#ffd05c"/>',
  egg: c => `<path d="M0,9C-6,9-7.5,4-6.5,-1C-5.5,-6-2.5,-9 0,-9C2.5,-9 5.5,-6 6.5,-1C7.5,4 6,9 0,9Z" fill="${c}"/><path d="M-6.5,1L-4,-1.5L-1.5,1L1,-1.5L3.5,1L6.6,-1.3" stroke="#fffaf0" stroke-width="1.8" fill="none"/>`,
  pumpkin: c => `<path d="M-1,-6C-1.5,-9 0,-10 2,-10" stroke="#5f8a3a" stroke-width="2.2" fill="none"/><ellipse cx="-4.5" cy="1.5" rx="4.5" ry="6.5" fill="${c}"/><ellipse cx="4.5" cy="1.5" rx="4.5" ry="6.5" fill="${c}"/><ellipse cy="1.5" rx="4.2" ry="7.2" fill="${c}"/>`,
  envelope: () => '<path d="M-6,-9H6V9H-6Z" fill="#d9222c"/><path d="M-6,-5L0,0L6,-5" stroke="#8a1218" fill="none"/><circle r="2.6" fill="#ffc62b"/>',
  cake: () => '<path d="M-9,-2V4Q-9,7 0,7Q9,7 9,4V-2Z" fill="#c9782a"/><ellipse cy="-2" rx="9" ry="4" fill="#f0b65e"/><path d="M-3,-2Q0,-4 3,-2Q0,0-3,-2Z" fill="#ffe0a0"/>',
  lamp: () => '<path d="M0,-1C-3,-3-2.5,-7 0,-10C2.5,-7 3,-3 0,-1Z" fill="#ffc23a"/><path d="M-9,-1.5C-5,.5 5,.5 9,-1.5C8.5,4 5,7 0,7C-5,7-8.5,4-9,-1.5Z" fill="#c9562a"/><path d="M-5,3.2H5" stroke="#ffd05c" stroke-width="1.5" stroke-dasharray="1.5 1.7"/>',
  holly: () => '<path d="M-1,1C-4,-6-9,-4-11,-7C-12,-3-15,-2-13,2C-9,1-6,5-1,1Z" fill="#2f9a48"/><path d="M1,1C4,-6 9,-4 11,-7C12,-3 15,-2 13,2C9,1 6,5 1,1Z" fill="#38b06a"/><circle cx="-2.6" cy="1.5" r="2.9" fill="#e8322f"/><circle cx="2.6" cy="1.5" r="2.9" fill="#e8322f"/><circle cy="-2.2" r="2.9" fill="#ff5a4f"/>',
  curl: c => `<path d="M-8,4Q-6,-6-3,0Q0,6 3,0Q6,-6 8,3" stroke="${c}" stroke-width="2.2" stroke-linecap="round" fill="none"/>`,
  crumb: c => `<path d="M-3.6,-2.4L3,-3.4L3.8,2.2L-3,3.2Z" fill="${c}" stroke="none"/>`,
}
const piece = (kind, c, x, y, k = 1, turn = 0) => `<g transform="translate(${r1(x)} ${r1(y)}) rotate(${Math.round(turn)}) scale(${r1(k * 10) / 10})">${PIECES[kind](c)}</g>`
const svgUrl = (w, h, body, line = .9) => `url("data:image/svg+xml,${encodeURIComponent(`<svg xmlns="http://www.w3.org/2000/svg" width="${w}" height="${h}" viewBox="0 0 ${w} ${h}"><g stroke="${LEAD}" stroke-width="${line}" stroke-linejoin="round">${body}</g></svg>`).replace(/%20/g, ' ').replace(/%3D/g, '=').replace(/%2F/g, '/').replace(/%3A/g, ':')}")`

// ------------------------------------------------------------------ what gathers on top of things
// A strip that repeats sideways without a seam, `TOP` above the edge of the box and the rest over it.

const TILE = 560, TOP = 20, TALL = 32
const heap = (x, seed, low, high) => { const v = low + (high - low) * (.5 + wave(x, TILE, [3, .3, seed], [5, .2, seed * 2.3], [9, .1, seed * 3.7])); return Math.max(low, Math.min(high, v)) }
/** Pieces lying on the edge, more of them where the heap is higher. */
function scattered(kinds, count, { low = 1, high = 13, size = .62, seed = 1, lie = false } = {}) {
  const rnd = seeded(seed * 7919), put = []
  for (let i = 0; i < count * 1.25; i++) {
    // A few tries for a place: most end up where the heap is.
    let x = 0, up = 0
    for (let n = 0; n < 4; n++) { x = rnd() * TILE; up = heap(x, seed, low, high); if (rnd() < (up / high) ** 1.6) break }
    const [kind, colours, k = 1, straight] = kinds[Math.floor(rnd() * kinds.length)]
    put.push([x, TOP + 2.5 - rnd() ** 1.3 * up * 1.2, kind, colours[Math.floor(rnd() * colours.length)], size * k * (.85 + rnd() * .35), straight ? (rnd() - .5) * 24 : lie ? 60 + rnd() * 60 : rnd() * 360])
  }
  put.sort((a, b) => a[1] - b[1])
  return put.map(([x, y, kind, c, k, t]) => [x, x < 14 ? x + TILE : x > TILE - 14 ? x - TILE : null].filter(v => v != null).map(v => piece(kind, c, v, y, k, t)).join('')).join('')
}
function drift(seed, { fill, shade, edge, extra = '' }) {
  const up = [], down = []
  for (let x = 0; x <= TILE; x += 8) {
    up.push([x, TOP - 1.6 - 16 * (.5 + wave(x, TILE, [3, .27, seed], [5, .15, seed * 2.3], [11, .06, seed * 3.7])) ** 1.35])
    down.push([x, TOP + 4.5 + wave(x, TILE, [5, 1.8, seed], [11, 1.5, seed * 1.7], [17, 1.1, seed * 2.9])])
  }
  const line = p => p.map(([x, y], i) => { if (!i) return `${r1(x)},${r1(y)}`; const [a, b] = p[i - 1]; return `C${r1((a + x) / 2)},${r1(b)} ${r1((a + x) / 2)},${r1(y)} ${r1(x)},${r1(y)}` }).join('')
  const back = [...down].reverse()
  return `<path d="M${line(up)}L${line(back)}Z" fill="${fill}" stroke="none"/><path d="M${line(back.map(([x, y]) => [x, y - 2.6]))}L${line(down)}Z" fill="${shade}" stroke="none"/>${edge ? `<path d="M${line(up)}" fill="none" stroke="${edge}" stroke-width="1.1"/><path d="M${line(down)}" fill="none" stroke="${edge}" stroke-width="1.1"/>` : ''}${extra}`
}
const tufts = (seed, colours) => {
  const rnd = seeded(seed * 104729); let s = ''
  for (let x = 2; x < TILE; x += 5) {
    const h = 3 + heap(x, seed, 0, 8) * rnd() + rnd() * 2, lean = (rnd() - .5) * 5
    s += `<path d="M${r1(x - 2)},${TOP + 3}Q${r1(x - 1)},${r1(TOP - h * .6)} ${r1(x + lean)},${r1(TOP - h)}Q${r1(x + 1.5)},${r1(TOP - h * .5)} ${r1(x + 3)},${TOP + 3}Z" fill="${colours[Math.floor(rnd() * colours.length)]}" stroke-width=".6"/>`
  }
  return s
}
const here = (kind, colours, spots, k, turn = 0) => spots.map(([x, y], i) => piece(kind, colours[i % colours.length], x, y, k, typeof turn === 'function' ? turn(i) : turn)).join('')
const PILES = {
  snow: (look, light) => drift(3, { fill: light ? '#ffffff' : '#fdfeff', shade: light ? '#c3d6ea' : '#cfe1f3', edge: light ? '#a9c1da' : '', extra: look.extra === 'holly' ? here('holly', [''], [[92, 13], [371, 11]], .72, i => (i ? 8 : -6)) : '' }),
  powder: () => {
    const c = ['#ff4fa0', '#ffd02e', '#2fb8e8', '#7ad04a', '#a05ae8', '#ff8c2b', '#ff4fa0']
    return `<defs><linearGradient id="p">${c.map((x, i) => `<stop offset="${r1(i / 6 * 100) / 100}" stop-color="${x}"/>`).join('')}</linearGradient></defs>` + drift(5, { fill: 'url(#p)', shade: 'rgba(40,10,60,.18)' }) + scattered([['crumb', c.slice(0, 6), .5]], 40, { seed: 5, high: 18 })
  },
  confetti: look => scattered([...Array(4).fill(['crumb', look.fall[0][2] ?? look.colours]), ['curl', look.fall[0][2] ?? look.colours, .8]], 150, { seed: 2, high: 12, size: .9 }),
  fortune: () => scattered([['petal', ['#ffb3cd', '#ff8fb5'], .8], ['petal', ['#ffd0e0'], .8], ['coin', ['#ffc62b'], .62]], 74, { seed: 4, high: 9, lie: true }) + here('envelope', [''], [[70, 13], [238, 14], [262, 15], [455, 13]], .62, i => [70, 14, 82, -76][i]),
  hearts: look => scattered([['heart', look.colours], ['heart', look.colours, .75], ['petal', ['#ffc3d8', '#ff9ab8'], .8]], 64, { seed: 6, high: 10 }),
  clovers: look => scattered([['clover', ['#4fbf5a', '#7ad04a', '#38a050']], ['clover', ['#5fcf6a']], ['coin', ['#ffc62b'], .55]], 70, { seed: 7, high: 10, size: .7 }),
  meadow: look => tufts(3, ['#5fbf5a', '#48a84a', '#86d36a']) + scattered([['blossom', look.colours]], 22, { seed: 8, high: 7, size: .55 }),
  petals: look => scattered([['petal', look.colours], ['petal', [...look.colours, '#fff0f6']], ['blossom', look.colours, .8]], 84, { seed: 9, high: 11, size: .62 }),
  stars: look => scattered([['star', look.colours], ['star', look.colours, .7], ['crumb', look.colours, .5]], 62, { seed: 10, high: 9, size: .62 }),
  eggs: look => tufts(5, ['#5fbf5a', '#48a84a', '#86d36a']) + here('egg', look.colours, [[40, 13.5], [58, 14.5], [172, 14], [296, 13], [313, 14.5], [330, 14], [468, 13.5]], .74, i => [-14, 18, 8, -10, 6, 24, -12][i]),
  pages: () => scattered([['page', ['#fff8e4', '#fff1cf']], ['page', ['#ffffff'], .8]], 44, { seed: 11, high: 8, size: .66, lie: true }),
  cakes: () => scattered([['petal', ['#ffd05c', '#ffe9a0'], .6]], 60, { seed: 12, high: 6, lie: true }) + here('cake', [''], [[66, 15], [84, 15], [75, 7.5], [255, 15], [420, 15], [437, 15]], .82),
  pumpkins: () => scattered([['leaf', ['#e8702a', '#c9432a', '#8f6ff0'], .8]], 58, { seed: 13, high: 8, size: .6 }) + here('pumpkin', ['#ff8c2b', '#f0761e'], [[60, 12], [80, 14], [226, 13], [388, 12], [410, 14]], .92, i => [-4, 6, 3, -5, 8][i]),
  marigolds: () => scattered([['marigold', ['#ff9a1f', '#ffb92e']], ['marigold', ['#ff8a12'], .8], ['petal', ['#ffb92e'], .6]], 60, { seed: 14, high: 9, size: .72 }),
  lamps: () => scattered([['petal', ['#ff9a1f', '#ffb92e', '#ff6f9c'], .75], ['marigold', ['#ff9a1f', '#ffb92e'], .7]], 58, { seed: 15, high: 6 }) + here('lamp', [''], [[72, 12], [214, 12], [350, 12], [490, 12]], .84),
  leaves: look => scattered([['leaf', look.colours], ['leaf', [...look.colours, '#b9772a']], ['leaf', look.colours, .75]], 78, { seed: 16, high: 12, size: .72 }),
  coins: () => scattered([['coin', ['#ffc62b', '#ffd86b'], .8], ['star', ['#5fa8ff', '#bfe0ff'], .7]], 54, { seed: 17, high: 8, size: .66 }),
}
const pileUrl = look => svgUrl(TILE, TALL, PILES[look.pile](look, isLight()), .8)

// ------------------------------------------------------------------ what hangs under the bar

const SPAN = 84, HANG = 34
/** A string in soft bows over two spans; something hangs every 21, turned with the string. */
function strung(count, draw, wire = '#a08f70') {
  const w = SPAN * 2, dip = x => 3 + 11 * (1 - ((x % SPAN) / SPAN * 2 - 1) ** 2)
  let s = `<path d="M0,3Q${SPAN / 2},25 ${SPAN},3Q${SPAN * 1.5},25 ${w},3" fill="none" stroke="${wire}" stroke-width="1.6"/>`
  for (let i = 0; i < count; i++) { const x = (i + .5) * w / count; s += `<g transform="translate(${r1(x)} ${r1(dip(x))}) rotate(${r1((x % SPAN / SPAN * 2 - 1) * -14)})">${draw(i)}</g>` }
  return [w, s]
}
const bulb = c => `<path d="M-2,-1H2V2.5H-2Z" fill="#3d5a44" stroke-width=".7"/><path d="M0,14C-5,10-4.5,3 0,2.5C4.5,3 5,10 0,14Z" fill="${c}"/><path d="M-1.7,6.5Q-1.6,4.8-.6,4.2" stroke="#fff" stroke-opacity=".9" stroke-width="1.1" fill="none"/>`
const of = (list, i) => list[i % list.length]
const STRINGS = {
  lights: c => strung(10, i => bulb(of(c, i)), '#2c4a34'),
  icicles: () => { let s = ''; for (let x = 0; x < SPAN * 2; x += 7) { const h = 5 + 9 * (.5 + .5 * Math.sin(x * .9)) * (.6 + .4 * Math.sin(x * .31 + 1)); s += `<path d="M${x},0L${x + 3.5},${r1(h)}L${x + 7},0Z" fill="#e6f4ff" fill-opacity=".85" stroke="#8fb8dc" stroke-width=".7"/>` } return [SPAN * 2 - SPAN * 2 % 7, s] },
  pennants: c => strung(8, i => `<path d="M-8,0H8L0,16Z" fill="${of(c, i)}"/>`),
  papers: c => strung(6, i => `<path d="M-11,0H11V14L7.3,17L3.7,14L0,17L-3.7,14L-7.3,17L-11,14Z" fill="${of(c, i)}"/><path d="M0,3.5L2.5,7L0,10.5L-2.5,7Z" fill="#00000038" stroke="none"/><circle cx="-6.5" cy="6" r="1.5" fill="#00000038" stroke="none"/><circle cx="6.5" cy="6" r="1.5" fill="#00000038" stroke="none"/>`),
  lanterns: c => strung(4, i => `<path d="M0,0V3" fill="none"/><path d="M-4,3H4V5H-4Z" fill="#ffc62b"/><path d="M-4,5C-11,7-11,14-4,16H4C11,14 11,7 4,5Z" fill="${of(c, i)}"/><path d="M-1.5,5C-4,8-4,13-1.5,16M1.5,5C4,8 4,13 1.5,16" fill="none" stroke-opacity=".5"/><path d="M0,16V21" stroke="#ffc62b" stroke-width="1.6"/>`),
  hearts: c => strung(8, i => `<g transform="translate(0 9) scale(.8)">${PIECES.heart(of(c, i))}</g>`, '#b3466a'),
  blossoms: c => strung(9, i => `<g transform="translate(0 5) scale(${i % 2 ? .62 : .82}) rotate(${i * 40})">${PIECES.blossom(of(c, i))}</g>`, '#7a4a34'),
  marigolds: c => strung(15, i => `<g transform="translate(0 4) scale(.66) rotate(${i * 25})">${PIECES.marigold(of(c, i))}</g>`, '#a8691a'),
  moons: c => strung(8, i => (i % 2 ? `<path d="M0,0V4" fill="none"/><g transform="translate(0 9) scale(.68)">${PIECES.star(of(c, i))}</g>` : `<path d="M0,0V4" fill="none"/><path d="M3,4.5A6,6 0 1 0 5,14A5,5 0 1 1 3,4.5Z" fill="#ffd05c"/>`)),
  eggs: c => strung(8, i => `<path d="M0,0V3" fill="none"/><g transform="translate(0 10.5) scale(.8)">${PIECES.egg(of(c, i))}</g>`),
  pages: c => strung(7, i => `<g transform="translate(0 9) scale(.86)">${PIECES.page(of(c, i))}</g><path d="M-1.3,-2H1.3V3H-1.3Z" fill="#c98c4e" stroke-width=".7"/>`),
  strips: c => strung(9, i => `<path d="M0,0V2" fill="none"/><g transform="translate(0 11) scale(.95)">${PIECES.strip(of(c, i))}</g>`, '#4f9a46'),
  pumpkins: c => strung(7, i => (i % 2 ? `<path d="M0,0V4" fill="none"/><g transform="translate(0 7) scale(.95)">${PIECES.bat('#6a43a8')}</g>` : `<g transform="translate(0 10) scale(.82)">${PIECES.pumpkin('#ff8c2b')}</g>`)),
  leaves: c => strung(9, i => `<g transform="translate(0 7) scale(.82) rotate(${i % 2 ? 172 : 190})">${PIECES.leaf(of(c, i))}</g>`, '#8a5426'),
}
const stringUrl = look => { const [w, s] = STRINGS[look.string](look.colours); return [svgUrl(w, HANG, s, .8), w] }
/** Only the bulbs of one turn out of two, as a soft light over them. */
function glowUrl(look, turn) {
  const [w] = STRINGS.lights(look.colours), dip = x => 3 + 11 * (1 - ((x % SPAN) / SPAN * 2 - 1) ** 2); let s = ''
  look.colours.forEach((c, i) => { s += `<radialGradient id="g${i}"><stop stop-color="${c}" stop-opacity=".95"/><stop offset=".4" stop-color="${c}" stop-opacity=".35"/><stop offset="1" stop-color="${c}" stop-opacity="0"/></radialGradient>` })
  for (let i = turn; i < 10; i += 2) { const x = (i + .5) * w / 10; for (const q of [x, x < 14 ? x + w : x - w]) s += `<circle cx="${r1(q)}" cy="${r1(dip(x) + 8.5)}" r="13" fill="url(#g${i % look.colours.length})" stroke="none"/>` }
  return svgUrl(w, HANG, s)
}
