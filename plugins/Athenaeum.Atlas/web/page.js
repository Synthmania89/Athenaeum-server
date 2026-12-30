// ------------------------------------------------------------------ pages

const TYPES = { map: ['Carte', 'map'], stars: ['Carte d\'étoiles', 'orbit'], cast: ['Personnages', 'users'] }
const sheetName = s0 => s0.name || tr(TYPES[s0.type][0])
const go = (id, sheet) => A.navigate(`/p/atlas/worlds${id ? `/${id}${sheet ? `/${sheet}` : ''}` : ''}`)

/** One sheet, drawn as it is, with its line of the story when something on it depends on it. */
function showSheet(root, x, sheet, story) {
  const box = h('div.at-box'), timed = [sheet.places, sheet.lines, sheet.people, sheet.ties].flat().some(v => v.when || v.until || v.facts?.some(f => f.when)); let view = null
  const line = timed && story.steps.length ? storyLine(story, () => view?.draw()) : null
  root.replaceChildren(box, ...(line ? [line.el] : []))
  view = (sheet.type === 'map' ? mapView : sheet.type === 'stars' ? starsView : castView)(box, x, sheet, story, line, null)
  return { view, line, end: () => view.end() }
}

/** A small likeness of a sheet for its card. */
function glimpse(w) {
  const s0 = w.sheets.find(v => v.type === 'map') ?? w.sheets[0]
  if (s0?.type === 'map' && s0.picture) return h('img.at-thumb', { src: pictureUrl(w.id, s0.picture), alt: '', loading: 'lazy' })
  if (s0?.type === 'map') { const g = ground({ back: s0.back, seed: s0.seed, ratio: s0.ratio }); g.setAttribute('class', 'at-thumb'); g.setAttribute('preserveAspectRatio', 'xMidYMid slice'); return g }
  const r = dice(w.id), dots = Array.from({ length: 26 }, () => [r() * 300, r() * 180, r()]); return s('svg', { viewBox: '0 0 300 180', class: 'at-thumb at-night', preserveAspectRatio: 'xMidYMid slice', 'aria-hidden': 'true' }, s('rect', { width: 300, height: 180, fill: '#0b1024' }), ...dots.slice(0, 9).map(([a, b], i) => i && s('line', { x1: dots[i - 1][0], y1: dots[i - 1][1], x2: a, y2: b, stroke: '#8ea5e0', 'stroke-width': .7, opacity: .5 })).filter(Boolean), ...dots.map(([a, b, m], i) => s('circle', { cx: a, cy: b, r: i < 9 ? 2 + m * 2.5 : .5 + m, fill: i < 9 ? '#ffe3a3' : '#cdd8ff' })))
}

function worldsPage(el, at) {
  const [id, sheetId, mode] = (at?.rest ?? '').split('/'); let end = () => {}, off = false
  const clean = () => { end(); end = () => {} }
  if (id === 'galaxy') { void galaxyPage(el).then(e => { if (off) e?.(); else end = e ?? end }); return () => { off = true; clean() } }
  if (id) { void worldPage(el, id, sheetId, mode).then(e => { if (off) e?.(); else end = e ?? end }); return () => { off = true; clean() } }
  void (async () => {
    let x; try { x = await all(true) } catch (e) { el.replaceChildren(h('p.at-dim', tr('Le serveur ne répond pas.'))); return }
    if (off) return
    el.replaceChildren(h('header.at-head', h('div', h('h1.page-title', tr('Atlas')), h('p.at-dim', tr('Les mondes de vos livres : leurs cartes, leurs étoiles, leurs personnages.'))), x.make && h('div.at-do', importButton(), h('button.btn.btn-primary', { type: 'button', onclick: () => newWorld(x) }, ic('plus'), tr('Nouveau monde')))),
      h('div.at-worlds', x.galaxy && h('button.at-world-card.at-galaxy', { type: 'button', onclick: () => go('galaxy') }, h('span.at-thumb.at-swirl', { 'aria-hidden': 'true' }), h('span.at-card-words', h('b', tr('Ma galaxie')), h('small', tr('Toute la bibliothèque en ciel : une étoile par livre, qui brille quand il est lu.')))),
        x.worlds.map(w => h('button.at-world-card', { type: 'button', onclick: () => go(w.id) }, glimpse(w), h('span.at-card-words', h('b', w.name), h('small', [w.books ? many(w.books, '{n} livre', '{n} livres') : tr('Aucun livre encore'), w.personal ? tr('à vous seul') : null].filter(Boolean).join(', ')), h('span.at-kinds', w.sheets.map(v => h('i', { title: sheetName(v) }, ic(TYPES[v.type][1])))))))),
      ...(x.worlds.length ? [] : [h('p.at-dim.at-empty', x.make ? tr('Prenez une carte que vous avez, ou laissez l\'Atlas en dessiner une. Posez-y les lieux au fil de la lecture : ils s\'ouvriront à côté du livre.') : tr('Les mondes que les administrateurs feront paraîtront ici.'))]))
  })()
  return () => { off = true; clean() }
}

async function galaxyPage(el) {
  const box = h('div.at-box.at-tall'); el.replaceChildren(h('header.at-head', h('div.at-title', button('.btn.btn-ghost.btn-icon', tr('Atlas'), 'chevron-left', () => go()), h('h1.page-title', tr('Ma galaxie')))), box)
  box.append(h('p.at-wait', tr('Les étoiles se lèvent…')))
  let libs; try { libs = await galaxyData() } catch (e) { oops(e); return }
  if (!box.isConnected) return; box.replaceChildren(); if (!libs.length) { box.append(h('p.at-wait', tr('Aucun livre encore'))); return }
  return galaxyView(box, libs).end
}

async function worldPage(el, id, sheetId, mode) {
  let x; try { x = await A.api.get(`${API}/${id}`) } catch { el.replaceChildren(h('p.at-dim', tr('Ce monde n\'est pas là.')), h('button.btn.btn-ghost', { type: 'button', onclick: () => go() }, tr('Atlas'))); return }
  const w = x.world, story = storyOf(x), sheet = w.sheets.find(v => v.id === sheetId) ?? w.sheets[0], root = h('div.at-sheet')
  const books = h('div.at-books', x.steps.slice(0, 14).map((st, i) => { const b = st.books[0], p = Math.max(...st.books.map(v => (v.finished ? 1 : v.percent))); return h('button', { type: 'button', title: st.title, 'data-read': p >= 1, onclick: () => A.navigate(`/item/${b.id}`) }, st.cover ? h('img', { src: `img/${st.cover}/200`, alt: st.title }) : h('span', String(i + 1)), p > 0 && p < 1 && h('i', { style: { width: `${p * 100}%` } })) }))
  if (mode === 'edit' && x.edits && sheet) { el.replaceChildren(root); return editSheet(root, x, sheet, story, () => go(id, sheet.id)) }
  const tabs = h('div.segments.at-tabs', w.sheets.map(v => h('button', { type: 'button', 'aria-pressed': String(v === sheet), onclick: () => go(id, v.id) }, ic(TYPES[v.type][1]), sheetName(v))), x.edits && h('button', { type: 'button', title: tr('Une feuille de plus'), 'aria-label': tr('Une feuille de plus'), onclick: () => newSheet(x) }, ic('plus')))
  el.replaceChildren(h('header.at-head', h('div.at-title', button('.btn.btn-ghost.btn-icon', tr('Atlas'), 'chevron-left', () => go()), h('div', h('h1.page-title', w.name), w.personal && h('small.at-dim', ic('lock'), tr('à vous seul')))), x.edits && h('div.at-do', button('.btn.btn-ghost.btn-icon', tr('Ce monde'), 'settings', () => aboutWorld(x)), sheet && h('button.btn.btn-primary', { type: 'button', onclick: () => A.navigate(`/p/atlas/worlds/${id}/${sheet.id}/edit`) }, ic('pencil'), tr('Modifier la feuille')))),
    ...(w.text ? [h('p.at-text', w.text)] : []), books, ...(w.sheets.length > 1 || x.edits ? [tabs] : []), root)
  if (!sheet) { root.append(h('div.surface.at-none', h('p', tr('Ce monde n\'a pas encore de feuille.')), x.edits && h('button.btn.btn-primary', { type: 'button', onclick: () => newSheet(x) }, ic('plus'), tr('Une première feuille')))); return }
  const shown = showSheet(root, x, sheet, story); root.dataset.type = sheet.type
  if (sheet.type === 'cast' && !sheet.people.length || sheet.type !== 'cast' && !sheet.places.length && !sheet.lines.length && sheet.back !== 'real') root.append(h('p.at-dim.at-empty', x.edits ? tr('Rien n\'est encore posé ici : « Modifier la feuille » pour commencer.') : tr('Rien n\'est encore posé ici.')))
  return shown.end
}

// ------------------------------------------------------------------ to make one, to say what it is about

function newWorld(x, first) {
  let name = first?.name ?? '', personal = !x.share
  const w = A.ui.dialog({ title: tr('Nouveau monde'), render: el => { const input = textIn(name, v => { name = v }, { maxlength: 160, placeholder: tr('Le nom de cet univers') }); el.append(field(tr('Nom'), input), x.share ? shareCheck(personal, v => { personal = v }) : ''); setTimeout(() => input.focus(), 50) },
    foot: el => el.append(h('button.btn.btn-primary', { type: 'button', onclick: async () => { if (!name.trim()) return; try { const made = await A.api.post(API, { name, personal, links: first?.links ?? [] }); w.close(); askedAt = 0; await all(true); go(made.id) } catch (e) { oops(e) } } }, tr('Créer'))) })
}
const shareCheck = (personal, set) => h('label.at-check', h('input', { type: 'checkbox', checked: !personal, onchange: e => set(!e.target.checked) }), h('span', tr('Pour tout le monde'), h('small', tr('Pour ceux qui peuvent ouvrir un de ses livres.'))))

function newSheet(x) {
  const add = async s0 => { try { x.world.sheets.push({ id: uid(), name: '', places: [], lines: [], people: [], ties: [], ratio: 1.5, seed: 0, back: 'paper', ...s0 }); const r = await A.api.put(`${API}/${x.world.id}`, { sheets: x.world.sheets, rev: x.world.rev }); x.world.rev = r.rev; askedAt = 0; w.close(); A.navigate(`/p/atlas/worlds/${x.world.id}/${x.world.sheets.at(-1).id}/edit`) } catch (e) { x.world.sheets.pop(); oops(e) } }
  const one = (icon, name, text, s0) => h('button.at-choice', { type: 'button', onclick: () => void add(s0) }, h('span.at-medal', ic(icon)), h('span', h('b', tr(name)), h('small', tr(text))))
  const w = A.ui.dialog({ title: tr('Une feuille de plus'), render: el => el.append(h('div.at-choices', h('div', pictureButton(x, name => void add({ type: 'map', back: 'picture', picture: name }))),
    one('dice', 'Une île dessinée au hasard', 'Avec ses montagnes, ses forêts et ses rivières.', { type: 'map', back: 'island', seed: Math.floor(Math.random() * 1e6) + 1 }), one('globe', 'La Terre', 'Pour les voyages qui se passent chez nous.', { type: 'map', back: 'earth', ratio: +(EARTH.w / EARTH.h).toFixed(4) }), one('map', 'Une feuille blanche', 'Du papier, et vos lieux.', { type: 'map', back: 'paper' }),
    one('orbit', 'Les étoiles voisines', 'Celles du ciel réel, en trois dimensions, et les vôtres parmi elles.', { type: 'stars', back: 'real' }), one('star', 'Un ciel inventé', 'Des systèmes à vous, et les routes entre eux.', { type: 'stars', back: 'empty' }), one('users', 'Les personnages', 'Qui est qui, qui est lié à qui, et seulement jusqu\'à votre page.', { type: 'cast' }))) })
}

/** The name, the words, the books and their order. */
function aboutWorld(x) {
  const w0 = x.world; let { name, text, personal } = w0, links = [...w0.links]
  const w = A.ui.dialog({ title: tr('Ce monde'), wide: true, render: el => {
    const list = h('ul.at-links'), found = h('div.at-found'), names = new Map()
    const label = l => names.get(`${l.type}${l.id}`) ?? '…', draw = () => list.replaceChildren(...links.map((l, i) => h('li', h('b', label(l)), h('small', l.type === 'series' ? tr('toute la série') : tr('ce livre')), button('', tr('Monter'), 'chevron-left', () => { if (!i) return; [links[i - 1], links[i]] = [links[i], links[i - 1]]; draw() }), button('', tr('Enlever'), 'x', () => { links.splice(i, 1); draw() }))))
    links.forEach(async l => { try { const d = await A.api.get(`api/${l.type === 'series' ? 'series' : 'items'}/${l.id}`); names.set(`${l.type}${l.id}`, l.type === 'series' ? d.name : [d.seriesName, d.card.title].filter((v, i, a) => v && a.indexOf(v) === i).join(', ')) } catch { names.set(`${l.type}${l.id}`, tr('Un livre qui n\'est plus là')) } draw() })
    let timer = 0; const search = h('input.input', { type: 'search', placeholder: tr('Ajouter un livre ou une série…'), 'aria-label': tr('Ajouter un livre ou une série…'), oninput: () => { clearTimeout(timer); timer = setTimeout(async () => { const q = search.value.trim(); if (q.length < 2) { found.replaceChildren(); return } let r; try { r = await A.api.get(`api/search?q=${encodeURIComponent(q)}&limit=6`) } catch { return }
      const add = (l, n) => { if (!links.some(v => v.type === l.type && v.id === l.id)) links.push(l); names.set(`${l.type}${l.id}`, n); search.value = ''; found.replaceChildren(); draw() }
      found.replaceChildren(...r.series.map(v => v.card.itemId ? h('button', { type: 'button', onclick: () => add({ type: 'item', id: v.card.itemId }, v.card.name) }, v.card.name, h('small', v.libraryName)) : h('button', { type: 'button', onclick: () => add({ type: 'series', id: v.card.id }, v.card.name) }, v.card.name, h('small', tr('toute la série'), ', ', v.libraryName))), ...r.items.slice(0, 5).map(v => { const n = [v.seriesName, v.card.title].filter((a, i, b) => a && b.indexOf(a) === i).join(', '); return h('button', { type: 'button', onclick: () => add({ type: 'item', id: v.card.id }, n) }, n, h('small', tr('ce livre'))) })) }, 250) } })
    draw(); el.append(field(tr('Nom'), textIn(name, v => { name = v }, { maxlength: 160 })), field(tr('Quelques mots'), textIn(text, v => { text = v }, { rows: 3, maxlength: 6000 })), h('div.label', tr('Ses livres, dans l\'ordre de l\'histoire')), h('p.at-dim', tr('Le livre audio et le livre d\'un même titre comptent pour une seule étape.')), list, search, found, ...(known?.share ? [shareCheck(personal, v => { personal = v })] : []))
  }, foot: el => el.append(button('.btn.btn-ghost.at-drop', tr('Supprimer ce monde'), 'trash', async () => { if (!await A.ui.confirm({ title: tr('Supprimer « {name} » ?', { name: w0.name }), text: tr('Ses feuilles et ses images partent avec lui.'), yes: tr('Supprimer'), danger: true })) return; try { await A.api.del(`${API}/${w0.id}`); w.close(); await all(true); go() } catch (e) { oops(e) } }, tr('Supprimer')), h('a.btn.btn-ghost', { href: `${API}/${w0.id}/export`, download: '' }, ic('download'), tr('Exporter')), h('span.at-grow'),
    h('button.btn.btn-primary', { type: 'button', onclick: async () => { try { await A.api.put(`${API}/${w0.id}`, { name, text: text ?? '', personal, links, rev: w0.rev }); w.close(); await all(true); A.reload() ; go(); go(w0.id) } catch (e) { oops(e) } } }, tr('Enregistrer'))) })
}
function importButton() {
  const input = h('input', { type: 'file', accept: '.json,application/json', hidden: true, onchange: async () => { const f = input.files[0]; if (!f) return; try { const r = await fetch(new URL(`${API}/import`, document.baseURI), { method: 'POST', headers: { 'Content-Type': 'application/json' }, body: f }), j = await r.json().catch(() => ({})); if (!r.ok) throw new Error(j.error); await all(true); A.toast(tr('Le monde est arrivé. Dites quels sont ses livres.'), 'ok'); go(j.id) } catch (e) { oops(e) } input.value = '' } })
  return h('span', h('button.btn.btn-ghost', { type: 'button', onclick: () => input.click() }, ic('upload'), tr('Importer')), input)
}
