// ------------------------------------------------------------------ where it stands in the interface

/** Beside a book that is open or listened to: its worlds, and a line that follows the reading. */
function besideBook(el, at) {
  const worlds = worldsOf(at.itemId, at.seriesId); let shown = null, story = null, timer = 0, off = false
  const root = h('div.at-beside'), tabs = h('div.at-beside-tabs'), stage = h('div.at-beside-stage'); root.append(tabs, stage); el.append(root)
  const all0 = worlds.flatMap(w => w.sheets.map(v => ({ w, v }))), last = pref('beside', {})[worlds[0]?.id], from = all0.find(o => o.v.id === last) ?? all0[0]
  const show = async o => {
    tabs.replaceChildren(...(all0.length > 1 ? all0.map(p => h('button', { type: 'button', 'aria-pressed': String(p === o), title: worlds.length > 1 ? `${p.w.name}, ${sheetName(p.v)}` : sheetName(p.v), onclick: () => void show(p) }, ic(TYPES[p.v.type][1]), sheetName(p.v))) : []))
    let x; try { x = await A.api.get(`${API}/${o.w.id}`) } catch (e) { oops(e); return }
    if (off) return; shown?.end(); story = storyOf(x); A.prefs.set('beside', JSON.stringify({ ...pref('beside', {}), [worlds[0].id]: o.v.id })); follow(); shown = showSheet(stage, x, x.world.sheets.find(v => v.id === o.v.id) ?? x.world.sheets[0], story)
  }
  // The place in the book as it goes: the readers say it, the player is asked.
  const follow = () => { if (!story) return; const p = at.where === 'reader' ? A.reader.state()?.percent : (() => { const v = A.player.state(); return v?.itemId === at.itemId && v.duration ? v.position / v.duration : null })(); if (p != null) { story.move(at.itemId, p); shown?.line?.follow() } }
  const un = A.on('reader', () => { clearTimeout(timer); timer = setTimeout(follow, 400) }), every = at.where === 'player' ? setInterval(follow, 4000) : 0
  if (from) void show(from)
  return () => { off = true; un(); clearInterval(every); clearTimeout(timer); shown?.end() }
}

function register() {
  A.pages.register('worlds', { title: tr('Atlas'), icon: ICONS.globe, render: worldsPage })
  A.beside?.register('worlds', at => (worldsOf(at.itemId, at.seriesId).length ? { label: worldsOf(at.itemId, at.seriesId).length === 1 ? worldsOf(at.itemId, at.seriesId)[0].name : tr('Atlas'), icon: ICONS.map, render: besideBook } : null))
  // On the page of a book or of a series: to its worlds; and for whoever may, to make one.
  A.details.registerActions('worlds', d => { const item = d.type === 'item' ? d.card?.id ?? d.id : d.items?.[0]?.id, list = worldsOf(item, d.type === 'item' ? d.card?.seriesId : d.id); return list.slice(0, 2).map(w => ({ label: w.name, icon: ICONS.map, title: tr('Ouvrir dans l\'Atlas'), run: () => go(w.id) })) })
  A.details.registerMenu('make', d => (known?.make ? [{ label: tr('En faire un monde de l\'Atlas'), icon: ICONS.globe, run: () => newWorld(known, { name: d.name ?? d.seriesName ?? '', links: [d.type === 'item' ? { type: 'item', id: d.card.id } : d.items?.length === 1 ? { type: 'item', id: d.items[0].id } : { type: 'series', id: d.id }] }) }] : []))
  A.commands?.register('galaxy', { label: tr('Ma galaxie'), title: 'étoiles constellations ciel stars galaxy', icon: ICONS.sparkles, run: () => go('galaxy') })
}
register()
window.addEventListener('ath:lang', register)
void all().then(register).catch(() => {})
