
// ================================================================== discover: what is not here, and why it may please

const WHY = { author: ['Du même auteur que vos lectures : {of}', 'feather'], genre: ['Parce que vous lisez : {of}', 'shapes'], like: ['Avec {of}, on aime aussi', 'heart'], now: ['Beaucoup lu en ce moment', 'flame'] }
async function discoverTab(body, alive, ask) {
  let list
  const load = async again => {
    body.replaceChildren(spinner(tr('On regarde ce qui vous irait…')))
    list = await A.api.get(`${API}/discover${again ? '?again=true' : ''}`)
    if (alive()) draw()
  }
  const say = (x, i, text) => { void A.api.put(`${API}/discover/taste`, x).catch(fail); if (i) { list = list.filter(v => v.key !== i.key && !(x.less && v.author === i.author)); draw() } if (text) A.toast(text, 'ok') }
  const card = i => h('article', { class: 'rq-idea' },
    h('a', { class: 'rq-idea-pic', href: i.url || null, target: '_blank', rel: 'noreferrer noopener', title: i.source ? tr('Voir chez {name}', { name: i.source }) : null }, cover(i.cover, i.kind === 'manga' ? 'manga' : 'ebook')),
    h('div', {}, h('h3', {}, i.title), h('p', {}, [i.author, i.year].filter(Boolean).join(', ')), i.rating > 0 && h('p', { class: 'rq-idea-star', svg: 'star' }, i.rating.toLocaleString(A.locale(), { maximumFractionDigits: 1 }))),
    h('div', { class: 'rq-idea-do' }, state?.types.length > 0 && h('button', { class: 'btn btn-primary rq-small', onclick: () => ask([i.title, i.author].filter(Boolean).join(' ')) }, tr('Demander')),
      i.author && h('button', { class: 'btn btn-ghost btn-icon rq-small', svg: 'thumbs-up', title: tr('Plus de {name}', { name: i.author }), 'aria-label': tr('Plus de {name}', { name: i.author }), onclick: () => say({ more: i.author }, null, tr('Il y en aura plus de {name}.', { name: i.author })) }),
      h('button', { class: 'btn btn-ghost btn-icon rq-small', svg: 'x', title: tr('Pas pour moi'), 'aria-label': tr('Pas pour moi'), onclick: () => say({ no: i.key }, i) })))
  const draw = () => {
    const groups = new Map(); for (const i of list) { const k = `${i.reason}|${i.of ?? ''}`; if (!groups.has(k)) groups.set(k, []); groups.get(k).push(i) }
    body.replaceChildren(...(list.length ? [h('div', { class: 'rq-bar' }, h('p', { class: 'rq-detail' }, tr('Le serveur pose les questions, sans dire pour qui.')), h('button', { class: 'btn btn-ghost rq-small', svg: 'refresh-cw', onclick: busy(() => load(true)) }, tr('D\'autres idées'))),
      ...[...groups.values()].sort((a, b) => b[0].weight - a[0].weight).map(g => h('section', { class: 'rq-ideas' }, h('h2', { class: 'rq-h2', svg: WHY[g[0].reason][1] }, tr(WHY[g[0].reason][0], { of: g[0].of ?? '' })), h('div', { class: 'rq-idea-row' }, g.map(card))))]
      : [h('p', { class: 'rq-empty' }, tr('Aucune idée pour l\'instant : lisez un peu, et revenez.'))]))
  }
  await load(false)
}

// ================================================================== on the home page: what is on its way

function onItsWay(el) {
  let timer = 0
  const draw = async () => {
    clearTimeout(timer); if (!el.isConnected) return
    let list; try { list = await A.api.get(`${API}/`) } catch { return }
    if (!el.isConnected) return
    const fresh = Date.now() - 3 * 864e5, some = list.filter(r => r.mine && (isOpen(r.status) || r.status === 'arrived' && r.itemId && new Date(r.updatedAt) > fresh)).slice(0, 12)
    el.replaceChildren(...(some.length ? [h('section', { class: 'rq-way' }, h('h2', { class: 'sect-title' }, tr('En route')), h('div', { class: 'rq-way-row' }, some.map(r => h('button', { class: 'rq-way-card', onclick: () => A.navigate(r.itemId ? `/item/${r.itemId}` : '/p/requests/list') }, cover(r.cover, r.type), h('span', {}, h('b', {}, r.title), chip(r.status))))))] : []))
    if (some.some(r => isOpen(r.status))) timer = setTimeout(() => void draw(), 30000)
  }
  void draw(); listeners.add(draw)
  return () => { clearTimeout(timer); listeners.delete(draw) }
}
const settle = () => {
  A.home?.register('way', { title: tr('En route'), place: 'next', render: onItsWay })
  // A volume that a series does not have: asked for from its page.
  A.details.registerMissing?.('ask', m => (state?.canAsk && state.types.length ? [{ label: tr('Demander'), icon: ICONS['book-plus'], run: () => A.navigate(`/p/requests/list/ask/${encodeURIComponent(m.numbers.length === 1 ? `${m.name} ${m.numbers[0]}` : m.name)}`) }] : []))
  A.commands?.register('discover', { label: tr('Découvrir des livres'), title: 'idées suggestions recommandations nouveautés discover', icon: ICONS['book-plus'], run: () => A.navigate('/p/requests/list/discover') })
}
settle()
window.addEventListener('ath:lang', settle)
