// ================================================================== windows: a new one, "add to a collection", and changing one

/** What the page of a collection opens by itself, right after it was made. */
let ask = null
const takeAsk = id => { const a = ask?.id === id ? ask.tab : null; ask = null; return a }

const field = (name, el, help) => h('label.co-field', h('span.label', name), el, help && h('small', help))
const toggle = (name, on, run, help) => h('label.co-toggle', h('input', { type: 'checkbox', checked: on, onchange: e => run(e.target.checked) }), h('span', name, help && h('small', help)))
const thumb = (key, kind) => h('span.co-thumb', { class: square(kind) ? 'co-sq' : '' }, key ? h('img', { src: picture(key, 200), alt: '', loading: 'lazy' }) : icon(KINDS[kind]?.icon ?? 'collection'))
const tabs = (list, on, run) => h('div.segments', { role: 'tablist' }, list.map(([id, i, name]) => h('button', { type: 'button', role: 'tab', 'aria-selected': String(id === on), onclick: () => run(id) }, icon(i), name)))
const debounce = (f, ms) => { let t; const g = (...a) => { clearTimeout(t); t = setTimeout(() => { t = null; f(...a) }, ms); g.now = () => { if (t) { clearTimeout(t); t = null; f(...a) } } }; g.now = () => {}; return g }

const kindChoice = (on, run) => h('div.co-kinds', [
  ['read', ['book-text', 'headphones', 'layers'], 'Livres, livres audio, BD et mangas', 'Tous ensemble, chaque saga dans sa section.'],
  ['listen', ['mic'], 'Podcasts et émissions', 'Les derniers épisodes d\'abord.'],
].map(([k, icons, name, text]) => h('button.choice', { type: 'button', class: on === k ? 'choice-on' : '', 'aria-pressed': String(on === k), onclick: () => run(k) }, h('span.co-icons', icons.map(icon)), h('b', tr(name)), h('small', tr(text)))))

function openCreate(kind, { add, name = '', done, filter } = {}) {
  let personal = false
  void all().then(x => {
    A.ui.dialog({
      title: tr(filter ? 'Garder ce filtre' : 'Nouvelle collection'),
      render: (el, close) => {
        const input = h('input.input', { value: name, maxlength: 120, placeholder: tr(kind === 'listen' ? 'Les soirs d\'hiver' : 'L\'univers des dragons') })
        const make = async () => {
          if (!input.value.trim()) { input.focus(); return }
          const r = await doing(() => A.api.post(API, { kind, name: input.value.trim(), personal, add, rules: filter && { on: true, filter: filter.query } }))
          if (!r) return
          close(); changed()
          if (add) { A.toast(tr('Ajouté à « {name} ».', { name: input.value.trim() }), 'ok'); done?.(r.id) } else if (filter) { pin(r.id, true); A.navigate(`/p/collections/c/${r.id}`) } else { ask = { id: r.id, tab: 'contents' }; A.navigate(`/p/collections/c/${r.id}`) }
        }
        const draw = () => el.replaceChildren(h('form.co-form', { onsubmit: e => { e.preventDefault(); void make() } },
          field(tr('Nom'), input),
          filter && h('p.co-dim', filter.text || filter.query, h('br'), tr('Ce qui répondra à ce filtre plus tard entrera tout seul. « Pas commencés » et « Terminés » sont ceux de la personne qui regarde.')),
          !add && !filter && h('div', h('span.label', tr('Ce qu\'elle réunit')), kindChoice(kind, k => { kind = k; draw() }), h('small.co-dim', tr('Les podcasts ne se mélangent pas aux livres : leur page est faite autrement.'))),
          x.share && toggle(tr('Pour moi seul'), personal, v => { personal = v }, tr('Les autres ne la voient pas.')),
          h('div.co-foot', h('button.btn.btn-primary', { type: 'submit' }, icon('plus'), tr('Créer')))))
        draw(); input.focus(); input.select()
      },
    })
  })
}

// ------------------------------------------------------------------ from the "⋮" of a series or a book

function openAdd(d) {
  const item = d.type === 'item', kind = d.kind === 'podcast' ? 'listen' : 'read', one = item && !d.alone
  let what = item ? { type: 'book', id: d.card.id } : { type: 'series', id: d.id }
  const title = () => (what.type === 'series' ? (item ? d.seriesName : d.name) : d.card?.title ?? d.seriesName ?? d.name)
  A.ui.dialog({
    title: tr('Ajouter à une collection'),
    onClose: () => changed(),
    render: el => {
      const draw = async () => {
        const [x, list] = await Promise.all([all(), doing(() => A.api.get(`${API}/of/${what.type}/${what.id}${what.type === 'book' ? `?series=${d.card.seriesId}` : ''}`))])
        if (!list) return
        const mine = list.filter(v => v.card.kind === kind && v.card.edits)
        el.replaceChildren(h('div.co-add',
          one && tabs([['book', KINDS[d.kind].icon, tr(d.kind === 'podcast' ? 'Cet épisode' : 'Ce tome')], ['series', 'collection', tr(d.kind === 'podcast' ? 'Toute l\'émission' : 'Toute la série')]], what.type, t => { what = { type: t, id: t === 'series' ? d.card.seriesId : d.card.id }; void draw() }),
          h('p.co-dim', title()),
          x.create && h('button.co-line.co-new', { type: 'button', onclick: () => openCreate(kind, { add: [what], name: d.saga ?? (what.type === 'series' ? title() : ''), done: draw }) }, h('span.co-thumb', icon('plus')), h('b', tr('Nouvelle collection…'))),
          mine.map(v => h('button.co-line', { type: 'button', 'aria-pressed': String(v.has), disabled: v.whole && one, onclick: async () => {
            const r = await doing(() => A.api.post(`${API}/${v.card.id}/contents`, v.has ? { remove: [what] } : { add: [what] }))
            if (r) { A.toast(tr(v.has ? 'Retiré de « {name} ».' : 'Ajouté à « {name} ».', { name: v.card.name }), 'ok'); void draw() }
          } }, h('span.co-thumb', { class: kind === 'listen' ? 'co-sq' : '' }, (v.card.cover.url ?? v.card.cover.key ?? v.card.cover.keys?.[0]) ? h('img', { src: v.card.cover.url ?? picture(v.card.cover.key ?? v.card.cover.keys[0], 200), alt: '' }) : icon('collection')),
          h('span.co-grow', h('b', v.card.name), h('small', [years(v.card), ...counted(v.card)].filter(Boolean).join(' · ') || tr('Vide'), v.has && v.whole && one ? ` · ${tr(d.kind === 'podcast' ? 'Toute l\'émission' : 'Toute la série')}` : v.has && !v.byHand && !v.whole ? ` · ${tr('entré tout seul')}` : '')), h('span.co-tick', { class: v.has ? 'on' : '' }, v.has && icon('check')))),
          mine.length === 0 && h('p.co-dim', tr('Aucune collection pour l\'instant.'))))
      }
      void draw()
    },
  })
}

// ------------------------------------------------------------------ what was chosen in a list

function openChosen(chosen) {
  const add = [...chosen.series.map(id => ({ type: 'series', id }))]
  A.ui.dialog({
    title: tr('Ajouter à une collection'),
    render: (el, close) => {
      const over = () => { close(); chosen.close(); changed() }
      void all().then(x => {
        const mine = x.collections.filter(c => c.edits)
        el.replaceChildren(h('div.co-add', h('p.co-dim', many(add.length, '{n} titre choisi', '{n} titres choisis')),
          x.create && h('button.co-line.co-new', { type: 'button', onclick: () => openCreate('read', { add, done: over }) }, h('span.co-thumb', icon('plus')), h('b', tr('Nouvelle collection…'))),
          mine.map(c => h('button.co-line', { type: 'button', onclick: async () => {
            const r = await doing(() => A.api.post(`${API}/${c.id}/contents`, { add }))
            if (r) { A.toast(tr(r.refused ? 'Les podcasts ont leurs propres collections : ils ne vont pas avec les livres.' : 'Ajouté à « {name} ».', { name: c.name }), r.refused ? 'error' : 'ok'); over() }
          } }, h('span.co-thumb', { class: c.kind === 'listen' ? 'co-sq' : '' }, (c.cover.url ?? c.cover.key ?? c.cover.keys?.[0]) ? h('img', { src: c.cover.url ?? picture(c.cover.key ?? c.cover.keys[0], 200), alt: '' }) : icon('collection')),
          h('span.co-grow', h('b', c.name), h('small', counted(c).join(' · ') || tr('Vide'))))),
          mine.length === 0 && !x.create && h('p.co-dim', tr('Aucune collection pour l\'instant.'))))
      })
    },
  })
}

// ------------------------------------------------------------------ to whom one of one's own is shown

function people(e, save) {
  const row = h('div.co-row'), box = h('div.co-field', h('span.label', tr('La montrer à')), row, h('small', tr('Chacun n\'y voit que ce qu\'il a le droit d\'ouvrir.')))
  void A.api.get(`${API}/people`).then(list => {
    if (!list.length) { box.remove(); return }
    const draw = () => row.replaceChildren(...list.map(p => h('button.chip', { type: 'button', class: e.with.includes(p.id) ? 'chip-accent' : '', 'aria-pressed': String(e.with.includes(p.id)), onclick: () => { e.with = e.with.includes(p.id) ? e.with.filter(v => v !== p.id) : [...e.with, p.id]; void save({ with: e.with }); draw() } }, e.with.includes(p.id) && icon('check'), p.name)))
    draw()
  }).catch(() => box.remove())
  return box
}

// ------------------------------------------------------------------ changing one

const COMMON = new Set('collection collections univers universe universo universum saga sagas serie series trilogie trilogy the les des une and und von der die das los las del della degli and with avec pour livres livre books book complete integrale monde world tous all'.split(' '))
/** The words of a name that say something: "Aliens et Predator" gives "Alien" and "Predator". */
const telling = name => [...new Set(name.split(/[^\p{L}\p{N}]+/u).filter(w => w.length > 2 && !COMMON.has(w.normalize('NFD').replace(/[\u0300-\u036f]/g, '').toLowerCase())).map(w => (w.length > 4 ? w.replace(/s$/i, '') : w)))].slice(0, 5)

function openEdit(id, tab = 'about') {
  let x = null, dirty = false, box = null
  const load = async () => { x = await A.api.get(`${API}/${id}`) }
  const save = async body => { dirty = true; const ok = await doing(async () => { await A.api.put(`${API}/${id}`, body); return true }); if (ok) say(); return ok }
  const contents = async body => { dirty = true; const r = await doing(() => A.api.post(`${API}/${id}/contents`, body)); if (r) { if (r.refused && body.add) A.toast(tr('Les podcasts ont leurs propres collections : ils ne vont pas avec les livres.'), 'error', 4500); await load(); say() } return r }
  const said = h('span.co-dim'); let hush
  const say = () => { said.textContent = tr('Enregistré.'); clearTimeout(hush); hush = setTimeout(() => { said.textContent = '' }, 2000) }
  const late = []
  void doing(async () => {
    await load()
    const w = A.ui.dialog({
      title: x.card.name, wide: true,
      onClose: () => { late.forEach(f => f.now()); setTimeout(() => { if (dirty) changed() }, late.length ? 350 : 0) },
      foot: (el, close) => el.append(said, button(tr('Terminé'), 'check', close, 'btn-primary')),
      render: (el, close) => { box = h('div.co-edit'); el.append(box); draw(close) },
    })
    return w
  })
  const draw = close => {
    const panel = h('div.co-panel')
    box.replaceChildren(tabs([['about', 'type', tr('Présentation')], ['contents', 'collection', tr('Contenu')], ['rules', 'sparkles', tr('Remplissage automatique')], ['pictures', 'image', tr('Images')]], tab, t => { tab = t; late.forEach(f => f.now()); draw(close) }), panel)
    ;({ about, contents: inside, rules, pictures })[tab](panel, close)
  }
  const listen = () => x.card.kind === 'listen'

  // ---------------------------------------------------------------- name, text, order
  function about(el, close) {
    const e = x.edit, keep = debounce(b => { Object.assign(x, b.text != null ? { text: b.text } : {}); if (b.name) x.card.name = b.name; void save(b) }, 500); late.push(keep)
    const select = (value, list, run) => h('select.input', { onchange: v => run(v.target.value) }, list.map(([k, n]) => h('option', { value: k, selected: k === value }, tr(n))))
    el.replaceChildren(h('div.co-cols',
      h('div.co-form',
        field(tr('Nom'), h('input.input', { value: x.card.name, maxlength: 120, oninput: v => { if (v.target.value.trim()) keep({ name: v.target.value }) } })),
        field(tr('Description'), h('textarea.input', { rows: 7, value: x.text ?? '', maxlength: 4000, oninput: v => keep({ text: v.target.value }) }))),
      h('div.co-form',
        field(tr('Dans l\'ordre'), select(e.order, listen() ? [['year', 'Du dernier épisode'], ['name', 'Des noms'], ['added', 'De leur arrivée sur le serveur'], ['hand', 'De la liste, comme je l\'ai rangée']] : [['year', 'Des années de parution'], ['name', 'Des noms'], ['added', 'De leur arrivée sur le serveur'], ['hand', 'De la liste, comme je l\'ai rangée']], v => { e.order = v; void save({ order: v }) })),
        !listen() && field(tr('Les sagas'), select(e.sagas, [['auto', 'Au mieux, selon leur nombre'], ['rows', 'Une section pour chacune'], ['covers', 'Une couverture pour chacune']], v => { e.sagas = v; void save({ sagas: v }) })),
        h('div', { style: { height: '.25rem' } }),
        toggle(tr('Sur la page d\'accueil'), e.home, v => { e.home = v; void save({ home: v }) }),
        known?.adult && toggle(tr('Réservée aux comptes 18+'), e.adult, v => { e.adult = v; void save({ adult: v }) }, tr('Sans cela, chacun la voit sans les contenus auxquels il n\'a pas droit.')),
        known?.share && toggle(tr('Pour moi seul'), e.personal, v => { e.personal = v; void save({ personal: v }); about(el, close) }, tr('Les autres ne la voient pas.')),
        e.personal && known?.show && people(e, save),
        e.folders.length > 0 && h('p.co-dim.co-from', icon('folder'), tr('Faite d\'après un dossier : {folder}. Ses séries y entrent et en sortent toutes seules.', { folder: e.folders.map(f => f.folder).join(', ') })),
        h('div.co-foot', button(tr(e.folders.length ? 'Ne plus en faire une collection' : 'Supprimer la collection'), 'trash-2', async () => {
          if (!await A.ui.confirm(e.folders.length
            ? { title: tr('Ne plus en faire une collection'), text: tr('« {name} » n\'est plus parmi les collections. Rien n\'est supprimé, et la page des collections permet de la remettre.', { name: x.card.name }), yes: tr('Écarter'), danger: true }
            : { title: tr('Supprimer la collection'), text: tr('« {name} » disparaît. Les livres et les épisodes restent dans leurs bibliothèques.', { name: x.card.name }), yes: tr('Supprimer'), danger: true })) return
          if (await doing(async () => { await A.api.del(`${API}/${id}`); return true })) { late.length = 0; dirty = false; close(); changed(); A.navigate('/p/collections/all') }
        }, 'btn-danger')))))
  }

  // ---------------------------------------------------------------- what is in it
  function inside(el) {
    const e = x.edit, input = h('input.input', { type: 'search', placeholder: tr('Un titre, une saga, un auteur…'), 'aria-label': tr('Chercher dans les bibliothèques') })
    const found = h('div.co-list'), here = h('div.co-list')
    const has = () => new Set([...e2().members.hand, ...e2().members.found, ...e2().members.folders].map(m => `${m.type}${m.id}`))
    const e2 = () => x.edit
    const line = (m, act, more) => h('div.co-line', { 'data-key': `${m.type}:${m.id}` }, thumb(m.cover, m.kind), h('span.co-grow', h('b', m.title), h('small', [m.authors?.split(',')[0], m.year, m.count > 1 ? many(m.count, m.kind === 'podcast' ? '{n} épisode' : '{n} tome', m.kind === 'podcast' ? '{n} épisodes' : '{n} tomes') : null, m.where].filter(Boolean).join(' · '))), more, act)
    const act = (i, name, run, more = {}) => h('button.btn.btn-icon.co-act', { type: 'button', title: name, 'aria-label': name, onclick: run, ...more }, icon(i))
    let last = []
    const results = () => {
      const now = has()
      const some = last.filter(m => !now.has(`${m.type}${m.id}`) && !now.has(`series${m.of}`))
      found.replaceChildren(...(some.length ? [
        some.length > 1 && h('div.co-listhead', h('span', input.value.trim() ? tr('Trouvés') : tr('D\'après le nom')), button(tr('Tout ajouter'), 'list-plus', async () => { await contents({ add: some.map(m => ({ type: m.type, id: m.id })) }); results(); mine() }, 'btn-ghost.co-small')),
        ...some.map(m => line(m, act('plus', tr('Ajouter'), async () => { await contents({ add: [{ type: m.type, id: m.id }] }); results(); mine() }))),
      ].filter(Boolean) : [h('p.co-dim.co-pad', input.value.trim() ? (last.length ? tr('Tout y est déjà.') : tr('Aucun résultat.')) : tr('Cherchez dans toutes les bibliothèques à la fois.'))]))
    }
    const search = debounce(async () => {
      const q = input.value.trim(), asks = q ? [q] : telling(x.card.name)
      const got = new Map()
      for (const a of asks) {
        if (a.length < 2) continue
        const r = await doing(() => A.api.get(`api/search?q=${encodeURIComponent(a)}&limit=30`))
        if (q !== input.value.trim()) return
        for (const s of r?.series ?? []) if ((s.kind === 'podcast') === listen()) got.set(`series${s.card.id}`, { type: 'series', id: s.card.id, title: s.card.only?.title ?? s.card.name, authors: s.card.authors, year: s.card.year, cover: s.card.cover, kind: s.kind, count: s.card.itemCount, where: s.libraryName })
        const whole = new Set((r?.series ?? []).filter(s => s.card.itemCount === 1).map(s => s.card.id))
        for (const i of r?.items ?? []) if ((i.kind === 'podcast') === listen() && !whole.has(i.card.seriesId)) got.set(`book${i.card.id}`, { type: 'book', id: i.card.id, of: i.card.seriesId, title: i.card.title ?? i.card.fileName, authors: i.seriesName, year: i.card.year, cover: i.card.cover, kind: i.kind, count: 1 })
      }
      last = [...got.values()]; results()
    }, 250)
    input.oninput = () => search()
    const mine = () => {
      const m = x.edit.members, keys = m.hand.map(v => ({ type: v.type, id: v.id }))
      const shift = async (from, to) => { if (to < 0 || to >= keys.length) return; keys.splice(to, 0, keys.splice(from, 1)[0]); x.edit.order = 'hand'; await contents({ order: keys }); mine() }
      const rows = m.hand.map((v, n) => {
        const row = line(v, act('x', tr('Retirer'), async () => { await contents({ remove: [{ type: v.type, id: v.id }] }); results(); mine() }), h('span.co-shift', act('arrow-up', tr('Monter'), () => shift(n, n - 1), { disabled: n === 0 }), act('arrow-down', tr('Descendre'), () => shift(n, n + 1), { disabled: n === keys.length - 1 })))
        row.draggable = true
        row.ondragstart = ev => { ev.dataTransfer.setData('text/plain', String(n)); ev.dataTransfer.effectAllowed = 'move'; row.classList.add('co-drag') }
        row.ondragend = () => row.classList.remove('co-drag')
        row.ondragover = ev => { ev.preventDefault(); row.classList.add('co-over') }
        row.ondragleave = () => row.classList.remove('co-over')
        row.ondrop = ev => { ev.preventDefault(); row.classList.remove('co-over'); const from = Number(ev.dataTransfer.getData('text/plain')); if (from !== n) void shift(from, n) }
        return row
      })
      here.replaceChildren(...rows,
        ...(m.found.length ? [h('div.co-listhead', h('span', icon('sparkles'), tr('Entrés tout seuls'), h('small', num(m.found.length)))), ...m.found.map(v => line(v, act('x', tr('Laisser dehors'), async () => { await contents({ remove: [{ type: v.type, id: v.id }] }); mine() })))] : []),
        ...(m.folders.length ? [h('div.co-listhead', h('span', icon('folder'), tr('Venus de son dossier'), h('small', num(m.folders.length)))), ...m.folders.map(v => line(v, act('x', tr('Laisser dehors'), async () => { await contents({ remove: [{ type: v.type, id: v.id }] }); mine() })))] : []),
        ...(rows.length + m.found.length + m.folders.length ? [] : [h('p.co-dim.co-pad', tr('Rien pour l\'instant.'))]))
    }
    el.replaceChildren(h('div.co-cols',
      h('div', h('h3', tr('Ajouter')), h('div.find', icon('search'), input), found),
      h('div', h('h3', tr('Dans la collection')), here)))
    mine(); search(); search.now()
    if (matchMedia('(pointer: fine)').matches) input.focus()
  }

  // ---------------------------------------------------------------- what comes in by itself
  function rules(el, close) {
    const r = { on: false, words: [], people: [], genres: [], kinds: [], libraries: [], from: null, to: null, filter: null, ...x.edit.rules }
    const seen = h('div.co-try')
    let turn = 0
    const look = debounce(async () => {
      const mine = ++turn
      const empty = !r.filter && !r.words.length && !r.people.length && !r.genres.length && !r.from && !r.to
      if (empty) { seen.replaceChildren(h('p.co-dim', tr('Remplissez au moins une ligne : des mots, un auteur, un genre ou des années.'))); return }
      const t = await doing(() => A.api.post(`${API}/try`, { kind: x.card.kind, rules: r }))
      if (!t || mine !== turn) return
      const strip = h('div')
      seen.replaceChildren(h('p', h('b', t.total ? counted({ kind: x.card.kind, counts: t.counts }).join(' · ') : tr('Rien ne correspond aujourd\'hui.')), years(t) && h('span.co-dim', ` ${years(t)}`)), strip)
      if (t.cards.length) A.ui.row(strip, { inside: true, cards: t.cards.map(k => (k.item ? { ...volume(k), item: { ...k.item, saga: null } } : k)) })
    }, 350)
    const keep = debounce(async () => { x.edit.rules = r; if (await save({ rules: r })) { await load() } }, 500); late.push(keep)
    const touch = () => { if (!r.on) { r.on = true; on.querySelector('input').checked = true } look(); keep() }
    const on = toggle(tr('Remplir toute seule'), r.on, v => { r.on = v; look(); keep() }, tr('Ce qui arrive plus tard dans les bibliothèques entre aussi, et les années de la collection suivent.'))
    const words = (name, key, place, help, propose) => {
      const input = h('input', { placeholder: place, 'aria-label': name }), row = h('div.input.co-words')
      const put = v => { v = v.trim().replace(/,$/, ''); if (v && !r[key].some(w => w.toLowerCase() === v.toLowerCase())) { r[key].push(v); touch() } input.value = ''; draw() }
      const draw = () => { row.replaceChildren(...r[key].map(w => h('span.chip.chip-accent', w, h('button', { type: 'button', 'aria-label': tr('Retirer'), onclick: () => { r[key] = r[key].filter(v => v !== w); touch(); draw() } }, icon('x')))), input); input.placeholder = r[key].length ? '' : place; more?.replaceChildren(...propose.filter(w => !r[key].some(v => v.toLowerCase() === w.toLowerCase())).map(w => h('button.chip', { type: 'button', onclick: () => put(w) }, icon('plus'), w))) }
      const more = propose?.length ? h('div.co-row') : null
      input.onkeydown = e => { if (e.key === 'Enter' || e.key === ',') { e.preventDefault(); put(input.value) } else if (e.key === 'Backspace' && !input.value && r[key].length) { r[key].pop(); touch(); draw() } }
      input.onblur = () => { if (input.value.trim()) put(input.value) }
      row.onclick = () => input.focus()
      draw()
      return h('div.co-field', h('span.label', name), row, more, help && h('small', help))
    }
    const year = (key, name) => h('input.input', { type: 'number', min: 1, max: 2999, value: r[key] ?? '', placeholder: name, 'aria-label': name, oninput: e => { r[key] = Number(e.target.value) || null; touch() } })
    const libs = h('div.co-row')
    void A.api.get('api/libraries').then(list => {
      const fit = list.map(l => l.library).filter(l => (l.kind === 'podcast') === listen())
      const draw = () => libs.replaceChildren(h('button.chip', { type: 'button', class: r.libraries.length ? '' : 'chip-accent', onclick: () => { r.libraries = []; touch(); draw() } }, tr('Toutes')),
        ...fit.map(l => h('button.chip', { type: 'button', class: r.libraries.includes(l.id) ? 'chip-accent' : '', onclick: () => { r.libraries = r.libraries.includes(l.id) ? r.libraries.filter(v => v !== l.id) : [...r.libraries, l.id]; touch(); draw() } }, icon(KINDS[l.kind].icon), l.name)))
      draw()
    }).catch(() => {})
    const kept = h('div.co-field', h('span.label', tr('Le filtre')), h('div.co-row', h('span.chip.chip-accent', A.filters.describe?.(r.filter ?? '') || r.filter, h('button', { type: 'button', 'aria-label': tr('Retirer'), onclick: () => { r.filter = null; kept.remove(); look(); keep() } }, icon('x'))),
      h('button.chip', { type: 'button', onclick: () => { late.forEach(f => f.now()); close(); A.navigate(`/books?${r.filter}`) } }, icon('search'), tr('Voir dans Explorer'))))
    const out = h('div.co-list')
    const drawOut = () => out.replaceChildren(...(x.edit.left.length ? [h('div.co-listhead', h('span', icon('ban'), tr('Laissés dehors'))), ...x.edit.left.map(m => h('div.co-line', thumb(m.cover, m.kind), h('span.co-grow', h('b', m.title), m.authors && h('small', m.authors.split(',')[0])), h('button.btn.btn-icon.co-act', { type: 'button', title: tr('Laisser entrer'), 'aria-label': tr('Laisser entrer'), onclick: async () => { await contents({ back: [{ type: m.type, id: m.id }] }); drawOut(); look() } }, icon('undo-2'))))] : []))
    el.replaceChildren(h('div.co-cols',
      h('div.co-form', on, r.filter && kept,
        words(tr('Des mots du titre ou de la saga'), 'words', tr('Un mot, puis Entrée'), tr('Un de ces mots suffit. « dragon » trouve aussi « Dragons ».'), telling(x.card.name)),
        words(tr(listen() ? 'Des animateurs ou des invités' : 'Des auteurs, des artistes ou des narrateurs'), 'people', tr('Un nom, puis Entrée')),
        words(tr('Des genres'), 'genres', tr('Un genre, puis Entrée')),
        h('div.co-field', h('span.label', tr('Parus entre')), h('div.co-years2', year('from', tr('la première année')), h('span', '–'), year('to', tr('la dernière')))),
        h('div.co-field', h('span.label', tr('Dans les bibliothèques')), libs),
        h('small.co-dim', tr('Quand plusieurs lignes sont remplies, il faut répondre à toutes.'))),
      h('div', h('h3', tr('Ce qui y entre aujourd\'hui')), seen, out)))
    drawOut(); look(); look.now()
  }

  // ---------------------------------------------------------------- cover and banner
  function pictures(el) {
    let which = 'cover', choices = null
    const send = async file => {
      if (!file?.type.startsWith('image/')) { A.toast(tr('Ce fichier n\'est pas une image.'), 'error'); return }
      const blob = await smaller(file, which === 'cover' ? 1000 : 2400)
      dirty = true
      const ok = await doing(async () => {
        const r = await fetch(`${API}/${id}/pictures/${which}`, { method: 'PUT', body: blob, headers: { 'Content-Type': blob.type } })
        if (!r.ok) throw new Error((await r.json().catch(() => null))?.error ?? r.statusText)
        return true
      })
      if (ok) { await load(); say(); show() }
    }
    const show = () => {
      const c = x.card, list = choices?.[which === 'cover' ? 'covers' : 'banners'] ?? [], now = x.edit[which]
      const auto = !now, url = c.banner?.url ?? (c.banner?.key && picture(c.banner.key, 960))
      const file = h('input', { type: 'file', accept: 'image/*', hidden: true, onchange: e => void send(e.target.files[0]) })
      const set = async body => { if (await save(body)) { await load(); show() } }
      el.replaceChildren(h('div.co-pics', {
        ondragover: e => { e.preventDefault(); e.currentTarget.classList.add('co-drop') }, ondragleave: e => e.currentTarget.classList.remove('co-drop'),
        ondrop: e => { e.preventDefault(); e.currentTarget.classList.remove('co-drop'); if (e.dataTransfer.files[0]) void send(e.dataTransfer.files[0]) },
      },
      h('div.co-now',
        tabs([['cover', 'book-text', tr('Couverture')], ['banner', 'image', tr('Bannière')]], which, w => { which = w; show() }),
        which === 'cover' ? h('div.co-nowcover', face(c.cover, c.kind)) : h('div.card-img.co-nowbanner', url ? h('img', { src: url, alt: '' }) : h('div.co-bare', icon('image'))),
        file, button(tr('Envoyer une image'), 'upload', () => file.click(), 'btn-primary'),
        button(tr('Laisser choisir le serveur'), auto ? 'check' : 'sparkles', () => void set(which === 'cover' ? { autoCover: true } : { autoBanner: true }), 'btn-ghost', { disabled: auto }),
        h('small.co-dim', which === 'cover' ? tr('Sans choix, elle montre les couvertures de ce que chacun a le droit de voir.') : tr('Sans choix, c\'est l\'image large du titre le mieux noté.'), ' ', tr('On peut aussi glisser ou coller une image ici.'))),
      h('div', h('h3', tr(which === 'cover' ? 'Prendre celle d\'un titre' : 'Prendre celle d\'une série')),
        !choices ? h('p.co-dim', tr('Chargement…')) : list.length === 0 ? h('p.co-dim', tr(which === 'cover' ? 'Rien pour l\'instant.' : 'Aucune série de la collection n\'a d\'image large.'))
          : h('div', { class: which === 'cover' ? 'co-choose' : 'co-choose co-choosewide' }, list.map(p => h('button', { type: 'button', title: p.title, 'aria-label': p.title, 'aria-pressed': String(now?.from === p.from && now?.id === p.id), onclick: () => void set({ [which]: { from: p.from, id: p.id } }) }, h('img', { src: picture(p.key, which === 'cover' ? 200 : 480), alt: '', loading: 'lazy', class: which === 'cover' && square(p.kind) ? 'co-sq' : '' })))))))
    }
    const paste = e => { const f = [...(e.clipboardData?.files ?? [])].find(v => v.type.startsWith('image/')); if (!el.isConnected || tab !== 'pictures') { document.removeEventListener('paste', paste); return } if (f) { e.preventDefault(); void send(f) } }
    document.addEventListener('paste', paste)
    show()
    void doing(() => A.api.get(`${API}/${id}/choices`)).then(c => { choices = c ?? { covers: [], banners: [] }; if (el.isConnected && tab === 'pictures') show() })
  }
}

/** A photograph of ten megabytes is not needed to show a cover. */
async function smaller(file, most) {
  try {
    const img = await createImageBitmap(file)
    const k = Math.min(1, most / Math.max(img.width, img.height))
    if (k === 1 && file.size < 1_500_000 && /webp|jpeg|png/.test(file.type)) return file
    const c = h('canvas', { width: Math.round(img.width * k), height: Math.round(img.height * k) })
    const g = c.getContext('2d'); g.imageSmoothingQuality = 'high'; g.drawImage(img, 0, 0, c.width, c.height)
    const as = type => new Promise(done => c.toBlob(done, type, .9))
    const webp = await as('image/webp')
    return webp?.type === 'image/webp' ? webp : await as('image/jpeg')
  } catch { return file }
}
