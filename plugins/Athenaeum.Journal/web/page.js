// ------------------------------------------------------------------ the journal: one page, four sides

const TABS = [['', 'Aperçu', 'grid'], ['days', 'Jour par jour', 'history'], ['stats', 'Statistiques', 'chart'], ['badges', 'Insignes', 'trophy']]

function page(el, at) {
  const tab = TABS.find(t => t[0] === (at?.rest ?? '').split('/')[0]) ?? TABS[0]
  return alive(el, async () => {
    let x; try { x = await mine() } catch (e) { el.replaceChildren(h('p.jo-dim', tr('Le serveur ne répond pas.'))); return }
    if (!el.isConnected) return
    const tabs = TABS.filter(t => t[0] !== 'badges' || x.settings.badges), body = h('div.jo-body')
    const years = h('select.input.jo-years', { 'aria-label': tr('Bilan d\'une année'), onchange: e => { const y = e.target.value; e.target.value = ''; if (y) void story(+y) } }, h('option', { value: '' }, tr('Bilan de l\'année')), x.years.map(y => h('option', { value: y }, String(y))))
    // The name of the page is that of its tab in "My readings".
    el.replaceChildren(...[h('header.jo-head', h('div.segments.jo-tabs', { role: 'tablist' }, tabs.map(([k, n, i]) => h('button', { type: 'button', role: 'tab', 'aria-selected': String(k === tab[0]), onclick: () => A.navigate(`/p/journal/home${k ? `/${k}` : ''}`) }, ic(i), h('span', tr(n))))), h('div.jo-tools', x.years.length > 0 && years, h('button.btn.btn-ghost', { type: 'button', onclick: () => pick() }, ic('dice'), tr('Quoi lire ?')))), !x.on && h('p.jo-off', tr('Le journal est arrêté : rien de nouveau n\'y entre.'), ' ', h('a', { href: 'profile#journal', onclick: e => { e.preventDefault(); A.navigate('/profile#journal') } }, tr('Le reprendre'))), body].filter(Boolean))
    ;({ '': overview, days, stats: statistics, badges })[tab[0]](body, x)
  })
}

// ------------------------------------------------------------------ overview

/** A square for each day of the last year, week after week. */
function calendar(x) {
  const by = new Map(x.days.map(d => [d.d, d.s])), today = local(x.today), end = (today.getDay() + 6) % 7, wide = innerWidth > 800 ? 53 : 26, first = new Date(today); first.setDate(first.getDate() - end - (wide - 1) * 7)
  const at = (r, c) => { const d = new Date(first); d.setDate(d.getDate() + c * 7 + r); return d }, key = d => `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, '0')}-${String(d.getDate()).padStart(2, '0')}`
  let month = -1; const columns = Array.from({ length: wide }, (_, c) => { const m = at(0, c).getMonth(); if (m === month || c > wide - 2) return ''; month = m; return at(0, c).toLocaleDateString(A.locale(), { month: 'short' }) })
  return into('div.jo-calendar', el => C.cells(el, { title: tr('Une année de lecture'), rows: Array.from({ length: 7 }, (_, r) => (r % 2 ? '' : new Date(2024, 0, 1 + r).toLocaleDateString(A.locale(), { weekday: 'short' }))), columns, values: Array.from({ length: 7 }, (_, r) => Array.from({ length: wide }, (_, c) => (c === wide - 1 && r > end ? -1 : by.get(key(at(r, c))) ?? 0))), tell: (r, c, v) => ({ title: at(r, c).toLocaleDateString(A.locale(), { weekday: 'long', day: 'numeric', month: 'long' }), value: v ? time(v) : tr('Rien') }), onPick: (r, c) => { const d = at(r, c); d.setDate(d.getDate() + 1); A.navigate(`/p/journal/home/days/${key(d)}`) } }))
}

function overview(body, x) {
  const g = goalOf(x), s = x.streak, first = h('section.surface.jo-top3')
  first.append(
    h('button.jo-part', { type: 'button', onclick: () => editGoals(x) }, g ? ringOf(g.part, num(g.done), `/ ${num(g.target)}`) : h('span.jo-medal.jo-large', ic('target')), h('div', h('b', g ? (g.books ? tr('Livres en {y}', { y: local(x.today).getFullYear() }) : tr('Heures en {y}', { y: local(x.today).getFullYear() })) : tr('Se donner un objectif')), h('p', g ? g.words : tr('Des livres ou des heures dans l\'année')))),
    x.settings.streak ? h('div.jo-part', h('span.jo-flame.jo-large', { 'data-lit': s.today }, ic('flame')), h('div', h('b', s.now ? many(s.now, '{n} jour de suite', '{n} jours de suite') : tr('Pas de suite en cours')), h('p', s.best > s.now ? tr('Le record : {n} jours, jusqu\'au {d}', { n: num(s.best), d: short(s.bestTo) }) : s.now ? s.today ? tr('C\'est votre record.') : tr('Encore {n} min aujourd\'hui.', { n: Math.max(1, Math.ceil(x.goals.minutes - s.seconds / 60)) }) : tr('{n} minutes suffisent pour un jour.', { n: x.goals.minutes })))) : '',
    h('div.jo-part', weekBars(x), h('div', h('b', time(x.week.reduce((a, b) => a + b, 0))), h('p', x.weekBefore ? tr('cette semaine, {t} la précédente', { t: time(x.weekBefore) }) : tr('cette semaine')))))
  const month = local(x.today).toLocaleDateString(A.locale(), { month: 'long' })
  const defi = h('section.surface', h('h2.sect-title', tr('Le défi de {m}', { m: month })), h('div.jo-three', x.challenges.map(c => { const on = c.key === x.challenge, full = c.value >= c.goal
    return h('button.jo-defi', { type: 'button', 'aria-pressed': String(on), onclick: async () => { try { await A.api.put(`${API}/challenge`, { month: x.month, key: on ? null : c.key }); await changed() } catch (e) { oops(e) } } }, h('span.jo-medal', ic(full && on ? 'check' : CHALLENGES[c.key][1])), h('b', tr(CHALLENGES[c.key][0], { n: num(c.goal) })), line(c.value / c.goal), h('small', full ? tr('Réussi.') : `${num(c.value, 1)} / ${num(c.goal)}`)) })), !x.challenge && h('p.jo-dim', tr('Choisissez-en un, si le cœur vous en dit.')))
  const won = x.badges.filter(b => levelOf(b) > 0), last = [...won].sort((a, b) => String(b.won[levelOf(b) - 1]).localeCompare(String(a.won[levelOf(a) - 1]))), shelf = x.shelf.map(k => won.find(b => b.key === k)).filter(Boolean)
  body.append(first, h('section.surface', h('h2.sect-title', tr('Un an, jour après jour')), calendar(x)),
    ...(x.reading.length ? [h('section.surface', h('h2.sect-title', tr('Combien de temps encore')), h('div.jo-left', x.reading.slice(0, 6).map(b => h('button', { type: 'button', onclick: () => open(b) }, picture(b), h('span', h('b', b.title), line(b.percent), h('small', b.left ? tr('{t} pour finir', { t: time(b.left) }) : `${Math.round(b.percent * 100)} %`))))))] : []), defi,
    ...(x.settings.badges && won.length ? [h('section.surface', h('h2.sect-title', shelf.length ? tr('Ma vitrine') : tr('Derniers insignes'), h('a', { href: 'p/journal/home/badges', onclick: e => { e.preventDefault(); A.navigate('/p/journal/home/badges') } }, tr('Tous'))), h('div.jo-seals', (shelf.length ? shelf : last.slice(0, 4)).map(b => sealCard(b))))] : []))
}

function editGoals(x) {
  let g = { ...x.goals }
  const slider = (name, k, max, step, say) => { const out = h('output', say(g[k])); return h('label.jo-slide', h('span', tr(name), out), h('input', { type: 'range', min: k === 'minutes' ? 1 : 0, max, step, value: Math.min(g[k], max), oninput: e => { g[k] = +e.target.value; out.textContent = say(g[k]) } })) }
  const w = A.ui.dialog({ title: tr('Mes objectifs'), render: el => el.append(
    slider('Livres finis dans l\'année', 'books', 200, 1, v => (v ? num(v) : tr('aucun'))), slider('Heures dans l\'année', 'hours', 1000, 10, v => (v ? tr('{n} h', { n: num(v) }) : tr('aucun'))), slider('Un jour compte à partir de', 'minutes', 60, 1, v => tr('{n} min', { n: v })),
    h('label.jo-check', h('input', { type: 'checkbox', checked: g.rest, onchange: e => { g.rest = e.target.checked } }), h('span', tr('Un jour de repos par semaine'), h('small', tr('Après six jours de suite, un jour manqué ne casse rien.'))))),
  foot: el => el.append(h('button.btn.btn-primary', { type: 'button', onclick: async () => { try { await A.api.put(`${API}/goals`, g); w.close(); await changed() } catch (e) { oops(e) } } }, tr('Enregistrer'))) })
}

// ------------------------------------------------------------------ day by day

function days(body, x) {
  const list = h('div.jo-days'), more = h('button.btn.btn-ghost', { type: 'button' }, tr('Plus loin')); let before = (location.pathname.match(/days\/(\d{4}-\d\d-\d\d)/) ?? [])[1] ?? null, busy = false
  const book = b => h('div.jo-event', h('button.jo-cover', { type: 'button', disabled: !b.here, onclick: () => open(b), 'aria-label': b.title }, picture(b)), h('div',
    h('b', b.title), h('p', [b.finished ? tr('Fini') : b.dropped ? tr('Laissé de côté') : b.began ? tr('Commencé') : null, b.seconds > 30 ? time(b.seconds) : null, b.to != null && !b.finished ? tr('jusqu\'à {n} %', { n: Math.round(b.to * 100) }) : null].filter(Boolean).join(', '), ' ', stars(b.rating)),
    b.marks.map(m => h('q', { style: { '--ink': COLOURS[m.color] ?? COLOURS.yellow } }, m.text.length > 220 ? `${m.text.slice(0, 215)}…` : m.text)), b.marked > b.marks.length && h('small', many(b.marked - b.marks.length, 'et {n} autre', 'et {n} autres')), b.notes.map(n => h('p.jo-note', n))),
    b.finished && b.here && h('button.btn.btn-ghost.btn-icon', { type: 'button', title: tr('Une image à partager'), 'aria-label': tr('Une image à partager'), onclick: () => shareCard({ title: b.title, maker: b.maker, cover: b.cover, rating: b.rating, text: tr('Je viens de finir'), by: A.me()?.name }) }, ic('share')))
  const load = async () => {
    if (busy) return; busy = true
    try {
      const got = await A.api.get(`${API}/days?${Z}&n=12${before ? `&before=${before}` : ''}`); before = got.at(-1)?.day; more.hidden = got.length < 12
      list.append(...got.map(d => h('section', h('h3', d.day === x.today ? tr('Aujourd\'hui') : day(d.day, { weekday: 'long', day: 'numeric', month: 'long', year: d.day.slice(0, 4) === x.today.slice(0, 4) ? undefined : 'numeric' }), d.seconds > 30 && h('small', time(d.seconds))), h('div', d.books.map(book)))))
      if (!list.childElementCount) list.append(h('p.jo-dim', tr('Rien encore. Ouvrez un livre, et la première journée s\'écrira ici.')))
    } catch (e) { oops(e) } finally { busy = false }
  }
  more.onclick = load; body.append(...(before ? [h('p.jo-dim', h('a', { href: 'p/journal/home/days', onclick: e => { e.preventDefault(); A.navigate('/p/journal/home/days') } }, tr('Revenir à aujourd\'hui')))] : []), list, h('div.jo-more', more)); void load()
}

// ------------------------------------------------------------------ statistics

const KINDS = { book: ['Livres', 1], audiobook: ['Livres audio', 2], comic: ['BD', 3], manga: ['Mangas', 4], podcast: ['Podcasts', 5] }, VIA = { web: 'Navigateur', android: 'App Android', desktop: 'App pour ordinateur', koreader: 'KOReader', mihon: 'Mihon', kobo: 'Kobo', hand: 'Ajouté à la main' }
/** Seven ways of reading: neither end is the good one. */
const LINES = { night: ['Le jour', 'La nuit'], ears: ['Les yeux', 'Les oreilles'], curious: ['Un genre à soi', 'De tout'], faithful: ['Toujours un nouvel auteur', 'Fidèle à ses auteurs'], end: ['Laisse tomber sans regret', 'Va jusqu\'au bout'], long: ['Par petites touches', 'Par longues séances'], many: ['Un livre à la fois', 'Plusieurs à la fois'] }

function statistics(body, x) {
  const ranges = [['30', '30 jours'], ['365', 'Un an'], ['year', 'Cette année'], ['all', 'Depuis le début']]; let range = pref('range', '365'), turn = 0; const out = h('div.jo-stats')
  const seg = h('div.segments', { role: 'group', 'aria-label': tr('Période') }, ranges.map(([k, n]) => h('button', { type: 'button', 'aria-pressed': String(k === range), onclick: e => { range = k; A.prefs.set('range', JSON.stringify(k)); seg.querySelectorAll('button').forEach(b => b.setAttribute('aria-pressed', String(b === e.currentTarget))); void load() } }, tr(n))))
  const box = (title, inside, cls = '') => h(`section.surface${cls}`, h('h2.sect-title', title), inside), find = (k, v) => () => A.navigate(`/books?${k}=${encodeURIComponent(v)}`)
  const load = async () => {
    const n = ++turn, d = local(x.today); let from = ''
    if (range === 'year') from = `${d.getFullYear()}-01-01`; else if (range !== 'all') { d.setDate(d.getDate() - +range + 1); from = `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, '0')}-${String(d.getDate()).padStart(2, '0')}` }
    let r; try { r = await A.api.get(`${API}/stats?${Z}${from ? `&from=${from}` : ''}`) } catch (e) { oops(e); return }
    if (n !== turn) return
    const s = r.stats, p = r.portrait
    if (!s.seconds && !s.finished) { out.replaceChildren(h('p.jo-dim', tr('Rien sur cette période.'))); return }
    const labels = s.at.map(d => day(d, s.months ? { month: 'short', ...(s.at.length > 14 ? { year: '2-digit' } : {}) } : { day: 'numeric', month: 'short' })), full = s.at.map(d => day(d, s.months ? { month: 'long', year: 'numeric' } : undefined)), hour = i => new Date(2024, 0, 1, i).toLocaleTimeString(A.locale(), { hour: 'numeric' }), H = v => tr('{n} h', { n: num(v, 1) }), to = a => a.map(v => Math.round(v / 360) / 10)
    const ranks = (rows, k) => into('div', el => C.ranks(el, rows.map(v => ({ name: v.name, value: v.seconds, note: many(v.books, '{n} livre', '{n} livres'), run: k && find(k, v.name) })), time))
    const [top, ...rest] = [
      h('dl.jo-figures', [[hours(s.seconds), tr('dans les livres')], [num(s.finished), tr('finis')], [num(s.pages), tr('pages')], [num(s.days), tr('jours')], [time(s.average), tr('les jours où vous lisez')]].map(([v, w]) => h('div', h('dt', w), h('dd', v)))),
      box(s.months ? tr('Mois après mois') : tr('Jour après jour'), into('div', el => C.bars(el, { labels, full, format: H, height: 220, series: [{ name: tr('Lu'), color: 1, values: to(s.read) }, { name: tr('Écouté'), color: 2, values: to(s.heard) }] })), '.jo-whole'),
      box(tr('Finis'), into('div', el => C.bars(el, { labels, full, height: 170, series: [{ name: tr('Finis'), values: s.ended }] }))),
      box(tr('À quelle heure'), into('div', el => C.bars(el, { labels: s.hours.map((_, i) => (i % 3 ? '' : hour(i))), full: s.hours.map((_, i) => hour(i)), height: 170, format: H, series: [{ name: tr('Heures'), values: to(s.hours) }] }))),
      s.genres.length > 0 && box(tr('Genres'), ranks(s.genres.slice(0, 8), 'genre')), s.authors.length > 0 && box(tr('Auteurs'), ranks(s.authors.slice(0, 8), 'author')),
      s.top.length > 0 && box(tr('Où le temps est passé'), into('div', el => C.ranks(el, s.top.slice(0, 6).map(v => ({ name: v.title, value: v.seconds, picture: cover(v.cover), run: () => open(v) })), time))),
      s.series.length > 1 && box(tr('Séries'), ranks(s.series.slice(0, 6))), s.narrators.length > 1 && box(tr('Narrateurs'), ranks(s.narrators.slice(0, 6), 'narrator')),
      s.kinds.length > 1 && box(tr('Ce que vous lisez'), into('div', el => C.ranks(el, s.kinds.map(k => ({ name: tr(KINDS[k.kind][0]), value: k.seconds, color: KINDS[k.kind][1] })), time))),
      box(tr('Jours de la semaine'), into('div', el => C.bars(el, { labels: s.week.map((_, i) => new Date(2024, 0, 1 + i).toLocaleDateString(A.locale(), { weekday: 'short' })), full: s.week.map((_, i) => new Date(2024, 0, 1 + i).toLocaleDateString(A.locale(), { weekday: 'long' })), height: 170, format: H, series: [{ name: tr('Heures'), values: to(s.week) }] }))),
      s.lengths.some(Boolean) && box(tr('La taille des livres finis'), into('div', el => C.bars(el, { labels: ['< 2 h', '2 – 5 h', '5 – 10 h', '10 – 20 h', '> 20 h'], height: 170, series: [{ name: tr('Livres'), values: s.lengths }] }))),
      s.stars.some(Boolean) && box(tr('Vos notes'), into('div', el => C.bars(el, { labels: s.stars.map((_, i) => (i % 2 ? `${(i + 1) / 2}` : '')), full: s.stars.map((_, i) => tr('{n} étoiles', { n: num((i + 1) / 2, 1) })), height: 170, series: [{ name: tr('Livres'), values: s.stars }] }))),
      s.gone.some(Boolean) && box(tr('Où vous laissez tomber'), into('div', el => C.bars(el, { labels: ['0 – 20 %', '20 – 40 %', '40 – 60 %', '60 – 80 %', '80 – 100 %'], height: 170, series: [{ name: tr('Livres'), values: s.gone }] }))),
      s.decades.length > 1 && box(tr('L\'âge des livres'), into('div', el => { const a = s.decades[0].decade, b = s.decades.at(-1).decade, by = new Map(s.decades.map(v => [v.decade, v.n])), few = (b - a) / 10 > 16, at = few ? s.decades.map(v => v.decade) : Array.from({ length: (b - a) / 10 + 1 }, (_, i) => a + i * 10); C.bars(el, { labels: at.map(String), full: at.map(v => tr('Années {n}', { n: v })), height: 170, series: [{ name: tr('Livres'), values: at.map(v => by.get(v) ?? 0) }] }) })),
      s.languages.length > 1 && box(tr('Langues'), ranks(s.languages.slice(0, 6).map(l => ({ ...l, name: (() => { try { return new Intl.DisplayNames([A.locale()], { type: 'language' }).of(l.name) } catch { return l.name } })() })))),
      s.devices.length > 1 && box(tr('Avec quoi'), into('div', el => C.ranks(el, s.devices.map(v => ({ name: tr(VIA[v.name] ?? v.name), value: v.seconds })), time))),
      (s.speed.length > 0 || s.longest) && box(tr('En passant'), h('ul.jo-facts', s.speed.map(v => h('li', tr({ book: 'Vous lisez {n} pages de livre à l\'heure.', comic: 'Vous lisez {n} pages de BD à l\'heure.', manga: 'Vous lisez {n} pages de manga à l\'heure.' }[v.kind], { n: num(v.pages) }))), s.longest && h('li', tr('Votre plus longue séance : {t}, le {d}, avec {b}.', { t: time(s.longest.seconds), d: short(s.longest.day), b: s.longest.title })))),
      p && box(tr('Votre façon de lire'), h('div', h('div.jo-lines', p.lines.map(l => h('div', h('span', { 'data-on': l.value < 45 }, tr(LINES[l.key][0])), h('i', { style: { '--at': `${l.value}%` } }), h('span', { 'data-on': l.value > 55 }, tr(LINES[l.key][1]))))), h('p.jo-dim', tr('Votre heure est {h}, pour {n} minutes le plus souvent.', { h: hour(p.hour), n: num(p.sitting) }), ' ', p.genre && p.author ? tr('Ce qui revient toujours : {g}, et {a}.', { g: p.genre.toLowerCase(), a: p.author }) : '')), '.jo-whole'),
    ].filter(Boolean)
    const whole = rest.filter(v => v.classList.contains('jo-whole'))
    out.replaceChildren(top, whole[0], h('div.jo-columns', rest.filter(v => !whole.includes(v))), ...whole.slice(1))
  }
  body.append(h('div.jo-range', seg), out); void load()
}

// ------------------------------------------------------------------ badges

function sealCard(b, onPick) {
  const n = levelOf(b), full = n === b.steps.length, next = b.steps[Math.min(n, b.steps.length - 1)]
  return h('button.jo-badge', { type: 'button', 'data-won': n > 0, onclick: () => (onPick ?? showBadge)(b) }, seal(b), h('b', badgeName(b)), h('small', badgeText(b)), !b.secret && !full && line(b.value / next), !b.secret && h('em', full ? tr('Complet') : `${num(Math.min(b.value, next))} / ${num(next)}`))
}
function showBadge(b) {
  const n = levelOf(b)
  A.ui.dialog({ title: badgeName(b), render: el => el.append(h('div.jo-one', seal(b, 150), b.secret ? h('p', badgeText(b)) : h('ol', b.steps.map((s, i) => h('li', { 'data-won': i < n }, ic(i < n ? 'check' : 'target'), h('span', asksFor(b.key, s)), h('small', b.won[i] ? short(b.won[i]) : i === n ? tr('encore {n}', { n: num(s - b.value) }) : '')))), b.secret && b.won[0] && h('small', short(b.won[0])))) })
}
function badges(body, x) {
  const won = x.badges.reduce((a, b) => a + levelOf(b), 0), all = x.badges.reduce((a, b) => a + b.steps.length, 0); let shelf = [...x.shelf], choosing = false
  const draw = () => {
    body.replaceChildren(h('div.jo-count', h('p', h('b', num(won)), ' ', tr('sur {n}', { n: num(all) }), line(won / all)), h('button.btn.btn-ghost', { type: 'button', 'aria-pressed': String(choosing), onclick: async () => { if (choosing) { try { await A.api.put(`${API}/shelf`, { badges: shelf }); choosing = false; await changed(); return } catch (e) { oops(e) } } choosing = !choosing; draw() } }, ic('eye'), choosing ? tr('Garder ma vitrine ({n} sur 3)', { n: shelf.length }) : tr('Choisir ma vitrine'))),
      ...Object.keys(GROUPS).map(g => h('section', h('h2.sect-title', tr(GROUPS[g])), h('div.jo-seals', x.badges.filter(b => b.group === g).map(b => { const c = sealCard(b, choosing && levelOf(b) ? () => { shelf = shelf.includes(b.key) ? shelf.filter(k => k !== b.key) : [...shelf, b.key].slice(-3); draw() } : null); if (choosing) c.dataset.picked = shelf.includes(b.key); return c })))))
  }
  draw()
}
/** Said once, wherever the person is: a level that was not there before. */
function newBadges(x) {
  if (!x.settings.badges) return
  const now = Object.fromEntries(x.badges.map(b => [b.key, levelOf(b)]).filter(b => b[1])), had = pref('levels', null), fresh = had ? x.badges.filter(b => levelOf(b) > (had[b.key] ?? 0)) : []
  if (!had || fresh.length) A.prefs.set('levels', JSON.stringify(now))
  if (!fresh.length) return
  const b = fresh[0], box = h('button.jo-won', { type: 'button', onclick: () => { box.remove(); A.navigate('/p/journal/home/badges') } }, seal(b, 58), h('span', h('small', fresh.length > 1 ? tr('{n} nouveaux insignes', { n: fresh.length }) : tr('Nouvel insigne')), h('b', badgeName(b)))); document.body.append(box); setTimeout(() => box.remove(), 8000)
}
