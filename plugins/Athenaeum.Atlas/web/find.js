// ------------------------------------------------------------------ maps that are ready: worlds that belong to everybody, those that somebody gave, and the ground for one's own

const SHELVES = { fantasy: ['Fantasy', 'castle'], scifi: ['Science-fiction', 'rocket'], comics: ['BD, comics et mangas', 'images'], adventure: ['Aventures', 'compass'], real: ['Le monde réel', 'earth'], other: ['Autres', 'map'] }
let models = null, modelsAt = 0
/** What the catalogue has, with the books of each that are here. Asked for once in a while. */
async function catalogue(fresh) { if (!fresh && models && Date.now() - modelsAt < 300_000) return models; models = await A.api.get(`${API}/catalogue?lang=${A.lang()}`); modelsAt = Date.now(); return models }
const thumbOf = e => (e.thumb ? h('img.at-thumb', { src: new URL(`${API}/catalogue/${e.id}/thumb`, document.baseURI).href, alt: '', loading: 'lazy' }) : h('span.at-thumb.at-plain', { 'data-shelf': e.category }, ic(SHELVES[e.category]?.[1] ?? 'map')))

function modelCard(e) {
  const n = e.mine + e.comics.length
  return h('button.at-world-card', { type: 'button', 'data-here': n > 0, onclick: () => (e.world ? go(e.world) : aboutModel(e)) }, thumbOf(e), h('span.at-card-words', h('b', e.name), h('small', e.world ? tr('déjà dans votre Atlas') : n > 0 ? tr('pour des livres que vous avez') : e.ready ? tr('prête') : tr('à aller chercher'))), h('span.at-kinds', [...new Set(e.sheets.map(v => v.type))].map(t => h('i', { title: tr(TYPES[t][0]) }, ic(TYPES[t][1])))))
}
/** What it is, whose it is, and for whom to take it. */
function aboutModel(e, done) {
  let personal = !known?.share, busy = false; const credits = [...new Map(e.sheets.map(v => [`${v.credit.by}|${v.credit.licence}`, v.credit])).values()]
  const w = A.ui.dialog({ title: e.name, render: el => el.append(h('div.at-model', thumbOf(e), e.text && h('p', e.text), e.covers.length > 0 && h('div.at-covers', e.covers.map(c => h('img', { src: `img/${c}/200`, alt: '' }))), h('ul.at-credits', e.sheets.map(v => h('li', ic(TYPES[v.type][1]), v.name || tr(TYPES[v.type][0])))), h('p.at-dim', e.ready ? tr('Dessinée pour l\'Atlas. Vous pouvez tout y changer.') : tr('Ses données viennent de leur auteur, et restent sur votre serveur.')), credits.map(c => h('p.at-dim', [c.by, c.licence].filter(Boolean).join(', '), c.home && [' ', h('a', { href: c.home, target: '_blank', rel: 'noreferrer' }, tr('Voir la source'))])), known?.share && shareCheck(personal, v => { personal = v }))),
    foot: el => el.append(h('button.btn.btn-primary', { type: 'button', onclick: async b => { if (busy) return; busy = true; const t = b.currentTarget; t.disabled = true; t.textContent = tr('Un instant…'); try { const r = await A.api.post(`${API}/catalogue/${e.id}`, { personal, lang: A.lang() }); await all(true); models = null; w.close(); if (r.missed) A.toast(tr('Une partie de la carte n\'a pas pu être cherchée. Réessayez plus tard.')); done ? done(r.id) : go(r.id) } catch (x) { oops(x); busy = false; t.disabled = false; fill(t, ic('plus'), tr('Ajouter à mon Atlas')) } } }, ic('plus'), tr('Ajouter à mon Atlas'))) })
}

/** The page of the models, shelf by shelf; those of one's own books first. */
async function modelsPage(el) {
  const root = h('div'); el.replaceChildren(h('header.at-head', h('div.at-title', button('.btn.btn-ghost.btn-icon', tr('Atlas'), 'chevron-left', () => go()), h('div', h('h1.page-title', tr('Cartes prêtes')), h('p.at-dim', tr('Des mondes à ajouter en un geste, et de quoi commencer le vôtre.'))))), root, h('p.at-dim', tr('Un instant…')))
  let list; try { list = await catalogue() } catch (e) { el.lastChild.textContent = said(e?.message); return } if (!root.isConnected) return; el.lastChild.remove()
  const mine = list.filter(e => (e.mine > 0 || e.comics.length > 0) && !e.world), part = (name, cards, note0) => cards.length > 0 && h('section.at-part', h('h2.sect-title', name, h('small', num(cards.length))), note0 && h('p.at-dim', note0), h('div.at-worlds', cards))
  fill(root, part(tr('Pour vos livres'), mine.map(modelCard)), Object.entries(SHELVES).map(([k, [n]]) => part(tr(n), list.filter(e => (e.category in SHELVES ? e.category : 'other') === k && !mine.includes(e)).sort((a, b) => !!b.thumb - !!a.thumb).map(modelCard))),
    known?.make && part(tr('Commencer le vôtre'), beginnings().map(([name, text, icon, make, pic]) => h('button.at-world-card', { type: 'button', onclick: () => newWorld(known, { sheet: make }) }, pic(), h('span.at-card-words', h('b', tr(name)), h('small', tr(text)))))))
}

/** What a sheet can begin with: each gives a sheet, or a promise of one. */
function beginnings() {
  const seed = () => Math.floor(Math.random() * 1e6) + 1, flat = (k, n) => () => { const c = paintLand({ ...makeLand(k, n), id: k }, 520); c.className = 'at-thumb'; return c }, dark = () => h('span.at-thumb.at-swirl', { 'aria-hidden': 'true' }), svg = s0 => () => { const g = ground(s0); g.setAttribute('class', 'at-thumb'); g.setAttribute('preserveAspectRatio', 'xMidYMid slice'); return g }
  return [...Object.entries(LANDS).map(([k, [n, t, i]], j) => [n, t, i, () => makeLand(k, seed()), flat(k, 5 + j)]),
    ['Un coin de la Terre', 'Un pays, une mer, un continent : ses vraies côtes et ses montagnes.', 'earth', earthPick, svg({ back: 'earth', ratio: EARTH.w / EARTH.h })], ['Un donjon', 'Un étage de salles et de couloirs, tiré au hasard.', 'door', () => ({ type: 'map', back: 'dungeon', seed: seed(), ratio: 1.4 }), svg({ back: 'dungeon', seed: 4, ratio: 1.4 })],
    ['Une galaxie inventée', 'Des soleils, leurs planètes et les routes entre eux.', 'planet', () => makeSky(seed()), dark], ['Les étoiles voisines', 'Celles du ciel réel, en trois dimensions, et les vôtres parmi elles.', 'telescope', () => ({ type: 'stars', back: 'real' }), dark], ['Une feuille blanche', 'Du papier, et vos lieux.', 'map', () => ({ type: 'map', back: 'paper' }), svg({ back: 'paper', ratio: 1.5 })], ['Les personnages', 'Qui est qui, qui est lié à qui, et seulement jusqu\'à votre page.', 'users', () => ({ type: 'cast' }), dark]]
}
let globe = null; const earthData = () => (globe ??= A.api.get(`${API}/earth.json`).catch(e => { globe = null; throw e }))
const CORNERS = [['Europe', [-12, 34, 42, 71]], ['France', [-6, 41, 10, 52]], ['Îles britanniques', [-11.5, 49.4, 3, 61]], ['Méditerranée', [-8, 29, 38, 47]], ['Scandinavie et Islande', [-26, 53, 33, 72]], ['Proche-Orient', [24, 12, 64, 44]], ['Afrique', [-20, -36, 54, 38]], ['Inde', [64, 5, 100, 38]], ['Chine et Japon', [96, 17, 148, 54]], ['Japon', [127, 29.5, 147, 46.5]], ['Asie du Sud-Est', [92, -12, 142, 24]], ['Australie et Nouvelle-Zélande', [110, -48, 180, -8]], ['Amérique du Nord', [-170, 14, -50, 73]], ['Ouest américain', [-126, 28, -92, 50]], ['Québec et Grands Lacs', [-93, 40, -55, 60]], ['Caraïbes', [-99, 7, -58, 33]], ['Amérique du Sud', [-84, -57, -32, 14]], ['Le monde entier', [-180, -58, 180, 80]]]
/** Which piece of the Earth: a known one, or a square drawn on the globe laid flat. */
function earthPick() {
  return new Promise((yes, no) => {
    let box0 = null, w = null, done = false; const take = async b => { try { const E = await earthData(); done = true; w.close(); yes(earthLand(E, b).sheet) } catch (e) { oops(e) } }
    w = A.ui.dialog({ title: tr('Un coin de la Terre'), wide: true, onClose: () => { if (!done) no() }, render: el => {
      const map = h('div.at-globe', { style: { aspectRatio: '360 / 145' } }), rect = h('i', { hidden: true }), ok = h('button.btn.btn-primary', { type: 'button', disabled: true, onclick: () => take(box0) }, tr('Prendre ce morceau')); map.append(rect)
      void earthData().then(E => { const c = paintLand({ ...earthLand(E, [-180, -62, 180, 83]).sheet, id: 'globe' }, 1100); map.prepend(c) }).catch(oops); let from = null
      const spot = e => { const r = map.getBoundingClientRect(); return [clamp((e.clientX - r.left) / r.width, 0, 1), clamp((e.clientY - r.top) / r.height, 0, 1)] }
      map.onpointerdown = e => { from = spot(e); map.setPointerCapture(e.pointerId) }; map.onpointermove = e => { if (!from) return; const q = spot(e), a = Math.min(from[0], q[0]), b = Math.max(from[0], q[0]), c = Math.min(from[1], q[1]), d = Math.max(from[1], q[1]); rect.hidden = false; Object.assign(rect.style, { left: `${a * 100}%`, width: `${(b - a) * 100}%`, top: `${c * 100}%`, height: `${(d - c) * 100}%` }); box0 = [-180 + a * 360, 83 - d * 145, -180 + b * 360, 83 - c * 145]; ok.disabled = box0[2] - box0[0] < 4 || box0[3] - box0[1] < 3 }; map.onpointerup = () => { from = null }
      el.append(h('p.at-dim', tr('Tracez un rectangle sur la carte, ou prenez un morceau connu.')), map, h('div.at-corners', CORNERS.map(([n, b]) => h('button.chip', { type: 'button', onclick: () => take(b) }, tr(n)))), h('div.at-do', ok))
    } })
  })
}
/** A sheet as it is kept, from whatever it begins with. */
const sheetFrom = s0 => ({ id: uid(), name: '', places: [], lines: [], people: [], ties: [], ratio: 1.5, seed: 0, back: 'paper', ...s0 })
