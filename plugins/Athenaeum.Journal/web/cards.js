// ------------------------------------------------------------------ the small cards: on the home page, and at the top of the journal

const goalOf = x => {
  const g = x.goals, y = x.year, books = g.books > 0, target = books ? g.books : g.hours, done = books ? y.finished : y.seconds / 3600
  if (!target) return null
  const due = target * y.day / y.of, ahead = Math.round(done - due)
  return { target, done, books, part: done / target, words: done >= target ? tr('Objectif atteint.') : ahead >= 1 ? books ? many(ahead, '{n} livre d\'avance', '{n} livres d\'avance') : tr('{n} h d\'avance', { n: num(ahead) }) : ahead <= -1 ? books ? many(-ahead, '{n} livre de retard', '{n} livres de retard') : tr('{n} h de retard', { n: num(-ahead) }) : tr('Dans le rythme') }
}
const CHALLENGES = {
  finish: ['Finir {n} livres', 'book'], days: ['Lire {n} jours', 'calendar'], author: ['{n} auteurs jamais lus', 'feather'], big: ['Un livre de plus de 9 heures', 'mountain'], heard: ['{n} heures à écouter', 'headphones'], genre: ['Un genre jamais lu', 'shapes'], again: ['Relire un livre aimé', 'repeat'],
  marks: ['{n} passages ou signets', 'highlighter'], dawn: ['{n} matins de lecture avant 9 h', 'sunrise'], saga: ['{n} tomes d\'une même série', 'library'], old: ['Un livre d\'avant 1950', 'scroll'], read: ['{n} heures à lire', 'hourglass'], drawn: ['{n} BD ou mangas', 'layers'], weekend: ['Une heure de lecture, {n} jours de week-end', 'coffee'],
}
const line = part => h('span.jo-line', h('i', { style: { width: `${Math.max(0, Math.min(1, part)) * 100}%` } }))
const ringOf = (part, words, small) => into('div.jo-ring', el => C.ring(el, part, words, small))
const weekBars = x => { const top = Math.max(1, ...x.week), names = Array.from({ length: 7 }, (_, i) => new Date(2024, 0, 1 + i).toLocaleDateString(A.locale(), { weekday: 'narrow' })), today = (local(x.today).getDay() + 6) % 7
  return h('div.jo-week', { 'aria-hidden': 'true' }, x.week.map((s, i) => h('span', { 'data-today': i === today, title: `${new Date(2024, 0, 1 + i).toLocaleDateString(A.locale(), { weekday: 'long' })} : ${time(s)}` }, h('i', { style: { height: `${s ? Math.max(8, s / top * 100) : 0}%` } }), h('small', names[i])))) }

/** Each card: its name, whether it has something to say, and what it draws. All of them lead somewhere. */
const CARDS = {
  goal: { name: 'Objectif de l\'année', of: x => { const g = goalOf(x); return g && { to: '/p/journal/home', el: [ringOf(g.part, num(g.done), `/ ${num(g.target)}`), h('div', h('b', g.books ? tr('Livres en {y}', { y: local(x.today).getFullYear() }) : tr('Heures en {y}', { y: local(x.today).getFullYear() })), h('p', g.words))] } } },
  streak: { name: 'Suite de jours', of: x => x.settings.streak && x.streak.now > 1 && { to: '/p/journal/home', el: [h('span.jo-flame', { 'data-lit': x.streak.today }, ic('flame')), h('div', h('b.jo-n', many(x.streak.now, '{n} jour de suite', '{n} jours de suite')), h('p', x.streak.today ? tr('Aujourd\'hui compte déjà.') : x.streak.resting ? tr('Hier était le jour de repos.') : tr('Encore {n} min aujourd\'hui.', { n: Math.max(1, Math.ceil(x.goals.minutes - x.streak.seconds / 60)) })))] } },
  week: { name: 'Ma semaine', of: x => x.week.some(Boolean) && { to: '/p/journal/home/stats', el: [weekBars(x), h('div', h('b', time(x.week.reduce((a, b) => a + b, 0))), h('p', tr('cette semaine')))] } },
  challenge: { name: 'Défi du mois', of: x => { const c = x.challenge && x.challenges.find(v => v.key === x.challenge); return c && { to: '/p/journal/home', el: [h('span.jo-medal', ic(CHALLENGES[c.key][1])), h('div', h('b', tr(CHALLENGES[c.key][0], { n: num(c.goal) })), line(c.value / c.goal), h('p', c.value >= c.goal ? tr('Réussi.') : `${num(c.value, 1)} / ${num(c.goal)}`))] } } },
  left: { name: 'Temps qu\'il reste', of: x => { const r = x.reading.filter(b => b.left).sort((a, b) => a.left - b.left)[0]; return r && { to: `/item/${r.itemId}`, el: [picture(r), h('div', h('b', r.title), h('p', tr('{t} pour finir', { t: time(r.left) })))] } } },
  passage: { name: 'Passage du jour', wide: true, of: x => x.words && { to: `/history?tab=passages&item=${x.words.itemId}`, el: [h('div', h('q', x.words.text.length > 190 ? `${x.words.text.slice(0, 185).trimEnd()}…` : x.words.text), h('p', x.words.book))] } },
  author: { name: 'Mon auteur du moment', of: x => x.authors?.[0]?.seconds > 3600 && { to: `/books?author=${encodeURIComponent(x.authors[0].name)}`, el: [h('span.jo-medal', ic('feather')), h('div', h('b', x.authors[0].name), h('p', tr('{t} en un an', { t: time(x.authors[0].seconds) })))] } },
  badge: { name: 'Prochain insigne', of: x => { const b = x.badges.filter(v => !v.secret && levelOf(v) < v.steps.length && v.value > 0).map(v => ({ v, p: v.value / v.steps[levelOf(v)] })).sort((a, c) => c.p - a.p)[0]; return b && { to: '/p/journal/home/badges', el: [seal(b.v, 52), h('div', h('b', badgeName(b.v)), line(b.p), h('p', `${num(b.v.value)} / ${num(b.v.steps[levelOf(b.v)])}`))] } } },
  tonight: { name: 'Quoi lire ?', of: () => ({ run: () => pick(), el: [h('span.jo-medal', ic('dice')), h('div', h('b', tr('Quoi lire ?')), h('p', tr('Dites combien de temps vous avez.')))] }) },
}
const chosenCards = () => { const c = pref('cards', null); return Array.isArray(c) ? c.filter(k => CARDS[k]) : ['goal', 'streak', 'week', 'left', 'passage', 'tonight'] }
const cardOf = (k, x) => { const c = CARDS[k].of(x); if (!c) return null; const el = h(c.run ? 'button.jo-card' : 'a.jo-card', c.run ? { type: 'button', onclick: c.run } : { href: c.to.slice(1), onclick: e => { if (e.ctrlKey || e.metaKey || e.shiftKey) return; e.preventDefault(); A.navigate(c.to) } }, c.el); if (CARDS[k].wide) el.dataset.wide = ''; return el }

/** The row of the home page: nothing at all when there is nothing to say. */
function homeCards(el) {
  return alive(el, async () => {
    let x; try { x = await mine() } catch { return }
    if (!el.isConnected || !x.settings.home) { el.replaceChildren(); return }
    const list = chosenCards().map(k => cardOf(k, x)).filter(Boolean)
    el.replaceChildren(...(list.length ? [h('section.jo-home', h('div.jo-cards', list, h('button.jo-card.jo-edit', { type: 'button', title: tr('Choisir les cartes'), 'aria-label': tr('Choisir les cartes'), onclick: editCards }, ic('settings'))))] : []))
  })
}

function editCards() {
  let list = chosenCards()
  A.ui.dialog({
    title: tr('Les cartes de l\'accueil'),
    render: el => {
      const draw = () => el.replaceChildren(h('p.jo-dim', tr('Celles qui n\'ont rien à dire ne prennent pas de place.')), h('ul.jo-order', [...list, ...Object.keys(CARDS).filter(k => !list.includes(k))].map(k => { const on = list.includes(k), i = list.indexOf(k), set = n => { list = n; A.prefs.set('cards', JSON.stringify(list)); draw(); watchers.forEach(f => f()) }
        return h('li', { 'data-off': !on }, h('label', h('input', { type: 'checkbox', checked: on, onchange: () => set(on ? list.filter(v => v !== k) : [...list, k]) }), tr(CARDS[k].name)), on && [h('button', { type: 'button', disabled: i === 0, title: tr('Monter'), 'aria-label': tr('Monter'), onclick: () => { const n = [...list]; [n[i - 1], n[i]] = [n[i], n[i - 1]]; set(n) } }, ic('arrow-up')), h('button', { type: 'button', disabled: i === list.length - 1, title: tr('Descendre'), 'aria-label': tr('Descendre'), onclick: () => { const n = [...list]; [n[i + 1], n[i]] = [n[i], n[i + 1]]; set(n) } }, ic('arrow-down'))]) })))
      draw()
    },
  })
}
