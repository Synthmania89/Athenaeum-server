// ================================================================== the page: /p/seasons/me

/** Element builder: text is always text, never markup. `svg` takes an icon name. */
function h(tag, props, ...children) {
  const el = document.createElement(tag)
  for (const [k, v] of Object.entries(props || {})) {
    if (v == null || v === false) continue
    if (k === 'class') el.className = v
    else if (k === 'svg') el.insertAdjacentHTML('afterbegin', ICONS[v] || '')
    else if (k.startsWith('on')) el.addEventListener(k.slice(2), v)
    else if (k in el && k !== 'list') el[k] = v
    else el.setAttribute(k, v)
  }
  for (const c of children.flat(9)) if (c != null && c !== false) el.append(c instanceof Node ? c : String(c))
  return el
}
const when = (from, to = from, year) => {
  const f = new Intl.DateTimeFormat(A.locale(), { day: 'numeric', month: 'long', timeZone: 'UTC', ...(year && { year: 'numeric' }) })
  return from === to ? f.format(dateOf(from)) : f.formatRange(dateOf(from), dateOf(to))
}
const LOOK_NAMES = { birthday: 'Anniversaire', valentine: 'Cœurs', newyear: 'Confettis et étincelles', blossom: 'Cerisiers en fleurs', autumn: "Feuilles d'automne", winter: "Neige d'hiver", bookday: 'Pages qui volent', tanabata: 'Étoiles' }

function page(el) {
  let forAll = false, sending = 0, gone = false
  const root = h('div', { class: 'fp' })
  el.append(root)
  const admin = () => !!A.me()?.isAdmin
  const store = () => (forAll ? house : mine)
  /** The choice this page changes, with everything that was not chosen filled in. */
  const choice = () => (forAll ? { ...START, ...house } : mixed())

  function save(patch) {
    if (forAll) {
      house = { ...house, ...patch }; keep('ath.seasons.house', JSON.stringify(house))
      clearTimeout(sending)
      sending = setTimeout(() => A.api.put(`${API}/house`, house).catch(() => A.toast(tr("Les choix n'ont pas pu être enregistrés."), 'error', 6000)), 350)
    } else { mine = { ...mine, ...patch }; A.prefs.set('choice', JSON.stringify(mine)) }
    apply(); top()
  }
  const setFeast = (f, patch) => {
    if (f.own) return save({ own: (store().own ?? []).map(o => (o.id === f.id ? { ...o, ...patch } : o)) })
    const was = store().feasts?.[f.id] ?? { on: f.shown, ...(f.set && { b: f.before, a: f.after }) }
    save({ feasts: { ...store().feasts, [f.id]: { ...was, ...patch } } })
  }
  const pin = id => save({ now: id, ...(id !== 'calendar' && { on: true }) })

  // ------------------------------------------------ parts
  const toggle = (label, on, change, note) => h('label', { class: 'fp-switch' }, h('input', { type: 'checkbox', role: 'switch', checked: on, onchange: e => change(e.target.checked) }), h('i'), h('span', null, label, note && h('small', null, note)))
  const choose = (label, options, value, change) => h('div', { class: 'fp-choose' }, h('span', { class: 'label' }, label), h('div', { class: 'segments', role: 'tablist' }, options.map(([v, name]) => h('button', {
    type: 'button', role: 'tab', 'aria-selected': String(v === value),
    onclick: e => { for (const b of e.currentTarget.parentElement.children) b.setAttribute('aria-selected', String(b === e.currentTarget)); change(v) },
  }, name))))
  const picture = (scene, size) => h('img', { src: art(scene), alt: '', width: size, height: size, loading: 'lazy', decoding: 'async', draggable: false })

  const nowBox = h('section', { class: 'surface fp-now' }), aheadBox = h('section', { class: 'fp-ahead' })
  function top() {
    if (gone) return
    const c = choice(), n = day(), list = arrange(c).list, now = current({ ...c, on: true }, n), next = ahead(list, n).filter(x => x.from > n)
    const words = !c.on ? tr('Les décorations sont coupées.') : !now ? (next[0] ? tr('Prochaine : {name}, {date}.', { name: tr(next[0].f.name), date: when(next[0].from) }) : tr('Aucune fête à venir.'))
      : now.pinned ? tr("Mise à la main : elle reste jusqu'à ce que vous l'enleviez.") : now.from === now.to ? when(now.from) : when(now.from, now.to)
    nowBox.replaceChildren(
      now ? h('div', { class: 'fp-scene', 'data-off': c.on ? null : '' }, picture(now.scene, 200)) : h('div', { class: 'fp-scene fp-none', svg: 'calendar-heart' }),
      h('div', { class: 'fp-words' },
        h('p', { class: 'fp-kicker' }, tr('En ce moment')),
        h('h2', null, now ? tr(now.f.name) : tr('Rien en ce moment')),
        h('p', { class: 'fp-p' }, words),
        h('div', { class: 'fp-line' },
          toggle(tr('Montrer les décorations'), c.on, on => save({ on })),
          now?.pinned && c.on && h('button', { type: 'button', class: 'btn btn-ghost', svg: 'calendar-days', onclick: () => { pin('calendar'); feasts() } }, tr('Revenir au calendrier')))))
    aheadBox.replaceChildren(...(next.length ? [h('h2', { class: 'sect-title' }, tr('À venir')), h('div', { class: 'fp-row' }, next.slice(0, 9).map(x => h('div', { class: 'fp-next' }, picture(sceneOf(x.f, x.from, x.from, 20), 88), h('b', null, tr(x.f.name)), h('span', null, when(x.from, x.to)))))] : []))
  }

  const showsBox = h('section', { class: 'surface fp-box' })
  function shows() {
    const c = choice()
    showsBox.replaceChildren(
      h('h2', { svg: 'wand-sparkles' }, tr('Ce qui se voit')),
      h('div', { class: 'fp-shows' },
        choose(tr('Ce qui tombe'), [['none', tr('Rien')], ['calm', tr('Un peu')], ['normal', tr('Normal')], ['lots', tr('Beaucoup')]], c.fall, fall => save({ fall })),
        toggle(tr('Des petits tas sur les couvertures et les cadres'), c.piles, piles => save({ piles }), tr('Neige, feuilles, confettis… Un passage de la souris les secoue.')),
        toggle(tr('Une guirlande sous la barre'), c.string, string => save({ string })),
        toggle(tr('Un chapeau pour le hibou du logo'), c.hat, hat => save({ hat })),
        toggle(tr('Un mot à la première visite'), c.hello, hello => save({ hello })),
        toggle(tr('Une petite scène dans le coin'), c.friend, friend => { save({ friend }); shows() }, tr("Elle s'efface quand la souris approche ou que la page défile.")),
        c.friend && choose(tr('Taille de la scène'), [['s', tr('Petite')], ['m', tr('Moyenne')], ['l', tr('Grande')]], c.size, size => save({ size })),
        c.friend && choose(tr('Coin'), document.documentElement.dir === 'rtl' ? [['end', tr('À gauche')], ['start', tr('À droite')]] : [['start', tr('À gauche')], ['end', tr('À droite')]], c.side, side => save({ side }))),
      h('p', { class: 'fp-p' }, tr("Aucun son, et rien dans les lecteurs. Un appareil lent ou presque déchargé en montre moins, de lui-même.")))
  }

  /** The next time it comes, or the one that is on. */
  const coming = f => { const n = day(), y = dateOf(n).getUTCFullYear(); for (const q of [y - 1, y, y + 1, y + 2]) for (const [s, e] of f.days(q)) if (e + f.after >= n) return [s, e] }
  function card(f) {
    const c = choice(), d = coming(f), pinned = c.now === f.id, box = h('article', { class: 'fp-feast surface', 'data-off': f.shown || pinned ? null : '', 'data-now': pinned ? '' : null })
    const redo = id => { const x = arrange(choice()).list.find(q => q.id === id); if (x) box.replaceWith(card(x)) }
    const number = (label, key, value) => h('label', { class: 'fp-days' }, h('span', null, label), h('input', { type: 'number', class: 'input', min: 0, max: 90, value, inputMode: 'numeric', onchange: e => {
      const v = Math.max(0, Math.min(90, Math.round(+e.target.value) || 0)); setFeast(f, { on: true, b: f.before, a: f.after, [key]: v }); redo(f.id)
    } }))
    box.append(
      h('div', { class: 'fp-art' }, picture(sceneOf(f, 0, null), 112)),
      h('div', { class: 'fp-text' },
        h('div', { class: 'fp-head' }, h('h3', null, tr(f.name)),
          h('label', { class: 'fp-switch' }, h('input', { type: 'checkbox', role: 'switch', checked: f.shown, 'aria-label': tr(f.name), onchange: e => { setFeast(f, { on: e.target.checked }); redo(f.id) } }), h('i'))),
        h('p', { class: 'fp-p' }, d ? when(d[0], d[1], dateOf(d[0]).getUTCFullYear() !== dateOf(day()).getUTCFullYear()) : tr('Date pas encore connue')),
        f.shown && !f.season && h('div', { class: 'fp-around' }, number(tr('Jours avant'), 'b', f.before), number(tr('Jours après'), 'a', f.after)),
        f.shown && !f.season && d && (f.before || f.after) ? h('p', { class: 'fp-p fp-span', svg: 'calendar-days' }, tr("À l'écran : {dates}", { dates: when(d[0] - f.before, d[1] + f.after) })) : null,
        h('div', { class: 'fp-line' },
          h('button', { type: 'button', class: `btn ${pinned ? 'btn-primary' : 'btn-ghost'}`, svg: pinned ? 'x' : 'sparkles', onclick: () => { pin(pinned ? 'calendar' : f.id); feasts() } }, tr(pinned ? 'Enlever' : 'Mettre maintenant')),
          f.own && h('button', { type: 'button', class: 'btn btn-ghost btn-icon', svg: 'trash-2', title: tr('Supprimer cette date'), 'aria-label': tr('Supprimer cette date'), onclick: () => { save({ own: (store().own ?? []).filter(o => o.id !== f.id), ...(c.now === f.id && { now: 'calendar' }) }); feasts() } }))))
    return box
  }
  const feastsBox = h('div', { class: 'fp-feasts' })
  function feasts() {
    const c = choice(), { list } = arrange(c), mineOnly = forAll ? list : list.filter(f => !f.own || (mine.own ?? []).some(o => o.id === f.id))
    const group = (title, note, items, tail) => (items.length || tail) && h('section', null, h('h2', { class: 'sect-title' }, title), note && h('p', { class: 'fp-p' }, note), h('div', { class: 'fp-grid' }, items.map(f => [coming(f)?.[0] ?? 9e9, f]).sort((a, b) => a[0] - b[0]).map(x => card(x[1]))), tail)
    feastsBox.replaceChildren(
      h('div', { class: 'fp-place' }, h('label', null, h('span', { class: 'label' }, tr('Votre pays')), h('select', { class: 'input', onchange: e => { save({ place: e.target.value }); feasts() } },
        h('option', { value: 'auto', selected: !PLACES[c.place] }, tr("Celui de l'horloge : {place}", { place: tr(PLACES[placeHere()]) })), Object.entries(PLACES).map(([k, name]) => h('option', { value: k, selected: c.place === k }, tr(name)))))),
      ...[
        group(tr('Vos fêtes'), tr('Celles de votre pays et celles que vous avez réglées. Quand deux tombent en même temps, le jour même passe avant les jours autour.'), mineOnly.filter(f => !f.own && !f.season && (f.home || f.set))),
        group(tr('Vos dates'), tr('Un anniversaire, une rencontre, la sortie du prochain tome : elles reviennent chaque année.'), mineOnly.filter(f => f.own), own()),
        group(tr('Ailleurs dans le monde'), tr("Saluées le jour même, quand aucune des vôtres n'est en cours. Réglez-en une et elle devient vôtre."), mineOnly.filter(f => !f.own && !f.season && !f.only && !f.home && !f.set),
          h('div', { class: 'fp-world' }, toggle(tr("Saluer les fêtes d'ailleurs"), c.world, world => { save({ world }); feasts() }))),
        group(tr('Saisons'), tr('Longues et discrètes : elles laissent la place à toutes les fêtes.'), mineOnly.filter(f => f.season)),
        group(tr("Fêtes d'autres pays"), null, mineOnly.filter(f => f.only && !f.home && !f.set)),
      ].filter(Boolean))
  }
  function own() {
    const mineNow = store().own ?? []
    if (mineNow.length >= 12) return null
    const name = h('input', { class: 'input', maxLength: 40, placeholder: tr("Anniversaire d'Emma"), required: true }), date = h('input', { type: 'date', class: 'input', required: true })
    const look = h('select', { class: 'input' }, OWN_LOOKS.map(k => h('option', { value: k }, tr(LOOK_NAMES[k]))))
    const field = (label, x) => h('label', { class: 'fp-field' }, h('span', { class: 'label' }, label), x)
    return h('form', { class: 'surface fp-add', onsubmit: e => {
      e.preventDefault()
      const [, m, d] = date.value.split('-').map(Number)
      if (!name.value.trim() || !m) return
      save({ own: [...mineNow, { id: `own-${Date.now().toString(36)}`, name: name.value.trim(), m, d, look: look.value, b: 0, a: 0 }] }); feasts()
    } }, field(tr('Nom'), name), field(tr('Date'), date), field(tr('Décor'), look), h('button', { class: 'btn btn-primary', svg: 'plus' }, tr('Ajouter')))
  }

  function draw() {
    if (gone) return
    const locked = !!house.locked && !admin()
    top()
    if (!locked) { shows(); feasts() }
    root.replaceChildren(
      h('header', { class: 'fp-top' }, h('div', null, h('h1', { class: 'page-title' }, tr('Fêtes')), h('p', { class: 'fp-lead' }, tr("Les fêtes et les saisons s'invitent dans Athenaeum, sans bruit : un peu de neige sur les couvertures, une guirlande, un hibou dans le coin."))),
        admin() && h('div', { class: 'segments', role: 'tablist' }, [[false, 'Pour moi', 'user'], [true, 'Pour tout le monde', 'users']].map(([v, name, icon]) => h('button', { type: 'button', role: 'tab', 'aria-selected': String(forAll === v), svg: icon, onclick: () => { forAll = v; draw() } }, tr(name))))),
      ...(forAll ? [h('section', { class: 'surface fp-box' }, h('p', { class: 'fp-p' }, tr("Ce que chacun voit tant qu'il n'a rien choisi lui-même. Vos propres choix, eux, restent dans « Pour moi ».")),
        toggle(tr('Chacun peut choisir ses fêtes'), !house.locked, v => save({ locked: !v }), tr('Sinon, chacun peut seulement couper les décorations.')))] : []),
      locked ? h('p', { class: 'fp-p' }, tr("L'administrateur choisit les fêtes de ce serveur. Vous pouvez les couper pour vous.")) : '',
      nowBox, aheadBox, ...(locked ? [] : [showsBox, feastsBox,
        h('div', { class: 'fp-line' }, h('button', { type: 'button', class: 'btn btn-ghost', svg: 'rotate-ccw', onclick: () => {
          if (forAll) { house = {}; save({}) } else { mine = {}; save({}) }
          draw(); A.toast(tr('Tout est comme au départ.'), 'ok')
        } }, tr('Tout remettre comme au départ')))]))
  }
  draw()
  const again = () => setTimeout(draw, 50)
  for (const e of ['ath:lang', 'ath:seasons']) window.addEventListener(e, again)
  void refreshHouse()
  return () => { gone = true; for (const e of ['ath:lang', 'ath:seasons']) window.removeEventListener(e, again); root.remove() }
}

function register() {
  A.pages.register('me', { title: tr('Fêtes'), icon: ICONS['party-popper'], menu: true, configures: ID, render: page })
}
register()
window.addEventListener('ath:lang', () => setTimeout(register, 0))
