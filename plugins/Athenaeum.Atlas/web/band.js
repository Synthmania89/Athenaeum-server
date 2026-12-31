// ------------------------------------------------------------------ the world of a series, on its own page: its map where the reader is, and the pictures about it

/** A world on all of the screen, over the page that one comes from. */
async function openWorld(id, sheetId, given) {
  let x = given; if (!x) try { x = await A.api.get(`${API}/${id}`) } catch (e) { oops(e); return }
  const story = storyOf(x), w = x.world, before = document.activeElement; let shown = null; const stage = h('div.at-full-stage'), tabs = h('div.segments', { role: 'group' })
  const show = v => { shown?.end(); tabs.replaceChildren(...(w.sheets.length > 1 ? w.sheets.map(o => h('button', { type: 'button', 'aria-pressed': String(o === v), title: sheetName(o), onclick: () => show(o) }, ic(TYPES[o.type][1]), h('span', sheetName(o)))) : [])); shown = showSheet(stage, x, v, story); portrait(x, v, shown) }
  const close = () => { shown?.end(); el.remove(); off(); document.removeEventListener('keydown', keys, true); document.documentElement.classList.remove('at-still'); before?.focus?.() }, off = A.on('route', close)
  const keys = e => { if (e.key === 'Escape' && !document.querySelector('.at-light')) { e.preventDefault(); e.stopPropagation(); close() } }; document.addEventListener('keydown', keys, true)
  const shut = button('', tr('Fermer'), 'x', close), el = h('div.at-full', { role: 'dialog', 'aria-modal': 'true', 'aria-label': called(w) }, h('header', h('div', h('b', called(w)), story.steps.length > 0 && story.mine > 0 && h('small', story.say(story.mine))), tabs, h('span.at-grow'), h('button', { type: 'button', title: tr('Ouvrir dans l\'Atlas'), 'aria-label': tr('Ouvrir dans l\'Atlas'), onclick: () => { close(); go(w.id) } }, ic('globe')), shut), stage)
  document.documentElement.classList.add('at-still'); document.body.append(el); show(w.sheets.find(v => v.id === sheetId) ?? w.sheets[0]); shut.focus()
}

/** What the reader has just learned of this world, the last thing first: places, journeys, people. */
function lately(x, story) {
  const out = []; for (const v of x.world.sheets) for (const [kind, list] of [['place', v.places], ['line', v.lines], ['person', v.people]]) for (const p of list ?? []) { const t = story.at(p.when); if (p.when && t > 0 && t <= story.mine + 1e-6 && called(p) && p.kind !== 'road') out.push({ v, p, t, kind }) }
  const had = new Set(); return out.sort((a, b) => b.t - a.t).filter(o => !had.has(called(o.p)) && had.add(called(o.p))).slice(0, 5)
}

function band(el, d) {
  const group = d.type === 'group', item = group ? null : d.type === 'item' ? d.card?.id ?? d.id : d.items?.length === 1 ? d.items[0].id : null, series = d.type === 'item' ? d.card?.seriesId : d.id, at = group ? { of: d.series } : d.type === 'item' ? { item } : { series }; if (d.kind === 'podcast' || (group ? !d.series.length : !series)) return
  let off = false, ends = [], endArts = () => {}, turn = 0, drawn = null; const maps = h('div'), arts = h('div'), quiet = h('div.at-hid'), page = `${d.type}:${group ? d.id ?? d.series.join('-') : item ?? series}`; el.append(maps, arts, quiet)
  // What this person hid on this page says so in one line, and comes back from there.
  const hiddenSay = () => { const now = hiddenHere(), here = [...worldsHere().filter(w => now[`w:${w.id}@${page}`]).map(w => [`w:${w.id}@${page}`, tr('« {name} » est cachée ici.', { name: called(w) })]), ...(now[`arts@${page}`] ? [[`arts@${page}`, tr('Les images sont cachées ici.')]] : [])]; fill(quiet, here.map(([k, text]) => h('p', ic('eye-off'), text, h('button', { type: 'button', onclick: () => { hide(k, false); again() } }, tr('Montrer'))))) }
  const worldsHere = () => (group ? (known?.worlds ?? []).filter(w => w.sheets.length && (w.items.some(i => d.items.includes(i)) || w.series.some(s0 => d.series.includes(s0)))) : worldsOf(item, series))
  // Another map, or one that changed: the maps start again, in the room that they had, so that what is under them does not jump. Else they go on as they are.
  const again = () => { if (off) return; hiddenSay(); if (signs() === drawn) { void drawArts(); return } for (const f of ends) f(); ends = []; maps.style.minHeight = `${maps.offsetHeight}px`; maps.replaceChildren(); draw() }, signs = () => worldsHere().map(w => [w.id, w.rev, hiddenHere()[`w:${w.id}@${page}`] ?? 0].join()).join(';')
  const drawArts = async () => { const mine = ++turn, r = hiddenHere()[`arts@${page}`] ? { arts: [] } : await artsOf(at); if (off || mine !== turn) return; endArts(); endArts = () => {}; if (!r.arts.length) { arts.replaceChildren(); return } const g = gallery(at, r, drawArts, () => { hide(`arts@${page}`, true); void drawArts(); hiddenSay() }); arts.replaceChildren(g.el); endArts = g.end }
  const draw = () => void (async () => {
    try { await all() } catch { return } if (off) return
    drawn = signs(); void drawArts(); hiddenSay(); const here = worldsHere(), worlds = here.filter(w => !hiddenHere()[`w:${w.id}@${page}`]); if (!worlds.length) maps.style.minHeight = ''; if (here.length) { ends.push(...worlds.slice(0, 3).map(w => { const one = h('section.at-band'); maps.append(one); return whenSeen(one, () => { if (!one.dataset.on) { one.dataset.on = true; void window0(one, w) } else one.wake?.(false) }, () => one.wake?.(true)) })); return }
    // Nobody has put a map here, and one is waiting.
    if (!group && known?.make && !pref('nomap', {})[series]) try { const e = (await catalogue()).find(v => !v.world && (v.comics.includes(series) || d.items?.some(i => v.items.includes(i.id)) || v.items.includes(item))); if (off || !e) return; const no = h('div.at-offer', thumbOf(e), h('div', h('b', tr('L\'Atlas a une carte de cet univers')), h('small', e.name)), h('span.at-grow'), h('button.btn.btn-ghost', { type: 'button', onclick: () => { A.prefs.set('nomap', JSON.stringify({ ...pref('nomap', {}), [series]: 1 })); no.remove() } }, tr('Non merci')), h('button.btn.btn-primary', { type: 'button', onclick: () => aboutModel(e, () => void tellAll()) }, ic('map'), tr('Voir'))); maps.append(no) } catch { /* no catalogue */ }
  })()
  /** A window on a world: the map itself, alive, on the place where the reader is. A click enters it. */
  async function window0(one, w) {
    let x; try { x = await A.api.get(`${API}/${w.id}`) } catch { return } if (off || !one.isConnected) return; const story = storyOf(x); let sheet = x.world.sheets.find(v => v.id === pref('band', {})[w.id]) ?? x.world.sheets.find(v => v.type !== 'cast') ?? x.world.sheets[0], shown = null; if (!sheet) return
    const stage = h('div.at-band-stage'), over = h('button.at-veil', { type: 'button', 'data-hold': '', 'aria-label': tr('Explorer {name}', { name: called(w) }), onclick: () => void openWorld(w.id, sheet.id, x) }), news = lately(x, story), place = h('div.at-band-place')
    const tell = () => { const n = lately(x, story); fill(place, h('b', story.steps.length && story.mine > 0 ? story.say(story.mine) : tr('L\'histoire commence ici')), n.length > 0 && [h('small', tr('Vous venez de découvrir')), h('div', n.map(o => h('button', { type: 'button', style: { '--ink': o.p.color ?? KINDS[o.p.kind]?.[2] ?? '#c27a1c' }, onclick: () => void openWorld(w.id, o.v.id, x) }, h('i'), called(o.p))))]) }
    const show = v => { shown?.end(); sheet = v; A.prefs.set('band', JSON.stringify({ ...pref('band', {}), [w.id]: v.id })); tabs.querySelectorAll('button').forEach((b, i) => b.setAttribute('aria-pressed', String(x.world.sheets[i] === v))); stage.replaceChildren(); shown = showSheet(stage, x, v, story, { quiet: true }); portrait(x, v, shown)
      shown.view.ready?.(E => { if (!shown.deep || v.type !== 'map' || calm()) return; const y = E.eye.yaw; let t = 0; E.on((c, dt) => { t += dt; E.eye.yaw = y + Math.sin(t / 11) * .13 }) }) }
    const tabs = h('div.segments.at-band-tabs', { 'data-hold': '' }, x.world.sheets.map(v => h('button', { type: 'button', title: sheetName(v), 'aria-label': sheetName(v), onclick: () => show(v) }, ic(TYPES[v.type][1]), x.world.sheets.length < 5 && h('span', sheetName(v)))))
    maps.style.minHeight = ''; one.replaceChildren(h('div.at-sect', h('h2.sect-title', called(w)), h('span.at-grow'), x.world.sheets.length > 1 && tabs, menuOf(called(w), () => [{ icon: 'globe', label: tr('Ouvrir dans l\'Atlas'), run: () => go(w.id, sheet.id) }, x.edits && { icon: 'pencil', label: tr('Modifier la feuille'), run: () => A.navigate(`/p/atlas/worlds/${w.id}/${sheet.id}/edit`) }, { icon: 'eye-off', label: tr('Cacher de cette page'), note: tr('pour vous seul'), run: () => { hide(`w:${w.id}@${page}`, true); again() } }, x.edits && '-', x.edits && x.world.sheets.length > 1 && { icon: 'layers', label: tr('Enlever cette feuille…'), note: sheetName(sheet), danger: true, run: () => void removeSheet(x, sheet) }, x.edits && { icon: 'trash', label: tr('Enlever la carte…'), danger: true, run: () => void removeWorld(w.id) }]), h('button.btn.btn-ghost', { type: 'button', onclick: () => void openWorld(w.id, sheet.id, x) }, ic('expand'), tr('Explorer'))), h('div.at-window', stage, over, place)); tell(); show(sheet); void story.count2(tell)
    one.wake = sleeps => shown?.view.engine?.()?.sleep?.(sleeps); ends.push(() => shown?.end())
  }
  draw(); watchers.add(again); return () => { off = true; watchers.delete(again); endArts(); for (const f of ends) f() }
}
