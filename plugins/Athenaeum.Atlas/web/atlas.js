// ------------------------------------------------------------------ where it stands in the interface

/** Beside a book that is open or listened to: its worlds, and a line that follows the reading. */
function besideBook(el, at) {
  const worlds = worldsOf(at.itemId, at.seriesId); let shown = null, story = null, timer = 0, off = false
  const root = h('div.at-beside'), tabs = h('div.at-beside-tabs'), stage = h('div.at-beside-stage'); root.append(tabs, stage); el.append(root)
  const all0 = worlds.flatMap(w => w.sheets.map(v => ({ w, v }))), last = pref('beside', {})[worlds[0]?.id], from = all0.find(o => o.v.id === last) ?? all0[0]
  const show = async o => {
    tabs.replaceChildren(...(all0.length > 1 ? all0.map(p => h('button', { type: 'button', 'aria-pressed': String(p === o), title: worlds.length > 1 ? `${called(p.w)}, ${sheetName(p.v)}` : sheetName(p.v), onclick: () => void show(p) }, ic(TYPES[p.v.type][1]), sheetName(p.v))) : []))
    let x; try { x = await A.api.get(`${API}/${o.w.id}`) } catch (e) { oops(e); return }
    if (off) return; shown?.end(); story = storyOf(x); A.prefs.set('beside', JSON.stringify({ ...pref('beside', {}), [worlds[0].id]: o.v.id })); follow(); shown = showSheet(stage, x, x.world.sheets.find(v => v.id === o.v.id) ?? x.world.sheets[0], story); void story.count2(follow)
  }
  // The place in the book as it goes: the readers say it, the player is asked.
  const follow = () => { if (!story) return; const p = at.where === 'reader' ? A.reader.state()?.percent : (() => { const v = A.player.state(); return v?.itemId === at.itemId && v.duration ? v.position / v.duration : null })(); if (p != null) { story.move(at.itemId, p); shown?.line?.follow() } }
  const un = A.on('reader', () => { clearTimeout(timer); timer = setTimeout(follow, 400) }), every = at.where === 'player' ? setInterval(follow, 4000) : 0
  if (from) void show(from)
  return () => { off = true; un(); clearInterval(every); clearTimeout(timer); shown?.end() }
}

function register() {
  A.pages.register('worlds', { title: tr('Atlas'), icon: ICONS.globe, render: worldsPage })
  A.beside?.register('worlds', at => (worldsOf(at.itemId, at.seriesId).length ? { label: worldsOf(at.itemId, at.seriesId).length === 1 ? called(worldsOf(at.itemId, at.seriesId)[0]) : tr('Atlas'), icon: ICONS.map, render: besideBook } : null))
  // On the page of a series or of a book: its world itself, and the pictures about it.
  A.details.registerSection('world', band, { place: 'page' })
  const target = d => (d.type === 'item' ? { type: 'item', id: d.card.id } : d.items?.length === 1 ? { type: 'item', id: d.items[0].id } : { type: 'series', id: d.id }), whole = d => (d.type === 'item' ? { item: d.card.id } : { series: d.id })
  A.details.registerMenu('make', d => {
    if (d.kind === 'podcast') return []; const item = d.type === 'item' ? d.card?.id : d.items?.length === 1 ? d.items[0].id : null, list = worldsOf(item, d.type === 'item' ? d.card?.seriesId : d.id)
    return [...list.slice(0, 2).map(w => ({ label: tr('Ouvrir la carte : {name}', { name: called(w) }), icon: ICONS.map, run: () => void openWorld(w.id) })),
      ...(known?.make ? [{ label: tr('Une carte pour cet univers…'), icon: ICONS.globe, run: () => mapFor(d, target(d)) }] : []), ...(known?.share ? [{ label: tr('Ajouter des images'), icon: ICONS.images, run: () => sendArts(whole(d), [], () => A.reload()) }] : [])]
  })
  A.commands?.register('galaxy', { label: tr('Ma galaxie'), title: 'étoiles constellations ciel stars galaxy', icon: ICONS.sparkles, run: () => go('galaxy') })
  A.commands?.register('maps', { label: tr('Cartes prêtes'), title: 'atlas carte map models fantasy science-fiction', icon: ICONS.compass, run: () => go('models') })
}
/** A map for these books: a file that somebody has, one that is ready, or a new one. */
function mapFor(d, link) {
  const name = d.name ?? d.seriesName ?? '', input = h('input', { type: 'file', accept: '.atlas,.json,.geojson,.csv,.txt,image/jpeg,image/png,image/webp,image/gif', hidden: true, onchange: async () => { const f = input.files[0]; if (!f) return; try { const j = await takeFile(f, link.type === 'series' ? { series: d.id } : {}); w.close(); await all(true); A.reload(); void openWorld(j.id) } catch (e) { oops(e) } input.value = '' } })
  const one = (icon, n, t, run) => h('button.at-choice', { type: 'button', onclick: run }, h('span.at-medal', ic(icon)), h('span', h('b', n), h('small', t)))
  const w = A.ui.dialog({ title: tr('Une carte pour « {name} »', { name }), render: el => el.append(h('div.at-choices', input, one('upload', tr('Un fichier que j\'ai'), tr('Un fichier .atlas, une image, un GeoJSON ou une table d\'étoiles'), () => input.click()), one('compass', tr('Une carte prête'), tr('Des mondes à ajouter en un geste, et de quoi commencer le vôtre.'), () => { w.close(); go('models') }), one('wand', tr('En dessiner une'), tr('Un continent, un archipel, un coin de la Terre, un ciel, un donjon…'), () => { w.close(); startOne(name, link) })), h('p.at-dim', tr('Une carte pour tous se range dans le dossier « Maps » de la série. Un fichier que vous y mettez vous-même apparaît ici tout seul.'))) })
}
function startOne(name, link) {
  const w = A.ui.dialog({ title: tr('Commencer le vôtre'), wide: true, render: el => el.append(h('div.at-choices', beginnings().map(([n, t, icon, make]) => h('button.at-choice', { type: 'button', onclick: () => { w.close(); newWorld(known, { name, links: [link], sheet: make }) } }, h('span.at-medal', ic(icon)), h('span', h('b', tr(n)), h('small', tr(t))))))) })
}
register()
window.addEventListener('ath:lang', () => { models = null; register() })
void all().then(register).catch(() => {})
