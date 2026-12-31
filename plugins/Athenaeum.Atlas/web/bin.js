// ------------------------------------------------------------------ taking away, with a warning, and putting back

/** What is on the page and shows worlds or pictures: told when some of them left or came back. */
const watchers = new Set(), tellAll = async () => { askedAt = 0; try { await all(true) } catch { /* the page says so itself */ } for (const f of [...watchers]) f() }

/** Three dots, and what they open. `items`: { icon, label, note, danger, run }, or null; a line where there is '-'. */
function menuOf(name, items) {
  let list = null; const at = h('span.at-menu-at', button('.btn.btn-ghost.btn-icon', name, 'more', () => (list ? shut() : open()))), b = at.firstElementChild; b.setAttribute('aria-haspopup', 'menu'); b.setAttribute('aria-expanded', 'false')
  const shut = focus => { list?.remove(); list = null; b.setAttribute('aria-expanded', 'false'); document.removeEventListener('pointerdown', away, true); if (focus) b.focus() }, away = e => { if (!at.contains(e.target)) shut() }
  const open = () => {
    list = h('div.at-menu', { role: 'menu', 'aria-label': name }, items().filter(Boolean).map(i => (i === '-' ? h('hr') : h('button', { type: 'button', role: 'menuitem', tabindex: -1, 'data-danger': i.danger ? true : null, onclick: e => { e.stopPropagation(); shut(true); i.run() } }, ic(i.icon), h('span', i.label, i.note && h('small', i.note))))))
    list.onkeydown = e => { const l = [...list.querySelectorAll('button')], n = l.indexOf(document.activeElement), to = { ArrowDown: n + 1, ArrowUp: n - 1, Home: 0, End: l.length - 1 }[e.key]; if (e.key === 'Escape' || e.key === 'Tab') { e.stopPropagation(); if (e.key === 'Escape') e.preventDefault(); shut(true) } else if (to != null) { e.preventDefault(); e.stopPropagation(); l[(to + l.length) % l.length].focus() } }
    at.append(list); b.setAttribute('aria-expanded', 'true'); if (list.getBoundingClientRect().bottom > innerHeight - 8 && at.getBoundingClientRect().top > list.offsetHeight + 80) list.dataset.up = true
    // Never out of the screen, whichever side its button is on.
    const r = list.getBoundingClientRect(), dx = r.left < 8 ? 8 - r.left : Math.min(0, innerWidth - 8 - r.right); if (dx) list.style.insetInlineEnd = `${document.documentElement.dir === 'rtl' ? dx : -dx}px`
    document.addEventListener('pointerdown', away, true); list.querySelector('button')?.focus({ preventScroll: true })
  }
  at.onclick = e => e.stopPropagation(); return at
}

/** Says what will happen before it does. Null: the person changed her mind; else { keep }, whether the box is ticked. */
const warn = ({ title, look, facts, keep, yes }) => new Promise(done => {
  let said0 = null, tick = false
  A.ui.dialog({ title, onClose: () => done(said0),
    render: el => { el.append(h('div.at-warn', look, h('ul', facts.filter(Boolean).map(([icon, text]) => h('li', ic(icon), h('span', text)))), keep && h('label.at-check', h('input', { type: 'checkbox', onchange: e => { tick = e.target.checked } }), h('span', keep[0], h('small', keep[1]))))) },
    foot: (el, close) => { const no = h('button.btn.btn-ghost', { type: 'button', onclick: close }, tr('Annuler')); el.append(no, h('button.btn.btn-danger', { type: 'button', onclick: () => { said0 = { keep: tick }; close() } }, ic('trash'), yes)); setTimeout(() => no.focus(), 30) } })
})
const DAYS = 30, waits = () => ['history', tr('Rien n\'est perdu tout de suite : la corbeille de l\'Atlas garde ce qui est enlevé {n} jours.', { n: DAYS })]

/** For a while after something left, one press brings it back. */
let undoing = null
function undoBar(text, ids) {
  undoing?.(); let timer = 0; const shut = () => { clearTimeout(timer); el.remove(); if (undoing === shut) undoing = null }, wait = () => { clearTimeout(timer); timer = setTimeout(shut, 12_000) }
  const el = h('div.at-undo', { role: 'status', onpointerenter: () => clearTimeout(timer), onpointerleave: wait }, ic('trash'), h('span', text), h('button.btn.btn-ghost', { type: 'button', onclick: async e => { e.currentTarget.disabled = true; if (await putBack(ids)) shut(); else e.target.disabled = false } }, ic('undo'), tr('Remettre en place')), button('', tr('Fermer'), 'x', shut))
  document.body.append(el); undoing = shut; wait()
}
async function putBack(ids) {
  try { const r = await A.api.post(`${API}/bin/back`, { ids }); if (r.error) A.toast(said(r.error), 'error'); else A.toast(tr('C\'est remis à sa place.'), 'ok'); await tellAll(); return true } catch (e) { oops(e); return false }
}

const strip = (pictures, full) => h(`div.at-warn-look${full ? '.at-fills' : ''}`, pictures), leaves = n => many(n, '{n} feuille', '{n} feuilles')
/** What there is on some sheets, in words. */
const holds = sheets => { const n = k => sheets.reduce((a, v) => a + (v[k]?.length ?? 0), 0), p = n('places'), l = n('lines'), m = n('people'); return [p && many(p, '{n} lieu', '{n} lieux'), l && many(l, '{n} voyage', '{n} voyages'), m && many(m, '{n} personnage', '{n} personnages')].filter(Boolean) }

/** A map leaves, with all of its sheets. True: it did. */
async function removeWorld(id) {
  let x; try { x = await A.api.get(`${API}/${id}`) } catch (e) { oops(e); return false } const w = x.world, f = x.file, name = called(w)
  const ok = await warn({ title: tr('Enlever « {name} » ?', { name }), look: strip(glimpse(w), true), yes: tr('Enlever la carte'),
    facts: [
      w.personal ? ['lock', tr('Vous seul la voyez.')] : x.pages > 0 ? ['users', many(x.pages, 'Elle quitte la page de {n} série, pour tout le monde.', 'Elle quitte la page de {n} séries, pour tout le monde.')] : ['users', tr('Elle quitte l\'Atlas, pour tout le monde.')],
      ['layers', [leaves(w.sheets.length), ...holds(w.sheets)].join(', ')],
      f && ['folder', f.pictures ? many(f.pictures, '{n} image quitte le dossier Maps de {name}.', '{n} images quittent le dossier Maps de {name}.').replace('{name}', x.kept) : tr('Le fichier « {file} » quitte le dossier Maps de {name}.', { file: f.name, name: x.kept })],
      w.source && ['compass', tr('Elle vient des cartes prêtes : vous pourrez l\'y reprendre, sans vos changements.')], waits()],
    keep: f && !f.ours && [f.pictures ? tr('Laisser les images dans le dossier Maps') : tr('Laisser le fichier dans le dossier Maps'), tr('L\'Atlas ne l\'ouvrira plus.')] })
  if (!ok) return false
  try { const r = await A.api.del(`${API}/${id}${ok.keep ? '?leave=true' : ''}`); A.prefs.set('nomap', JSON.stringify({ ...pref('nomap', {}), ...Object.fromEntries((known?.worlds.find(v => v.id === id)?.series ?? []).slice(0, 60).map(s0 => [s0, 1])) })); await tellAll(); undoBar(tr('« {name} » est enlevée.', { name }), [r.bin]); return true } catch (e) { oops(e); return false }
}
/** One of its sheets. The last one leaves with the map. */
async function removeSheet(x, sheet) {
  const w = x.world; if (w.sheets.length < 2) return removeWorld(w.id); const name = sheetName(sheet), some = holds([sheet])
  const look = sheet.picture ? h('img.at-thumb', { src: pictureUrl(w.id, sheet.picture), alt: '' }) : sheet === w.sheets.find(v => v.type !== 'cast') && w.thumb ? glimpse(w) : h('span.at-thumb.at-plain', { 'data-shelf': sheet.type === 'map' ? null : 'scifi' }, ic(TYPES[sheet.type][1]))
  const ok = await warn({ title: tr('Enlever la feuille « {name} » ?', { name }), look: strip(look, true), yes: tr('Enlever la feuille'), facts: [['map', tr('« {name} » garde ses autres feuilles.', { name: called(w) })], some.length && ['layers', some.join(', ')], x.file?.pictures && sheet.picture && ['folder', tr('Son image quitte le dossier Maps de {name}.', { name: x.kept })], waits()] })
  if (!ok) return false
  try { const r = await A.api.del(`${API}/${w.id}/sheets/${sheet.id}`); await tellAll(); undoBar(tr('« {name} » est enlevée.', { name }), [r.bin]); return true } catch (e) { oops(e); return false }
}
/** Pictures of a folder "Arts". */
async function removeArts(list) {
  if (!list.length) return false; const n = list.length, far = list.filter(a => a.from).length
  const ok = await warn({ title: n === 1 ? tr('Enlever « {name} » ?', { name: list[0].name }) : tr('Enlever {n} images ?', { n }), look: strip([...list.slice(0, 5).map(a => h('img', { src: artUrl(a, 480), alt: '' })), n > 5 && h('b', `+${num(n - 5)}`)]), yes: n === 1 ? tr('Enlever l\'image') : tr('Enlever les images'),
    facts: [['folder', many(n, '{n} fichier quitte le dossier Arts, pour tout le monde.', '{n} fichiers quittent le dossier Arts, pour tout le monde.')], far > 0 && ['users', far === n && n === 1 ? tr('Elle est aussi sur la page des autres séries de « {name} » : elle les quitte aussi.', { name: list[0].from }) : many(far, '{n} est aussi sur la page d\'autres séries : elle les quitte aussi.', '{n} sont aussi sur la page d\'autres séries : elles les quittent aussi.')], waits()] })
  if (!ok) return false
  try { const r = await A.api.post(`${API}/arts/remove`, { ids: list.map(a => a.id) }); if (r.error) A.toast(said(r.error), 'error'); await tellAll(); undoBar(many(r.bin.length, '{n} image est enlevée.', '{n} images sont enlevées.'), r.bin); return true } catch (e) { oops(e); return false }
}

/** What each person does not want to see on a page: hers alone, and nothing is taken away. */
const hiddenHere = () => pref('hide', {}), hide = (key, on) => { const now = { ...hiddenHere() }; if (on) now[key] = 1; else delete now[key]; A.prefs.set('hide', JSON.stringify(now)) }

/** All that waits, with the days it has left. */
async function binPage(el) {
  let off = false; const draw = async () => {
    let r; try { r = await A.api.get(`${API}/bin`) } catch (e) { oops(e); return } if (off) return
    const day = d => new Date(d).toLocaleDateString(A.locale(), { day: 'numeric', month: 'long' }), size = r.gone.reduce((a, g) => a + g.size, 0), weight = n => (n < 1e6 ? tr('{n} Ko', { n: num(Math.max(1, n / 1e3)) }) : n < 1e9 ? tr('{n} Mo', { n: num(n / 1e6, n < 1e7 ? 1 : 0) }) : tr('{n} Go', { n: num(n / 1e9, 1) }))
    const drop = async (ids, title, n) => { if (!await A.ui.confirm({ title, text: tr('Cette fois, c\'est pour de bon : rien ne pourra les ramener.'), yes: n === 1 ? tr('Supprimer') : tr('Tout supprimer'), danger: true })) return; try { await A.api.post(`${API}/bin/empty`, { ids }); await tellAll(); void draw() } catch (e) { oops(e) } }
    const title = g => (g.kind === 'sheet' ? `${called({ name: g.of, names: g.ofNames })}, ${called(g) || tr(TYPES[g.type]?.[0] ?? 'Sans nom')}` : called(g) || tr('Sans nom'))
    const card = g => h('li.at-gone', h('span.at-gone-look', g.picture ? h('img', { src: new URL(`${API}/bin/${g.id}/picture`, document.baseURI).href, alt: '', loading: 'lazy' }) : ic(g.kind === 'art' ? 'image' : 'map')),
      h('div', h('b', title(g)), h('small', [g.where, g.who && !g.mine ? tr('enlevé par {name}, le {date}', { name: g.who, date: day(g.at) }) : tr('enlevé le {date}', { date: day(g.at) })].filter(Boolean).join(', ')), h('small.at-days', { 'data-soon': g.left < 4 }, ic('history'), g.left > 0 ? many(g.left, 'encore {n} jour', 'encore {n} jours') : tr('dernier jour'))),
      h('div.at-do', h('button.btn.btn-ghost', { type: 'button', onclick: async e => { e.currentTarget.disabled = true; await putBack([g.id]); void draw() } }, ic('undo'), tr('Remettre')), button('.btn.btn-ghost.btn-icon.at-drop', tr('Supprimer pour de bon'), 'trash', () => void drop([g.id], tr('Supprimer « {name} » pour de bon ?', { name: title(g) }), 1))))
    const part = (name, list) => list.length > 0 && h('section.at-part', h('div.at-sect', h('h2.sect-title', name, h('small', num(list.length))), h('span.at-grow'), list.length > 1 && h('button.btn.btn-ghost', { type: 'button', onclick: async e => { e.currentTarget.disabled = true; await putBack(list.map(g => g.id)); void draw() } }, ic('undo'), tr('Tout remettre'))), h('ul.at-gones', list.map(card)))
    fill(el, h('header.at-head', h('div.at-title', button('.btn.btn-ghost.btn-icon', tr('Atlas'), 'chevron-left', () => go()), h('div', h('h1.page-title', tr('Corbeille')), h('p.at-dim', tr('Ce qui est enlevé de l\'Atlas y reste {n} jours, puis disparaît pour de bon.', { n: r.days })))), r.gone.length > 0 && h('div.at-do', h('span.at-dim', weight(size)), h('button.btn.btn-danger', { type: 'button', onclick: () => void drop(null, tr('Vider la corbeille ?'), r.gone.length) }, ic('trash'), tr('Vider la corbeille')))),
      part(tr('Cartes'), r.gone.filter(g => g.kind !== 'art')), part(tr('Images'), r.gone.filter(g => g.kind === 'art')), !r.gone.length && h('div.surface.at-none', ic('trash'), h('p', tr('La corbeille est vide.'))))
  }
  await draw(); const again = () => void draw(); watchers.add(again); return () => { off = true; watchers.delete(again) }
}
