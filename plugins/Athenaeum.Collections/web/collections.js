// ================================================================== where it stands in the interface

let settings = { tab: true, library: true, search: true }

/** The row of the home page. */
function homeRow(el) {
  let undo = () => {}
  const draw = async () => {
    let x
    try { x = await all() } catch { return }
    const list = x.collections.filter(c => c.home && c.total > 0)
    undo(); undo = () => {}
    if (!el.isConnected || list.length === 0) return
    undo = A.ui.row(el, { title: tr('Collections'), to: '/p/collections/all', cards: list.map(c => ({ el: tile(c), key: c.id })) })
  }
  const stop = alive(el, draw)
  return () => { stop(); undo() }
}

/** On the page of a series or a book: the collections it is in. */
function inWhich(el, d) {
  const item = d.type === 'item', of = item ? `book/${d.card.id}` : `series/${d.id}`
  return alive(el, async () => {
    let list
    try { list = (await A.api.get(`${API}/of/${of}`)).filter(v => v.has) } catch { return }
    if (!el.isConnected) return
    el.replaceChildren(...(list.length ? [h('section.co-in', h('h2.sect-title', tr(list.length > 1 ? 'Dans ces collections' : 'Dans cette collection')), h('div.co-tiles', list.map(v => tile(v.card))))] : []))
  })
}

/** Under the results of a search. */
function searchRow(el, s) {
  if (!settings.search || s.q.trim().length < 2) return
  const fold = v => v.normalize('NFD').replace(/[\u0300-\u036f]/g, '').toLowerCase(), words = fold(s.q).split(/\s+/)
  void all().then(x => {
    const list = x.collections.filter(c => c.total > 0 && words.every(w => fold(`${c.name} ${c.text ?? ''}`).includes(w)))
    if (list.length && el.isConnected) el.replaceChildren(h('section.co-in', h('h2.sect-title', tr('Collections'), h('small', num(list.length))), h('div.co-tiles', list.map(tile))))
  }).catch(() => {})
}

function register() {
  const mark = ICONS.collection
  A.pages.register('all', { title: tr('Collections'), icon: mark, tab: settings.tab, bleed: true, configures: ID, render: listPage })
  A.pages.register('c', { title: tr('Collections'), icon: mark, menu: false, bleed: true, render: onePage })
  // A collection that a folder makes has one page: this one.
  A.groups?.registerPage('page', async id => { const c = (await all()).collections.find(v => v.folders?.includes(id)); return c ? to(c) : null })
  A.home.register('row', { title: tr('Collections'), place: 'middle', render: homeRow })
  A.details.registerSection('in', inWhich)
  A.search.registerSection('found', searchRow)
  A.details.registerMenu('add', d => (known?.create || known?.collections.some(c => c.edits) ? [{ label: tr('Ajouter à une collection'), icon: ICONS['list-plus'], run: () => openAdd(d) }] : []))
  A.filters?.registerActions('keep', f => (known?.create && f.query ? [{ label: tr('Garder'), icon: ICONS['list-plus'], title: tr('Une collection qui se remplit toute seule avec ce filtre'), run: () => openCreate(/(^|&)kind=podcast(&|$)/.test(f.query) ? 'listen' : 'read', { filter: f, name: f.title ?? '' }) }] : []))
  A.chosen?.registerActions('add', c => (known?.create || known?.collections.some(v => v.edits) ? [{ label: tr('Collection'), icon: ICONS['list-plus'], title: tr('Ajouter à une collection'), run: () => openChosen(c) }] : []))
  A.side?.register('pins', () => pins().map(id => known?.collections.find(c => c.id === id)).filter(Boolean).map(c => ({ label: c.name, path: to(c), icon: mark, count: c.total })))
  // A library that has collections of its own has a tab for them: no button beside it that says the same.
  A.library.registerActions('open', l => (settings.library && !l.collections ? [{ label: tr('Collections'), icon: mark, title: tr('Collections de cette bibliothèque'), run: () => A.navigate(`/p/collections/all/library/${l.id}`) }] : []))
}

register()
window.addEventListener('ath:lang', register)
void all().then(x => { settings = x.settings; register() }).catch(() => {})
// Somebody may have added a book, or a collection, on another device.
A.on('route', p => { if (p === '/') at = Math.min(at, Date.now() - 20_000) })
