const A = window.Athenaeum.plugin('import'), API = 'api/plugins/import', ID = 'c81e5f09-3a64-4d1b-b7f2-90ad4e6c5b38'
/** French is the text itself; the other languages come from words/, one at a time. */
const LANGS = A.words('Athenaeum.Import')

/** The French text is its name. */
const tr = (s, vars) => { let r = (A.lang() === 'fr' ? null : LANGS[A.lang()]?.[s]) ?? s; if (vars) for (const k of Object.keys(vars)) r = r.split(`{${k}}`).join(String(vars[k])); return r }
const num = n => Number(n).toLocaleString(A.locale())
const many = (n, one, more) => { const kind = new Intl.PluralRules(A.locale()).select(n), few = kind === 'few' || kind === 'two' ? LANGS[A.lang()]?.[`${more}|${kind}`] ?? LANGS[A.lang()]?.[`${more}|few`] : null; return few ? few.split('{n}').join(num(n)) : tr(kind === 'one' ? one : more, { n: num(n) }) }

/** What comes from a file is always text, never HTML. */
function h(what, props, ...inside) {
  const [tag, ...classes] = what.split('.'), el = document.createElement(tag || 'div')
  if (classes.length) el.className = classes.join(' ')
  if (props && (props instanceof Node || typeof props !== 'object' || Array.isArray(props))) { inside.unshift(props); props = null }
  for (const [k, v] of Object.entries(props ?? {})) {
    if (v == null || v === false) continue
    if (k === 'class') el.className += ` ${v}`
    else if (k.startsWith('on') || k === 'value' || k === 'checked' || k === 'disabled') el[k] = v
    else el.setAttribute(k, v === true ? '' : v)
  }
  el.append(...inside.flat(9).filter(x => x != null && x !== false && x !== ''))
  return el
}
const ic = name => { const s = h('span.im-i', { 'aria-hidden': 'true' }); s.innerHTML = ICONS[name] ?? ''; return s }
const btn = (name, i, run, look = 'btn-ghost', more = {}) => h(`button.btn.${look}`, { type: 'button', onclick: run, ...more }, i && ic(i), name)
/** What the server says, in the language of the page. A number in it is a value. */
const said = text => { const n = /\d+/.exec(text ?? '')?.[0], known = tr(text); return !text ? tr('Le serveur ne répond pas.') : known !== text || !n ? known : tr(text.replace(n, '{n}'), { n }) }
const oops = e => A.toast(said(e?.message), 'error')
const doing = async f => { try { return await f() } catch (e) { oops(e); return undefined } }

const day = d => new Date(d).toLocaleDateString(A.locale(), { dateStyle: 'medium' })
const STATES = { want: 'À lire', reading: 'En cours', finished: 'Lu', paused: 'En pause', dropped: 'Abandonné' }
const FROM = {
  komga: ['Komga', 'Pages et tomes lus.', 'Une clé API, ou nom:mot de passe', 'Dans Komga : votre compte, API Keys.', 'https://komga.exemple.com'],
  kavita: ['Kavita', 'Pages et chapitres lus.', 'Votre clé API', 'Dans Kavita : Réglages, 3rd Party Clients.', 'https://kavita.exemple.com'],
  audiobookshelf: ['Audiobookshelf', 'Où en est chaque livre audio, et vos signets.', 'Votre jeton', 'Dans Audiobookshelf : Réglages, Utilisateurs, votre nom.', 'https://abs.exemple.com'],
  file: ['Goodreads ou The StoryGraph', 'Votre liste exportée : lus, à lire, étoiles, dates et critiques.'],
}
let page = null

function start() {
  page.replaceChildren(h('header', h('h1.page-title', tr('Importer ma lecture')), h('p.im-dim', tr('Vous arrivez d\'ailleurs ? Vos pages, vos étoiles et vos dates viennent avec vous. On regarde d\'abord, rien n\'est écrit avant votre accord.'))),
    h('div.im-ways', Object.entries(FROM).map(([k, w]) => h('button.choice', { type: 'button', onclick: () => ask(k) }, ic(k === 'file' ? 'file' : 'server'), h('b', tr(w[0])), h('small', tr(w[1]))))))
}

function ask(from) {
  const w = FROM[from], url = h('input.input', { type: 'url', placeholder: w[4], required: true }), key = h('input.input', { type: 'password', autocomplete: 'off', required: true }), file = h('input', { type: 'file', accept: '.csv,text/csv' }), go = h('button.btn.btn-primary', { type: 'submit' }, tr('Faire un essai'))
  const send = async e => {
    e.preventDefault(); if (from === 'file' && !file.files[0]) return; go.disabled = true; go.textContent = tr('Je regarde…')
    const r = await doing(async () => A.api.post(`${API}/look`, from === 'file' ? { from, text: await file.files[0].text() } : { from, url: url.value.trim(), key: key.value }))
    if (r) result(r); else { go.disabled = false; go.textContent = tr('Faire un essai') }
  }
  page.replaceChildren(h('header', btn(tr('Retour'), 'back', start), h('h1.page-title', tr(w[0]))), h('form.surface.im-form', { onsubmit: e => void send(e) }, from === 'file' ? h('label', h('span.label', tr('Le fichier .csv')), file, h('small', tr('Goodreads : Mes livres, Importer et exporter. The StoryGraph : Gérer le compte, Exporter la bibliothèque.'))) : [h('label', h('span.label', tr('Son adresse')), url), h('label', h('span.label', tr(w[2])), key, h('small', tr(w[3]), ' ', tr('Elle sert à cet essai et n\'est pas gardée.')))], h('div.im-foot', go)))
}

function result(r) {
  const skip = new Set(), opt = { places: true, history: true, notes: true, bookmarks: true }, fresh = r.lines.filter(l => !l.kept)
  const row = l => h('label.im-line', { 'data-kept': String(l.kept) }, h('input', { type: 'checkbox', checked: !l.kept, disabled: l.kept, onchange: e => { if (e.target.checked) skip.delete(l.n); else skip.add(l.n) } }), l.cover ? h('img', { src: `img/${l.cover}/200`, alt: '', loading: 'lazy' }) : h('span.im-none', ic('book')),
    h('span.im-grow', h('b', l.title), h('small', [tr(STATES[l.state] ?? ''), l.state === 'reading' && `${Math.round(l.percent * 100)} %`, l.finished && day(l.finished), l.bookmarks > 0 && many(l.bookmarks, '{n} signet', '{n} signets'), l.note && tr('avec votre critique')].filter(Boolean).join(' · '))), l.rating && h('span.im-stars', ic('star'), String(l.rating).replace('.', A.lang() === 'en' ? '.' : ',')), l.kept && h('em', tr('déjà à jour ici')))
  const write = async e => { e.target.disabled = true; const x = await doing(() => A.api.post(`${API}/write`, { id: r.id, skip: [...skip], ...opt })); if (!x) { e.target.disabled = false; return } A.reload(); page.replaceChildren(h('div.im-done', h('span.im-ok', ic('check')), h('h1.page-title', tr('C\'est chez vous')), h('p.im-dim', [many(x.places, '{n} page retrouvée', '{n} pages retrouvées'), many(x.history, '{n} lecture notée', '{n} lectures notées'), x.marks > 0 && many(x.marks, '{n} signet', '{n} signets')].filter(Boolean).join(' · ')), btn(tr('Voir mes lectures'), 'book', () => A.navigate('/history'), 'btn-primary'))) }
  const check = (k, name) => h('label.im-check', h('input', { type: 'checkbox', checked: true, onchange: e => { opt[k] = e.target.checked } }), tr(name))
  page.replaceChildren(h('header', btn(tr('Recommencer'), 'back', start), h('h1.page-title', tr('Voici ce que j\'ai trouvé')), h('p.im-dim', [many(r.total, '{n} livre là-bas', '{n} livres là-bas'), many(r.matched, '{n} reconnu ici', '{n} reconnus ici'), many(fresh.length, '{n} à apporter', '{n} à apporter')].join(' · '))),
    h('section.surface.im-form', h('div.im-checks', check('places', 'Les pages en cours'), check('history', 'Les livres lus, avec leurs dates et étoiles'), check('notes', 'Mes critiques'), check('bookmarks', 'Les signets')), h('div.im-foot', btn(tr('Écrire'), 'check', e => void write(e), 'btn-primary', { disabled: !fresh.length }))),
    r.lines.length > 0 ? h('section.surface.im-list', fresh.map(row), r.lines.filter(l => l.kept).map(row)) : '',
    r.missing.length > 0 ? h('details.surface.im-form', h('summary', many(r.missing.length, '{n} livre que vous n\'avez pas ici', '{n} livres que vous n\'avez pas ici')), h('ul', r.missing.map(m => h('li', m.title, m.authors && h('small', ` ${m.authors}`))))) : '')
}

let may = false
function register() { A.pages.register('mine', { title: tr('Importer ma lecture'), icon: ICONS.import, account: { text: tr('Vos pages, vos étoiles et vos dates, depuis un autre serveur ou une liste.'), button: tr('Importer') }, menu: false, configures: ID, render: el => { page = h('div.im'); el.append(page); if (may) start(); else void A.api.get(`${API}/`).then(r => { may = r.may; if (may) start(); else page.append(h('p.im-dim', tr('Demandez à l\'administrateur.'))) }).catch(oops) } }) }
register(); window.addEventListener('ath:lang', register)
