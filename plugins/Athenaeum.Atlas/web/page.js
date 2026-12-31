// ------------------------------------------------------------------ pages

const TYPES = { map: ['Carte', 'map'], stars: ['Carte d\'étoiles', 'orbit'], cast: ['Personnages', 'users'] }
const sheetName = s0 => called(s0) || tr(TYPES[s0.type][0])
const go = (id, sheet) => A.navigate(`/p/atlas/worlds${id ? `/${id}${sheet ? `/${sheet}` : ''}` : ''}`)

/** One sheet, drawn as it is, with its line of the story when something on it depends on it: in relief, or among the stars, where the device can. */
function showSheet(root, x, sheet, story, { quiet = false } = {}) {
  const box = h('div.at-box'), timed = moments(sheet).length > 0; let view = null
  const line = timed && story.steps.length ? storyLine(story, () => view?.draw()) : null
  root.replaceChildren(box, ...(line && !quiet ? [line.el] : []))
  const deep = solid() && (sheet.type === 'stars' || sheet.type === 'map' && sheet.back === 'drawn')
  view = deep ? (sheet.type === 'map' ? solidView : skyView)(box, x, sheet, story, line, { quiet }) : (sheet.type === 'map' ? mapView : sheet.type === 'stars' ? starsView : castView)(box, x, sheet, story, line, null)
  if (timed) void story.count2(() => { line?.follow(); view?.draw() })
  if (sheet.credit && !quiet) root.append(h('p.at-credit', sheet.credit.home ? h('a', { href: sheet.credit.home, target: '_blank', rel: 'noreferrer' }, sheet.credit.by) : sheet.credit.by, ', ', sheet.credit.terms ? h('a', { href: sheet.credit.terms, target: '_blank', rel: 'noreferrer' }, sheet.credit.licence) : sheet.credit.licence))
  return { view, line, deep, end: () => view.end() }
}
/** The first time that somebody who may change a world sees it, a picture of it is kept for its card. */
function portrait(x, sheet, shown) {
  if (!x.edits || x.world.thumb || !shown.deep || sheet !== x.world.sheets.find(v => v.type !== 'cast')) return
  shown.view.ready(() => setTimeout(() => { try { const c = shown.view.shot(); if (!c?.width) return; const o = document.createElement('canvas'); o.width = 960; o.height = 600; const k = Math.max(960 / c.width, 600 / c.height); o.getContext('2d').drawImage(c, (960 - c.width * k) / 2, (600 - c.height * k) / 2, c.width * k, c.height * k); o.toBlob(async b => { if (!b) return; try { const r = await fetch(new URL(`${API}/${x.world.id}/thumb`, document.baseURI), { method: 'POST', headers: { 'Content-Type': 'application/octet-stream' }, body: b }); if (r.ok) { x.world.thumb = (await r.json()).thumb; askedAt = 0 } } catch { /* the card draws itself */ } }, 'image/webp', .86) } catch { /* not this time */ } }, 4500))
}

/** A small likeness of a sheet for its card. */
function glimpse(w) {
  if (w.thumb) return h('img.at-thumb', { src: pictureUrl(w.id, w.thumb), alt: '', loading: 'lazy' })
  const s0 = w.sheets.find(v => v.type === 'map') ?? w.sheets[0]
  if (s0?.type === 'map' && s0.picture) return h('img.at-thumb', { src: pictureUrl(w.id, s0.picture), alt: '', loading: 'lazy' })
  if (s0?.type === 'map' && s0.back !== 'drawn') { const g = ground({ back: s0.back, seed: s0.seed, ratio: s0.ratio }); g.setAttribute('class', 'at-thumb'); g.setAttribute('preserveAspectRatio', 'xMidYMid slice'); return g }
  if (s0?.type === 'map') return h('span.at-thumb.at-plain', ic('map'))
  const r = dice(w.id), dots = Array.from({ length: 26 }, () => [r() * 300, r() * 180, r()]); return s('svg', { viewBox: '0 0 300 180', class: 'at-thumb at-night', preserveAspectRatio: 'xMidYMid slice', 'aria-hidden': 'true' }, s('rect', { width: 300, height: 180, fill: '#0b1024' }), ...dots.slice(0, 9).map(([a, b], i) => i && s('line', { x1: dots[i - 1][0], y1: dots[i - 1][1], x2: a, y2: b, stroke: '#8ea5e0', 'stroke-width': .7, opacity: .5 })).filter(Boolean), ...dots.map(([a, b, m], i) => s('circle', { cx: a, cy: b, r: i < 9 ? 2 + m * 2.5 : .5 + m, fill: i < 9 ? '#ffe3a3' : '#cdd8ff' })))
}
/** Its card on the shelves of the Atlas; whoever may change it has a menu on the corner. */
const worldTile = w => (w.edits ? h('div.at-tile', worldCard(w), menuOf(called(w), () => [{ icon: 'pencil', label: tr('Modifier la feuille'), run: () => A.navigate(`/p/atlas/worlds/${w.id}/${w.sheets[0]?.id ?? ''}${w.sheets.length ? '/edit' : ''}`) }, { icon: 'download', label: tr('Exporter'), run: () => { location.href = new URL(`${API}/${w.id}/export`, document.baseURI).href } }, '-', { icon: 'trash', label: tr('Enlever la carte…'), danger: true, run: () => void removeWorld(w.id) }])) : worldCard(w))
const worldCard = w => h('button.at-world-card', { type: 'button', onclick: () => go(w.id) }, glimpse(w), h('span.at-card-words', h('b', called(w)), h('small', [w.books ? many(w.books, '{n} livre', '{n} livres') : w.series.length ? null : tr('Aucun livre encore'), w.personal ? tr('à vous seul') : null].filter(Boolean).join(', '))), h('span.at-kinds', w.sheets.slice(0, 5).map(v => h('i', { title: sheetName(v) }, ic(TYPES[v.type][1])))))

function worldsPage(el, at) {
  const [id, sheetId, mode] = (at?.rest ?? '').split('/'); let end = () => {}, off = false
  const clean = () => { end(); end = () => {} }
  if (id === 'galaxy') { void galaxyPage(el).then(e => { if (off) e?.(); else end = e ?? end }); return () => { off = true; clean() } }
  if (id === 'bin') { void binPage(el).then(e => { if (off) e?.(); else end = e ?? end }); return () => { off = true; clean() } }
  if (id === 'models') { void all().then(() => { if (!off) void modelsPage(el) }); return () => { off = true } }
  if (id) { let turn = 0; const run = () => { const mine = ++turn; clean(); void worldPage(el, id, sheetId, mode).then(e => { if (off || mine !== turn) e?.(); else end = e ?? end }) }; run(); if (mode !== 'edit') watchers.add(run); return () => { off = true; watchers.delete(run); clean() } }
  const load = async () => {
    let x; try { x = await all(true) } catch (e) { el.replaceChildren(h('p.at-dim', tr('Le serveur ne répond pas.'))); return }
    if (off) return
    const root = h('div'), hint = h('div'), plain = v => v.normalize('NFD').replace(/[\u0300-\u036f]/g, '').toLowerCase()
    // Those being read first, then each on the shelf of its kind.
    const draw = q => {
      const list = x.worlds.filter(w => !q || plain([called(w), w.name, stated(w), ...w.sheets.map(called)].join(' ')).includes(plain(q))), reading = q ? [] : list.filter(w => w.reached > 0 && w.reached <= w.books).slice(0, 6), part = (name, cards) => cards.length > 0 && h('section.at-part', h('h2.sect-title', name, h('small', num(cards.length))), h('div.at-worlds', cards))
      fill(root, part(tr('Dans vos lectures'), reading.map(worldTile)), Object.entries(SHELVES).map(([k, [n]]) => part(tr(n), list.filter(w => ((w.category ?? 'other') in SHELVES ? w.category ?? 'other' : 'other') === k && !reading.includes(w)).map(worldTile))), !q && x.galaxy && part(tr('Votre bibliothèque'), [h('button.at-world-card.at-galaxy', { type: 'button', onclick: () => go('galaxy') }, h('span.at-thumb.at-swirl', { 'aria-hidden': 'true' }), h('span.at-card-words', h('b', tr('Ma galaxie')), h('small', tr('Toute la bibliothèque en ciel : une étoile par livre, qui brille quand il est lu.'))))]), q && !list.length && h('p.at-dim', tr('Rien ne porte ce nom.')),
        !x.worlds.length && h('p.at-dim.at-empty', x.make ? tr('Ajoutez une carte prête, ou laissez l\'Atlas en dessiner une. Posez-y les lieux au fil de la lecture : ils s\'ouvriront à côté du livre.') : tr('Les mondes que les administrateurs feront paraîtront ici.')))
    }
    el.replaceChildren(h('header.at-head', h('div', h('h1.page-title', tr('Atlas')), h('p.at-dim', tr('Les mondes de vos livres : leurs cartes, leurs étoiles, leurs personnages.'))), h('div.at-do', x.bin > 0 && h('button.btn.btn-ghost', { type: 'button', title: tr('Corbeille'), onclick: () => go('bin') }, ic('trash'), h('span.at-count', num(x.bin))), x.worlds.length > 7 && h('input.input', { type: 'search', placeholder: tr('Chercher un monde…'), 'aria-label': tr('Chercher un monde…'), oninput: e => draw(e.target.value.trim()) }), x.make && [importButton(), h('button.btn.btn-ghost', { type: 'button', onclick: () => go('models') }, ic('compass'), tr('Cartes prêtes')), h('button.btn.btn-primary', { type: 'button', onclick: () => newWorld(x) }, ic('plus'), tr('Nouveau monde'))])), hint, root); draw('')
    // A map of a universe that is in the library, and not here yet.
    if (x.make) try { const list = (await catalogue()).filter(e => !e.world && (e.mine > 0 || e.comics.length > 0)); if (!off && list.length) hint.replaceWith(h('section.at-part', h('h2.sect-title', tr('Vous avez ces livres, voici leurs cartes'), h('small', num(list.length))), h('div.at-worlds', list.slice(0, 8).map(modelCard)))) } catch { /* the rest is there */ }
  }
  void load(); watchers.add(load); return () => { off = true; watchers.delete(load); clean() }
}

async function galaxyPage(el) {
  const box = h('div.at-box.at-tall'); el.replaceChildren(h('header.at-head', h('div.at-title', button('.btn.btn-ghost.btn-icon', tr('Atlas'), 'chevron-left', () => go()), h('h1.page-title', tr('Ma galaxie')))), box)
  box.append(h('p.at-wait', h('i'), tr('Les étoiles se lèvent…')))
  let libs; try { libs = await galaxyData() } catch (e) { oops(e); return }
  if (!box.isConnected) return; box.replaceChildren(); if (!libs.length) { box.append(h('p.at-wait', tr('Aucun livre encore'))); return }
  return galaxyView(box, libs).end
}

const bookStrip = x => h('div.at-books', x.steps.slice(0, 24).map((st, i) => { const b = st.books[0]; if (!b) return h('span.at-lacks', { title: tr('{name}, qui n\'est pas dans la bibliothèque', { name: called(st) }) }, String(i + 1)); const p = Math.max(...st.books.map(v => (v.finished ? 1 : v.percent))); return h('button', { type: 'button', title: called(st), 'data-read': p >= 1, onclick: () => A.navigate(`/item/${b.id}`) }, st.cover ? h('img', { src: `img/${st.cover}/200`, alt: called(st) }) : h('span', String(i + 1)), p > 0 && p < 1 && h('i', { style: { width: `${p * 100}%` } })) }))

async function worldPage(el, id, sheetId, mode) {
  let x; try { await all(); x = await A.api.get(`${API}/${id}`) } catch { el.replaceChildren(h('p.at-dim', tr('Ce monde n\'est pas là.')), h('button.btn.btn-ghost', { type: 'button', onclick: () => go() }, tr('Atlas'))); return }
  const w = x.world, story = storyOf(x), sheet = w.sheets.find(v => v.id === sheetId) ?? w.sheets[0], root = h('div.at-sheet.at-large')
  if (mode === 'edit' && x.edits && sheet) { el.replaceChildren(root); return editSheet(root, x, sheet, story, () => go(id, sheet.id)) }
  const tabs = h('div.segments.at-tabs', w.sheets.map(v => h('button', { type: 'button', 'aria-pressed': String(v === sheet), onclick: () => go(id, v.id) }, ic(TYPES[v.type][1]), sheetName(v))))
  el.replaceChildren(h('header.at-head', h('div.at-title', button('.btn.btn-ghost.btn-icon', tr('Atlas'), 'chevron-left', () => go()), h('div', h('h1.page-title', called(w)), w.personal ? h('small.at-dim', ic('lock'), tr('à vous seul')) : x.kept && x.edits && h('small.at-dim', { title: tr('Le fichier .atlas de ce monde est à côté des livres : il les suit s\'ils changent de serveur.') }, ic('folder'), tr('dans le dossier Maps de {name}', { name: x.kept })))), h('div.at-do', sheet && h('button.btn.btn-ghost.btn-icon', { type: 'button', title: tr('En plein écran'), 'aria-label': tr('En plein écran'), onclick: () => openWorld(w.id, sheet.id) }, ic('expand')), x.edits && [button('.btn.btn-ghost.btn-icon', tr('Une feuille de plus'), 'plus', () => newSheet(x)), button('.btn.btn-ghost.btn-icon', tr('Ce monde'), 'settings', () => aboutWorld(x)), menuOf(called(w), () => [{ icon: 'download', label: tr('Exporter'), run: () => { location.href = new URL(`${API}/${id}/export`, document.baseURI).href } }, '-', sheet && w.sheets.length > 1 && { icon: 'layers', label: tr('Enlever cette feuille…'), note: sheetName(sheet), danger: true, run: async () => { if (await removeSheet(x, sheet)) go(id) } }, { icon: 'trash', label: tr('Enlever la carte…'), danger: true, run: async () => { if (await removeWorld(id)) go() } }]), sheet && h('button.btn.btn-primary', { type: 'button', onclick: () => A.navigate(`/p/atlas/worlds/${id}/${sheet.id}/edit`) }, ic('pencil'), tr('Modifier la feuille'))])),
    ...(stated(w) ? [h('p.at-text', stated(w))] : []), ...(x.steps.some(st => st.books.length) ? [bookStrip(x)] : []), ...(w.sheets.length > 1 ? [tabs] : []), root)
  if (!sheet) { root.append(h('div.surface.at-none', h('p', tr('Ce monde n\'a pas encore de feuille.')), x.edits && h('button.btn.btn-primary', { type: 'button', onclick: () => newSheet(x) }, ic('plus'), tr('Une première feuille')))); return }
  const shown = showSheet(root, x, sheet, story); root.dataset.type = sheet.type; portrait(x, sheet, shown)
  if (sheet.type === 'cast' && !sheet.people.length || sheet.type !== 'cast' && !sheet.places.length && !sheet.lines.length && sheet.back !== 'real' && !sheet.shapes?.length) root.append(h('p.at-dim.at-empty', x.edits ? tr('Rien n\'est encore posé ici : « Modifier la feuille » pour commencer.') : tr('Rien n\'est encore posé ici.')))
  return shown.end
}

// ------------------------------------------------------------------ to make one, to say what it is about

function newWorld(x, first) {
  let name = first?.name ?? '', personal = !x.share, category = first?.category ?? ''
  const w = A.ui.dialog({ title: tr('Nouveau monde'), render: el => { const input = textIn(name, v => { name = v }, { maxlength: 160, placeholder: tr('Le nom de cet univers') }); el.append(field(tr('Nom'), input), field(tr('Catégorie'), shelfPick(category, v => { category = v })), x.share ? shareCheck(personal, v => { personal = v }) : ''); setTimeout(() => input.focus(), 50) },
    foot: el => el.append(h('button.btn.btn-primary', { type: 'button', onclick: async () => { if (!name.trim()) return; try { const s0 = first?.sheet ? sheetFrom(await first.sheet()) : null, made = await A.api.post(API, { name, personal, category, links: first?.links ?? [], sheets: s0 ? [s0] : [] }); w.close(); askedAt = 0; await all(true); s0 ? A.navigate(`/p/atlas/worlds/${made.id}/${made.sheets[0].id}/edit`) : go(made.id) } catch (e) { if (e) oops(e) } } }, tr('Créer'))) })
}
const shelfPick = (v, set) => h('select.input', { onchange: e => set(e.target.value) }, Object.entries(SHELVES).map(([k, [n]]) => h('option', { value: k === 'other' ? '' : k, selected: (v || 'other') === k }, tr(n))))
const shareCheck = (personal, set) => h('label.at-check', h('input', { type: 'checkbox', checked: !personal, onchange: e => set(!e.target.checked) }), h('span', tr('Pour tout le monde'), h('small', tr('Pour ceux qui peuvent ouvrir un de ses livres.'))))

function newSheet(x) {
  const add = async s0 => { try { const made = sheetFrom(await s0); x.world.sheets.push(made); const r = await A.api.put(`${API}/${x.world.id}`, { sheets: x.world.sheets, rev: x.world.rev }); x.world.rev = r.rev; askedAt = 0; w.close(); A.navigate(`/p/atlas/worlds/${x.world.id}/${made.id}/edit`) } catch (e) { if (!e) return; x.world.sheets.pop(); oops(e) } }
  const w = A.ui.dialog({ title: tr('Une feuille de plus'), wide: true, render: el => el.append(h('div.at-choices', pictureButton(x, name => void add({ type: 'map', back: 'picture', picture: name }), true), beginnings().map(([n, t0, icon, make]) => h('button.at-choice', { type: 'button', onclick: () => void add(make()) }, h('span.at-medal', ic(icon)), h('span', h('b', tr(n)), h('small', tr(t0))))))) })
}

/** The name, the words, the books and their order. */
function aboutWorld(x) {
  const w0 = x.world, name0 = called(w0), text0 = stated(w0); let name = name0, text = text0, { personal } = w0, category = w0.category ?? '', links = [...w0.links]
  const w = A.ui.dialog({ title: tr('Ce monde'), wide: true, render: el => {
    const list = h('ul.at-links'), found = h('div.at-found'), names = new Map()
    const label = l => names.get(`${l.type}${l.id}`) ?? '…', draw = () => list.replaceChildren(...links.map((l, i) => h('li', h('b', label(l)), h('small', l.type === 'series' ? tr('toute la série') : tr('ce livre')), button('', tr('Monter'), 'chevron-left', () => { if (!i) return; [links[i - 1], links[i]] = [links[i], links[i - 1]]; draw() }), button('', tr('Enlever'), 'x', () => { links.splice(i, 1); draw() }))))
    links.forEach(async l => { try { const d = await A.api.get(`api/${l.type === 'series' ? 'series' : 'items'}/${l.id}`); names.set(`${l.type}${l.id}`, l.type === 'series' ? d.name : [d.seriesName, d.card.title].filter((v, i, a) => v && a.indexOf(v) === i).join(', ')) } catch { names.set(`${l.type}${l.id}`, tr('Un livre qui n\'est plus là')) } draw() })
    let timer = 0; const search = h('input.input', { type: 'search', placeholder: tr('Ajouter un livre ou une série…'), 'aria-label': tr('Ajouter un livre ou une série…'), oninput: () => { clearTimeout(timer); timer = setTimeout(async () => { const q = search.value.trim(); if (q.length < 2) { found.replaceChildren(); return } let r; try { r = await A.api.get(`api/search?q=${encodeURIComponent(q)}&limit=6`) } catch { return }
      const add = (l, n) => { if (!links.some(v => v.type === l.type && v.id === l.id)) links.push(l); names.set(`${l.type}${l.id}`, n); search.value = ''; found.replaceChildren(); draw() }
      found.replaceChildren(...r.series.map(v => v.card.itemId ? h('button', { type: 'button', onclick: () => add({ type: 'item', id: v.card.itemId }, v.card.name) }, v.card.name, h('small', v.libraryName)) : h('button', { type: 'button', onclick: () => add({ type: 'series', id: v.card.id }, v.card.name) }, v.card.name, h('small', tr('toute la série'), ', ', v.libraryName))), ...r.items.slice(0, 5).map(v => { const n = [v.seriesName, v.card.title].filter((a, i, b) => a && b.indexOf(a) === i).join(', '); return h('button', { type: 'button', onclick: () => add({ type: 'item', id: v.card.id }, n) }, n, h('small', tr('ce livre'))) })) }, 250) } })
    draw(); el.append(field(tr('Nom'), textIn(name, v => { name = v }, { maxlength: 160 })), field(tr('Quelques mots'), textIn(text, v => { text = v }, { rows: 3, maxlength: 6000 })), field(tr('Catégorie'), shelfPick(category, v => { category = v })), h('div.label', tr('Ses livres, dans l\'ordre de l\'histoire')), h('p.at-dim', tr('Le livre audio et le livre d\'un même titre comptent pour une seule étape.')), list, search, found, ...(known?.share ? [shareCheck(personal, v => { personal = v })] : []))
  }, foot: el => el.append(button('.btn.btn-ghost.at-drop', tr('Enlever la carte…'), 'trash', async () => { if (await removeWorld(w0.id)) { w.close(); go() } }, tr('Enlever…')), h('a.btn.btn-ghost', { href: `${API}/${w0.id}/export`, download: '' }, ic('download'), tr('Exporter')), h('span.at-grow'),
    h('button.btn.btn-primary', { type: 'button', onclick: async () => { try { await A.api.put(`${API}/${w0.id}`, { ...(name !== name0 && { name }), ...(text !== text0 && { text }), personal, category, links, rev: w0.rev }); w.close(); await all(true); A.reload() ; go(); go(w0.id) } catch (e) { oops(e) } } }, tr('Enregistrer'))) })
}
/** Any map that somebody has: ours, that of a map maker, a table of stars, or a picture. */
async function takeFile(f, more) {
  const r = await fetch(new URL(`${API}/import?${new URLSearchParams({ name: f.name, shared: String(!!known?.share), ...more })}`, document.baseURI), { method: 'POST', headers: { 'Content-Type': 'application/octet-stream' }, body: f }), j = await r.json().catch(() => ({})); if (!r.ok) throw new Error(j.error); await all(true); return j
}
function importButton() {
  const input = h('input', { type: 'file', accept: '.atlas,.json,.geojson,.csv,.txt,image/jpeg,image/png,image/webp,image/gif', hidden: true, onchange: async () => { const f = input.files[0]; if (!f) return; try { const j = await takeFile(f); A.toast(j.books ? tr('La carte est arrivée, avec les livres qu\'elle raconte.') : tr('Le monde est arrivé. Dites quels sont ses livres.'), 'ok'); go(j.id) } catch (e) { oops(e) } input.value = '' } })
  return h('span', h('button.btn.btn-ghost', { type: 'button', title: tr('Un fichier .atlas, une image, un GeoJSON ou une table d\'étoiles'), onclick: () => input.click() }, ic('upload'), tr('Importer')), input)
}
