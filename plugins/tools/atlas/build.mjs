// Draws the maps that come with the Atlas and writes its catalogue:   node plugins/tools/atlas/build.mjs
// What it reads: the four lists beside it, and the coasts of the Earth in plugins/Athenaeum.Atlas/earth. What it writes: plugins/Athenaeum.Atlas/catalogue.json and ready/*.atlas.
// The pictures of the cards (ready/*.webp) are taken from the maps themselves in a browser, by cards.cjs.
import fs from 'node:fs'; import path from 'node:path'; import zlib from 'node:zlib'; import { fileURLToPath } from 'node:url'
import novels from './novels.mjs'; import legends from './legends.mjs'; import skies from './skies.mjs'; import fetched from './fetched.mjs'
const here = path.dirname(fileURLToPath(import.meta.url)), atlas = path.join(here, '../../Athenaeum.Atlas'), read = f => fs.readFileSync(path.join(atlas, f), 'utf8')
// The plugin's own painters, without the page around them.
const pre = `let count = 0; const uid = () => 'm' + (++count).toString(36), fresh = () => { count = 0 }, clamp = (v, a, b) => Math.max(a, Math.min(b, v)), tr = s => s; const dice = ${read('web/base.js').match(/(?:const dice = |function dice)([\s\S]*?)\n(?=const|\/\*\*|function)/)?.[0].replace(/^(const dice = |function dice)/, m => (m.startsWith('function') ? 'function' : '')) ?? 'null'};`
const make = new Function(`${pre}\n${read('web/land.js')}\n${read('web/make.js')}\nreturn { earthLand, noiseOf, areaOf, thinned, uid, fresh, dice }`)(), E = JSON.parse(read('earth/earth.json')), R = v => +v.toFixed(5)
const LANGS = ['en', 'fr', 'es', 'it', 'pt', 'de', 'ru', 'ja', 'ar'], pair = (en, fr) => (fr ? { fr } : undefined), of = (o, ch, all) => (ch == null ? null : { book: -1, at: R(ch / all), chapter: ch, of: all })

// ---------------------------------------------------------------- outlines by hand

/** A coast through a few points: the sea has eaten at it. */
function coast(points, seed, rough = .12, turns = 5) {
  const r = make.dice(`coast${seed}`); let p = points.map(v => [...v]); for (let k = 0; k < turns; k++) { const o = []; for (let i = 0; i < p.length; i++) { const a = p[i], b = p[(i + 1) % p.length], l = Math.hypot(b[0] - a[0], b[1] - a[1]), d = (r() - .5) * 2 * rough * l; o.push(a, [(a[0] + b[0]) / 2 - (b[1] - a[1]) / (l || 1) * d, (a[1] + b[1]) / 2 + (b[0] - a[0]) / (l || 1) * d]) } p = o } return p.flat().map(R)
}
/** A wood or a height around a point, that nobody would draw with a compass. */
function patch(x, y, rx, ry, seed) { const r = make.dice(`patch${seed}`), k = Array.from({ length: 5 }, () => [r() * 6.283, .06 + r() * .12]), o = []; for (let i = 0; i < 44; i++) { const a = i / 44 * 6.283; let d = 1; k.forEach(([p, s], j) => { d += Math.sin(a * (j + 2) + p) * s }); o.push(R(x + Math.cos(a) * rx * d), R(y + Math.sin(a) * ry * d)) } return o }
const hills = (kind, list, seed) => list.map(([x, y, rx, ry, size], i) => ({ kind, points: patch(x, y, rx, ry ?? rx, `${seed}${kind}${i}`), ...(size ? { size } : {}) })), line = (kind, pts, size) => ({ kind, points: pts.flat().map(R), size }), realm = (pts, color, name, seed) => ({ kind: 'realm', points: coast(pts, seed, .05, 4), color, ...name })
const OWN = {
  oz() {
    const c = [.5, .47], a = [.11, .1], b = [.89, .1], d = [.89, .9], e = [.11, .9]
    return { ratio: 1.45, wide: 40, tone: 'green', shapes: [{ kind: 'land', points: [-.05, -.05, 1.05, -.05, 1.05, 1.05, -.05, 1.05] },
      { kind: 'desert', points: [-.05, -.05, 1.05, -.05, 1.04, .07, .5, .055, -.04, .075] }, { kind: 'desert', points: [-.05, .94, .5, .955, 1.05, .935, 1.05, 1.05, -.05, 1.05] }, { kind: 'desert', points: [-.05, .02, .085, .03, .075, .5, .09, .97, -.05, .98] }, { kind: 'desert', points: [.915, .03, 1.05, .02, 1.05, .98, .91, .97, .925, .5] },
      realm([a, b, c], '#a68fc0', { name: 'Gillikin Country', names: { fr: 'Pays des Gillikins' } }, 'n'), realm([b, d, c], '#7f9fc4', { name: 'Munchkin Country', names: { fr: 'Pays des Munchkins' } }, 'e'), realm([d, e, c], '#cc8272', { name: 'Quadling Country', names: { fr: 'Pays des Quadlings' } }, 's'), realm([e, a, c], '#d8c064', { name: 'Winkie Country', names: { fr: 'Pays des Winkies' } }, 'w'),
      ...hills('forest', [[.665, .55, .05, .09], [.73, .41, .035, .045], [.4, .6, .03, .035], [.46, .665, .05, .03], [.3, .22, .08, .04], [.62, .16, .09, .035], [.6, .78, .04, .03], [.3, .85, .07, .025], [.84, .72, .03, .06]], 'oz'), ...hills('mountain', [[.2, .33, .05, .05, 3], [.5, .795, .06, .025, 3], [.16, .62, .03, .08, 3], [.45, .13, .08, .03, 4], [.75, .16, .06, .03, 3], [.7, .86, .06, .02, 2]], 'oz'),
      line('river', [[.45, .15], [.52, .24], [.6, .33], [.615, .45], [.6, .58], [.66, .7], [.74, .82], [.8, .93]], 3), line('river', [[.2, .36], [.27, .46], [.25, .6], [.31, .74], [.28, .92]], 2), line('road', [[.86, .5], [.8, .51], [.74, .49], [.67, .5], [.615, .48], [.56, .47], [.5, .47]], 1)] }
  },
  treasure() {
    return { ratio: .74, wide: 27, tone: 'green', shapes: [{ kind: 'land', points: coast([[.36, .05], [.5, .035], [.545, .1], [.57, .17], [.61, .1], [.7, .08], [.79, .16], [.82, .28], [.77, .38], [.8, .5], [.84, .6], [.78, .7], [.7, .76], [.62, .79], [.52, .83], [.49, .9], [.42, .96], [.31, .97], [.24, .88], [.23, .76], [.16, .66], [.19, .54], [.13, .42], [.2, .3], [.25, .16]], 'treasure', .1) }, { kind: 'land', points: coast([[.62, .87], [.7, .86], [.73, .91], [.67, .95], [.6, .92]], 'skeleton', .1, 4) },
      ...hills('mountain', [[.43, .5, .09, .07, 4], [.5, .27, .06, .045, 3], [.37, .73, .05, .04, 3], [.68, .3, .06, .035, 3]], 'treasure'), ...hills('forest', [[.6, .55, .1, .09], [.27, .46, .07, .11], [.55, .4, .08, .04], [.3, .24, .05, .06], [.62, .69, .06, .04], [.33, .85, .06, .05], [.72, .47, .04, .06]], 'treasure'), ...hills('swamp', [[.52, .77, .05, .03]], 'treasure'), line('river', [[.45, .57], [.5, .65], [.545, .72], [.56, .8]], 2), line('river', [[.6, .33], [.58, .25], [.575, .17]], 2)] }
  },
  lincoln() {
    return { ratio: 1.16, wide: 30, tone: 'jungle', shapes: [{ kind: 'land', points: coast([[.36, .12], [.52, .09], [.64, .12], [.74, .07], [.8, .1], [.76, .16], [.79, .2], [.83, .19], [.84, .26], [.77, .34], [.745, .42], [.735, .5], [.755, .58], [.82, .63], [.9, .68], [.955, .745], [.88, .765], [.8, .75], [.7, .735], [.6, .73], [.52, .75], [.44, .8], [.36, .86], [.26, .9], [.13, .955], [.08, .93], [.16, .86], [.22, .77], [.2, .66], [.23, .55], [.21, .44], [.22, .33], [.27, .2]], 'lincoln', .08) }, { kind: 'land', points: coast([[.775, .44], [.79, .45], [.785, .5], [.772, .49]], 'safety', .06, 3) },
      { kind: 'lake', points: coast([[.6, .36], [.65, .37], [.67, .42], [.64, .455], [.59, .43]], 'grant', .1, 4) }, ...hills('mountain', [[.43, .25, .1, .1, 4], [.33, .22, .04, .05, 3], [.55, .22, .05, .04, 3], [.7, .13, .03, .03, 2]], 'lincoln'), ...hills('forest', [[.32, .6, .08, .13], [.29, .78, .07, .06], [.45, .62, .06, .07], [.58, .63, .06, .05], [.43, .45, .1, .05], [.66, .3, .05, .04]], 'lincoln'), ...hills('swamp', [[.79, .66, .06, .028]], 'lincoln'),
      line('river', [[.38, .52], [.46, .56], [.55, .555], [.64, .53], [.7, .525], [.74, .52]], 3), line('river', [[.4, .34], [.34, .4], [.28, .44], [.22, .47]], 2), line('river', [[.5, .29], [.58, .32], [.62, .36]], 2), line('river', [[.55, .28], [.64, .29], [.72, .33], [.77, .345]], 2), line('road', [[.7, .5], [.6, .49], [.5, .46], [.4, .38]], 2)] }
  },
}

// ---------------------------------------------------------------- from the lists to the sheets

function mapOf(w, s, i) {
  let at = (x, y) => [x, y], base; if (s.make) base = OWN[s.make](); else { const l = make.earthLand(E, s.box, { tone: s.tone, detail: s.box[2] - s.box[0] < 12 ? 3 : s.box[2] - s.box[0] < 30 ? 1.6 : 1 }); base = l.sheet; at = l.at; if (s.cold) base.cold = s.cold; if (s.bare) base.shapes = base.shapes.filter(v => v.kind !== 'mountain') }
  const put = (x, y) => at(x, y).map(R), k = s.make ? 1 : 0, deg = r => Math.abs(at(s.box[0] + r, s.box[1])[0]), tall = (x, y, r) => Math.abs(at(x, y + r)[1] - at(x, y)[1])
  for (const [x, y, r] of s.woods ?? []) { const [a, b] = put(x, y); base.shapes.push({ kind: 'forest', points: patch(a, b, deg(r) * 2.2, tall(x, y, r), `${w.id}${x}`) }) }
  // Heights that the list of the Earth has not: around a point, or from a point to another.
  for (const [x, y, r, size = 3, x2, y2] of s.heights ?? []) { const n = x2 == null ? 1 : Math.max(2, Math.ceil(Math.hypot(x2 - x, y2 - y) / (r * 1.3))); for (let j = 0; j < n; j++) { const q = n > 1 ? j / (n - 1) : 0, X = x2 == null ? x : x + (x2 - x) * q, Y = x2 == null ? y : y + (y2 - y) * q, [a, b] = put(X, Y); base.shapes.push({ kind: 'mountain', points: patch(a, b, deg(r) * 1.35, tall(X, Y, r), `${w.id}h${X}`), size }) } }
  const run = p => { const o = []; for (let j = 0; j < p.length; j += 2) o.push(...put(p[j], p[j + 1])); return o }
  for (const p of s.rivers ?? []) base.shapes.push({ kind: 'river', points: run(p), size: 3 })
  // A valley that the river keeps green, on both of its banks.
  for (const p of s.green ?? []) { const a = [], b = []; for (let j = 0; j < p.length; j += 2) { a.push(p[j] - .27, p[j + 1]); b.unshift([p[j] + .27, p[j + 1]]) } base.shapes.push({ kind: 'swamp', points: run([...a, ...b.flat()]) }) } if (s.delta) base.shapes.push({ kind: 'realm', points: run(s.delta), color: '#8d9d50' })
  const when = o => (o.b ? { book: -o.b, at: o.a ?? 0.02 } : of(0, o.c, s.of)), noted = o => (o.e ? { note: o.e, ...(o.f && o.f !== o.e ? { notes: { fr: o.f } } : {}) } : {})
  const places = s.places.map(([en, fr, kind, x, y, o = {}]) => { const [a, b] = put(x, y); if (a < -.02 || a > 1.02 || b < -.02 || b > 1.02) throw new Error(`${w.id}: ${en} is off the map (${a}, ${b})`); return { id: make.uid(), name: en, ...(fr ? { names: { fr } } : {}), kind, x: a, y: b, ...noted(o), ...(o.r ? { rank: o.r } : {}), ...(o.l ? { look: o.l } : {}), ...(o.color ? { color: o.color } : {}), ...(when(o) ? { when: when(o) } : {}) } })
  const lines = (s.ways ?? []).map(([en, fr, color, pts, kind = 'journey']) => { const points = pts.flatMap(p => put(p[0], p[1])), stages = s.of ? pts.map((p, j) => (p[2] == null ? null : { point: j, when: of(0, p[2], s.of) })).filter(Boolean) : []; return { id: make.uid(), name: en, ...(fr ? { names: { fr } } : {}), kind, color, points, ...(stages.length > 1 ? { when: stages[0].when, until: stages.at(-1).when, stages } : {}) } })
  return { id: `sheet${i + 1}`, name: s.name?.en ?? '', ...(s.name ? { names: { fr: s.name.fr } } : {}), type: 'map', back: 'drawn', ratio: base.ratio, wide: s.wide ?? base.wide, seed: 1, tone: base.tone ?? 'green', ...(base.cold ? { cold: base.cold } : {}), shapes: base.shapes, places, lines, people: [], ties: [] }
}
function skyOf(w, s, i) {
  if (s.solar) return { id: `sheet${i + 1}`, name: '', type: 'stars', back: 'solar', ratio: 1.5, seed: 1, places: [], lines: [], people: [], ties: [] }
  const systems = {}, places = s.stars.map(([en, fr, kind, ra, dec, ly, said, planets]) => { const a = ra * Math.PI / 12, b = dec * Math.PI / 180, id = ly ? make.uid() : 'sol'; if (planets) systems[id] = { planets: planets.map(p => (p.belt ? { belt: 1, au: p.belt } : p)) }; return { id, name: en, ...(fr ? { names: { fr } } : {}), kind, x: R(ly * Math.cos(b) * Math.cos(a)), y: R(ly * Math.cos(b) * Math.sin(a)), z: R(ly * Math.sin(b)), rank: 1, ...(said ? { note: said[0], notes: { fr: said[1] } } : {}) } })
  return { id: `sheet${i + 1}`, name: '', type: 'stars', back: 'real', ratio: 1.5, seed: 1, places, lines: [], people: [], ties: [], ...(Object.keys(systems).length ? { sky: { systems } } : {}) }
}

// ---------------------------------------------------------------- the file: a zip, the same byte for byte when nothing changed

const crc = b => zlib.crc32(b) >>> 0
function zip(files) {
  const out = [], dir = []; let at = 0; for (const [name, data] of files) { const n = Buffer.from(name), z = zlib.deflateRawSync(data, { level: 9 }), h = Buffer.alloc(30); h.writeUInt32LE(0x04034b50, 0); h.writeUInt16LE(20, 4); h.writeUInt16LE(0x800, 6); h.writeUInt16LE(8, 8); h.writeUInt16LE(0, 10); h.writeUInt16LE(0x5c21, 12); h.writeUInt32LE(crc(data), 14); h.writeUInt32LE(z.length, 18); h.writeUInt32LE(data.length, 22); h.writeUInt16LE(n.length, 26); out.push(h, n, z)
    const c = Buffer.alloc(46); c.writeUInt32LE(0x02014b50, 0); c.writeUInt16LE(20, 4); c.writeUInt16LE(20, 6); h.copy(c, 8, 6, 28); c.writeUInt16LE(n.length, 28); c.writeUInt32LE(at, 42); dir.push(c, n); at += 30 + n.length + z.length }
  const d = Buffer.concat(dir), e = Buffer.alloc(22); e.writeUInt32LE(0x06054b50, 0); e.writeUInt16LE(files.length, 8); e.writeUInt16LE(files.length, 10); e.writeUInt32LE(d.length, 12); e.writeUInt32LE(at, 16); return Buffer.concat([...out, d, e])
}
const said = o => Object.fromEntries(LANGS.filter(l => o[l]).map(l => [l, o[l]])), ours = [...novels, ...legends, ...skies], ready = path.join(atlas, 'ready'); fs.mkdirSync(ready, { recursive: true }); let all = 0
for (const w of ours) {
  make.fresh(); const sheets = w.sheets.map((s, i) => (s.stars || s.solar ? skyOf : mapOf)(w, s, i)), bytes = zip([['map.json', Buffer.from(JSON.stringify({ athenaeum: 'atlas', version: 2, world: { id: w.id, name: w.name.en, names: said(w.name), category: w.category, sheets } }))]]); fs.writeFileSync(path.join(ready, `${w.id}.atlas`), bytes); all += bytes.length
}
const books = w => (w.books ?? []).map((b, i) => ({ title: said(b), ...(n => (n.length ? { names: n } : {}))([...(w.also?.[i] ?? []), /* for an Atlas from before the volumes */ ...(w.volumes ?? []).filter(v => v.from === i + 1 && v.names[0] !== b.fr).flatMap(v => v.names)]) }))
const entry = (w, sheets) => ({ id: w.id, category: w.category, name: said(w.name), text: said(w.text), authors: w.authors, sagas: w.sagas, books: books(w), ...(w.language ? { language: w.language } : {}), ...(w.covers ? { covers: w.covers } : {}), ...(w.volumes ? { volumes: w.volumes } : {}), sheets })
const worlds = [...fetched.map(w => entry(w, w.sheets)), ...ours.map(w => entry(w, [{ reader: 'ready', from: w.id, type: w.sheets.every(s => s.stars || s.solar) ? 'stars' : 'map', ...(w.sheets.length === 1 && w.sheets[0].name ? { name: w.sheets[0].name } : {}) }]))]
const file = path.join(atlas, 'catalogue.json'), text = `{\n"atlas": 1,\n"at": "${process.argv[2] ?? new Date().toISOString().slice(0, 10)}",\n"worlds": [\n${worlds.map(w => JSON.stringify(w)).join(',\n')}\n]\n}\n`; fs.writeFileSync(file, text)
console.log(`${ours.length} maps, ${(all / 1024).toFixed(0)} KB; ${worlds.length} universes in the catalogue, ${(text.length / 1024).toFixed(0)} KB`)
