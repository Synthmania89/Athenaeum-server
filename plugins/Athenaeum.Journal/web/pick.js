// ------------------------------------------------------------------ "what shall I read?": three books, with the reason for each

const TIMES = [['quarter', 'Un quart d\'heure', .3], ['hour', 'Une heure', 1.2], ['evening', 'Une soirée', 4], ['weekend', 'Un week-end', 12], ['any', 'Peu importe', 0]]
const SORTS = [['', 'Tout'], ['book', 'Livres'], ['audiobook', 'Livres audio'], ['comic', 'BD'], ['manga', 'Mangas']]

/** The books that fit in the time there is, the ones nearest to what this person likes first; and one that is far from it, now and then. */
async function offers(x, when, kind, seen) {
  const max = TIMES.find(t => t[0] === when)[2], kinds = kind ? [kind] : ['book', 'audiobook', 'comic', 'manga'], pages = { book: x.speed.book ?? 45, comic: x.speed.comic ?? 60, manga: x.speed.manga ?? 110 }
  const asks = kinds.map(k => { const q = new URLSearchParams({ kind: k, state: 'unread', sort: 'random', limit: '40' }); if (max) q.set(k === 'audiobook' ? 'maxHours' : 'maxPages', String(k === 'audiobook' ? Math.max(1, Math.round(max)) : Math.max(8, Math.round(max * pages[k])))); return A.api.get(`api/find?${q}`).then(r => (r.items ?? r.series ?? []).map(b => ({ ...b, kind: b.kind ?? k })), () => []) })
  const [home, ...found] = await Promise.all([A.api.get('api/home').catch(() => null), ...asks]), not = new Set([...x.notThese, ...seen]), like = new Map((x.genres ?? []).map((g, i) => [g.name.toLowerCase(), 1 - i / 14])), makers = new Map((x.authors ?? []).map((a, i) => [a.name.toLowerCase(), 1 - i / 12]))
  const list = []
  for (const e of home?.upNext ?? []) { const c = e.item; if (c && !not.has(c.id) && kinds.includes(e.kind ?? c.kind)) list.push({ id: c.id, title: e.title ?? c.title ?? e.seriesName, series: e.seriesName, cover: c.cover ?? e.seriesCover, score: 1.5, why: tr('La suite de {name}', { name: e.seriesName }) }) }
  for (const e of home?.wanted ?? []) { const c = e.item; if (c && !not.has(c.id) && kinds.includes(e.kind ?? c.kind)) list.push({ id: c.id, title: e.title ?? c.title ?? e.seriesName, cover: c.cover ?? e.seriesCover, score: 1.3, why: tr('Il est dans votre liste à lire') }) }
  for (const b of found.flat()) {
    const id = b.itemId ?? b.id; if (!b.itemId || not.has(id) || list.some(v => v.id === id || v.title === (b.only?.title ?? b.name))) continue
    const split = s => String(s ?? '').split(/[,;/]/).map(v => v.trim()).filter(Boolean), g = split(b.genres).map(v => [v, like.get(v.toLowerCase()) ?? 0]).sort((p, q) => q[1] - p[1])[0], m = split(b.authors).map(v => [v, makers.get(v.toLowerCase()) ?? 0]).sort((p, q) => q[1] - p[1])[0]
    const age = (Date.now() - new Date(b.addedAt)) / 864e5, r = b.rating ?? 0
    const why = m?.[1] > .2 ? tr('Vous lisez beaucoup {name}', { name: m[0] }) : g?.[1] > .2 ? tr('Du {genre}, comme vous aimez', { genre: g[0].toLowerCase() }) : r >= 8 ? tr('Très bien noté : {n} sur 10', { n: num(r, 1) }) : age > 300 ? tr('Il attend sur l\'étagère depuis {n} mois', { n: num(Math.round(age / 30)) }) : age < 15 ? tr('Il vient d\'arriver') : tr('Pour changer un peu')
    list.push({ id, title: b.only?.title ?? b.name, maker: b.authors, cover: b.cover, score: (m?.[1] ?? 0) * 1.1 + (g?.[1] ?? 0) * .8 + r / 25 + Math.random() * .55, why })
  }
  return list.sort((a, b) => b.score - a.score).slice(0, 3)
}

async function pick() {
  let when = pref('pick.when', 'evening'), kind = pref('pick.kind', ''), turn = 0; const seen = new Set()
  const x = await mine().catch(() => null); if (!x) { oops(); return }
  const w = A.ui.dialog({
    title: tr('Quoi lire ?'), wide: true,
    render: el => {
      const out = h('div.jo-offers', { 'aria-live': 'polite' })
      const draw = async () => {
        const n = ++turn; out.dataset.busy = ''; const list = await offers(x, when, kind, seen); if (n !== turn) return; delete out.dataset.busy
        out.replaceChildren(...(list.length ? list.map(b => h('article', picture(b, 300), h('div', h('h3', b.title), b.maker && h('p.jo-dim', b.maker), h('p.jo-why', b.why), h('div.jo-do', h('button.btn.btn-primary', { type: 'button', onclick: () => { w.close(); open(b) } }, tr('Voir')), h('button.btn.btn-ghost', { type: 'button', title: tr('Ne plus me le proposer'), 'aria-label': tr('Ne plus me le proposer'), onclick: () => { x.notThese.push(b.id); void A.api.put(`${API}/not`, { itemId: b.id, not: true }).catch(() => {}); void draw() } }, ic('ban')))))) : [h('p.jo-dim', seen.size ? tr('C\'est tout ce qui correspond.') : tr('Rien de non lu ne correspond.'))]))
        list.forEach(b => seen.add(b.id))
      }
      const choose = (list, now, set) => h('div.jo-pills', { role: 'radiogroup' }, list.map(([k, n]) => h('button', { type: 'button', role: 'radio', 'aria-checked': String(k === now), onclick: e => { set(k); e.currentTarget.parentNode.querySelectorAll('button').forEach(b => b.setAttribute('aria-checked', String(b === e.currentTarget))); seen.clear(); void draw() } }, tr(n))))
      el.append(choose(TIMES, when, k => { when = k; A.prefs.set('pick.when', JSON.stringify(k)) }), choose(SORTS, kind, k => { kind = k; A.prefs.set('pick.kind', JSON.stringify(k)) }), out); el.jo = draw; void draw()
      const again = h('button.btn.btn-ghost.jo-again', { type: 'button', onclick: () => void draw() }, ic('dice'), tr('Trois autres')); el.append(again)
    },
  })
}
