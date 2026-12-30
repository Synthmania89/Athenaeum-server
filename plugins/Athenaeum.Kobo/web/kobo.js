const A = window.Athenaeum.plugin('kobo'), API = 'api/plugins/kobo', ID = 'b3f6a1d4-9c27-4e58-8a60-52d7c0e4f913'
/** French is the text itself; the other languages come from words/, one at a time. */
const LANGS = A.words('Athenaeum.Kobo')

/** The French text is its name. */
const tr = (s, vars) => { let r = (A.lang() === 'fr' ? null : LANGS[A.lang()]?.[s]) ?? s; if (vars) for (const k of Object.keys(vars)) r = r.split(`{${k}}`).join(String(vars[k])); return r }
const num = n => Number(n).toLocaleString(A.locale())
const many = (n, one, more) => { const kind = new Intl.PluralRules(A.locale()).select(n), few = kind === 'few' || kind === 'two' ? LANGS[A.lang()]?.[`${more}|${kind}`] ?? LANGS[A.lang()]?.[`${more}|few`] : null; return few ? few.split('{n}').join(num(n)) : tr(kind === 'one' ? one : more, { n: num(n) }) }
const ago = d => { const s = (Date.now() - new Date(d)) / 1000, f = new Intl.RelativeTimeFormat(A.locale(), { numeric: 'auto' }); return s < 3600 ? f.format(-Math.max(0, Math.round(s / 60)), 'minute') : s < 86400 ? f.format(-Math.round(s / 3600), 'hour') : f.format(-Math.round(s / 86400), 'day') }
const weight = b => (b < 1048576 ? tr('{n} Ko', { n: num(Math.round(b / 1024)) }) : tr('{n} Mo', { n: (b / 1048576).toLocaleString(A.locale(), { maximumFractionDigits: 1 }) }))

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
const ic = name => { const s = h('span.kb-i', { 'aria-hidden': 'true' }); s.innerHTML = ICONS[name] ?? ''; return s }
const btn = (name, i, run, look = 'btn-ghost', more = {}) => h(`button.btn.${look}`, { type: 'button', onclick: run, ...more }, i && ic(i), name)
/** What the server says, in the language of the page. A number in it is a value. */
const said = text => { const n = /\d+/.exec(text ?? '')?.[0], known = tr(text); return !text ? tr('Le serveur ne répond pas.') : known !== text || !n ? known : tr(text.replace(n, '{n}'), { n }) }
const oops = e => A.toast(said(e?.message), 'error')
const doing = async f => { try { return await f() } catch (e) { oops(e); return undefined } }
const copy = async text => { try { await navigator.clipboard.writeText(text); A.toast(tr('Copié.'), 'ok') } catch { A.toast(tr('Copiez-le à la main.'), 'error') } }

let known = null
const load = async () => { known = await A.api.get(`${API}/`); A.refresh(); return known }

// ------------------------------------------------------------------ connecting one

/** Shown once: the server keeps only a digest of it. */
function connect(name, address) {
  A.ui.dialog({
    title: tr('Brancher « {name} »', { name }), wide: true,
    render: (el, close) => {
      const line = `api_endpoint=${address}`
      const step = (n, title, ...body) => h('li', h('b.kb-n', n), h('div', h('h3', title), ...body))
      el.append(h('div', h('ol.kb-steps',
        step(1, tr('Reliez la Kobo à l\'ordinateur avec son câble'), h('p', tr('Touchez « Connecter » sur la liseuse : elle apparaît comme une clé USB.'))),
        step(2, tr('Ouvrez le fichier de réglages'), h('p', tr('Dans le dossier caché .kobo, puis Kobo, ouvrez « Kobo eReader.conf » avec le Bloc-notes. Gardez une copie de ce fichier à côté.'))),
        step(3, tr('Remplacez une seule ligne'), h('p', tr('Sous [OneStoreServices], la ligne qui commence par api_endpoint devient :')), h('div.kb-code', h('code', line), btn(tr('Copier'), 'copy', () => void copy(line)))),
        step(4, tr('Débranchez, puis synchronisez'), h('p', tr('La liseuse prend ses livres. Pour revenir en arrière, remettez la ligne d\'avant.')))),
      h('p.kb-warn', tr('Cette adresse ouvre vos livres sans mot de passe : ne la donnez à personne. Elle n\'est montrée qu\'une fois ; vous pourrez en faire une autre.')),
      !/^https:/.test(address) && !/^http:\/\/(localhost|127\.|10\.|192\.168\.|172\.(1[6-9]|2\d|3[01])\.)/.test(address) && h('p.kb-warn', tr('Le serveur est ouvert sans chiffrement (http). Passez par son adresse https avant de brancher une liseuse.')),
      h('div.kb-foot', btn(tr('C\'est fait'), 'check', close, 'btn-primary'))))
    },
  })
}

function create() {
  A.ui.dialog({
    title: tr('Ajouter une Kobo'),
    render: (el, close) => {
      const input = h('input.input', { value: 'Kobo', maxlength: 60, 'aria-label': tr('Son nom') })
      const go = async () => { const r = await doing(() => A.api.post(`${API}/`, { name: input.value, shelves: READY.slice(0, 2).map(([name, query]) => ({ name: tr(name), query })) })); if (!r) return; close(); await load(); draw(); connect(r.device.name, r.address) }
      el.append(h('form.kb-form', { onsubmit: e => { e.preventDefault(); void go() } }, h('label', h('span.label', tr('Son nom')), input), h('p.kb-dim', tr('Elle recevra vos livres « À lire » et « En cours ». Vous choisirez le reste après.')), h('div.kb-foot', h('button.btn.btn-primary', { type: 'submit' }, tr('Continuer')))))
      input.focus(); input.select()
    },
  })
}

// ------------------------------------------------------------------ one device

const READY = [['À lire', 'state=want'], ['En cours', 'state=reading'], ['Arrivés ce mois-ci', 'days=30'], ['Les mieux notés', 'minRating=8'], ['Tous mes livres', 'kind=book']]
const describe = q => { const ready = READY.find(r => r[1] === q); return ready ? tr(ready[0]) : A.filters?.describe?.(q) || q }

function device(d) {
  const box = h('section.surface.kb-card'), save = async body => { const r = await doing(() => A.api.put(`${API}/${d.id}`, body)); if (r) { Object.assign(d, r); fill() } }
  const toggle = (name, help, on, key) => h('label.kb-toggle', h('input', { type: 'checkbox', checked: on, onchange: e => void save({ [key]: e.target.checked }) }), h('span', name, h('small', help)))
  const said = { sent: n => many(n, '{n} livre envoyé ou mis à jour', '{n} livres envoyés ou mis à jour'), place: () => tr('Une page est revenue'), marks: n => many(n, '{n} passage est revenu', '{n} passages sont revenus') }
  let list = null
  const books = h('div.kb-books')
  const look = async () => {
    books.replaceChildren(h('p.kb-dim', tr('Chargement…'))); const x = await doing(() => A.api.get(`${API}/${d.id}/books`)); if (!x) { books.replaceChildren(); return } list = x
    books.replaceChildren(h('p.kb-dim', [many(x.total, '{n} livre', '{n} livres'), weight(x.size), x.left && many(x.left, '{n} laissé de côté : ce n\'est pas un livre de texte', '{n} laissés de côté : ce ne sont pas des livres de texte')].filter(Boolean).join(' · ')),
      h('div.kb-grid', x.books.map(b => h('div.kb-book', h('a', { href: `item/${b.id}`, title: b.title, onclick: e => { e.preventDefault(); A.navigate(`/item/${b.id}`) } }, b.cover ? h('img', { src: `img/${b.cover}/200`, alt: '', loading: 'lazy' }) : h('span.kb-none', ic('book')), b.there && h('i', { title: tr('Sur la liseuse') }, ic('check'))), h('span', b.title),
        b.byHand && h('button', { type: 'button', title: tr('Ne plus envoyer'), 'aria-label': tr('Ne plus envoyer'), onclick: async () => { await doing(() => A.api.post(`${API}/${d.id}/books`, { remove: [b.id] })); void look() } }, ic('x'))))))
  }
  const fill = () => {
    box.replaceChildren(
      h('header', ic('kobo'), h('div', h('h2', d.name), h('p.kb-dim', [d.model, d.seenAt ? tr('Synchronisée {when}', { when: ago(d.seenAt) }) : tr('Pas encore venue'), d.has > 0 && many(d.has, '{n} livre dessus', '{n} livres dessus')].filter(Boolean).join(' · '))),
        h('div.kb-tools',
          btn('', 'pencil', () => rename(), 'btn-ghost.btn-icon', { title: tr('Renommer'), 'aria-label': tr('Renommer') }),
          btn('', 'link', async () => { if (d.seenAt && !await A.ui.confirm({ title: tr('Une nouvelle adresse'), text: tr('Celle d\'avant n\'ouvre plus rien : il faudra changer la ligne dans la liseuse.'), yes: tr('Faire une nouvelle adresse') })) return; const r = await doing(() => A.api.post(`${API}/${d.id}/address`, {})); if (r) connect(d.name, r.address) }, 'btn-ghost.btn-icon', { title: tr('Une nouvelle adresse'), 'aria-label': tr('Une nouvelle adresse') }),
          btn('', 'trash', async () => { if (await A.ui.confirm({ title: tr('Débrancher « {name} »', { name: d.name }), text: tr('Son adresse n\'ouvre plus rien. Les livres restent sur la liseuse, et ce que vous avez lu reste ici.'), yes: tr('Débrancher'), danger: true }) && await doing(async () => { await A.api.del(`${API}/${d.id}`); return true })) { await load(); draw() } }, 'btn-ghost.btn-icon', { title: tr('Débrancher'), 'aria-label': tr('Débrancher') }))),
      h('h3', tr('Ses étagères')), h('p.kb-dim', tr('Chacune se remplit toute seule et devient une collection sur la liseuse.')),
      h('div.kb-shelves', d.shelves.map(s => h('span.chip.chip-accent', { title: describe(s.query) }, s.name, h('button', { type: 'button', 'aria-label': tr('Retirer'), title: tr('Retirer'), onclick: () => void save({ shelves: d.shelves.filter(x => x !== s) }) }, ic('x')))),
        READY.filter(r => !d.shelves.some(s => s.query === r[1])).map(r => h('button.chip', { type: 'button', onclick: () => void save({ shelves: [...d.shelves, { name: tr(r[0]), query: r[1] }] }) }, ic('plus'), tr(r[0])))),
      h('p.kb-dim', tr('Pour une autre : filtrez dans Explorer, puis « Sur ma Kobo ». Un livre seul s\'envoie depuis ses trois points.')),
      h('div.kb-toggles', toggle(tr('Passages et notes'), tr('Ce que vous surlignez va dans les deux sens.'), d.passages, 'passages'), known.shop && toggle(tr('Garder la boutique Kobo'), tr('Vos achats Kobo continuent d\'arriver aussi.'), d.shop, 'shop')),
      h('div.kb-row', btn(list ? tr('Relire la liste') : tr('Voir ce qu\'elle reçoit'), 'book', () => void look()), d.removed > 0 && btn(tr('Renvoyer ce que j\'ai jeté ({n})', { n: d.removed }), 'refresh', () => void save({ back: true }))), books,
      d.log.length > 0 && h('details.kb-log', h('summary', tr('Ce qui s\'est passé')), h('ul', d.log.map(l => h('li', h('span', said[l.what]?.(l.count) ?? l.what), h('time', ago(l.at)))))))
  }
  const rename = () => A.ui.dialog({ title: tr('Renommer'), render: (el, close) => { const input = h('input.input', { value: d.name, maxlength: 60 }); el.append(h('form.kb-form', { onsubmit: e => { e.preventDefault(); void save({ name: input.value }).then(close) } }, input, h('div.kb-foot', h('button.btn.btn-primary', { type: 'submit' }, tr('Enregistrer'))))); input.focus() } })
  fill(); return box
}

let page = null
const draw = () => {
  if (!page?.isConnected) return
  const list = known?.devices ?? []
  page.replaceChildren(h('div.kb-head', h('div', h('h1.page-title', tr('Ma Kobo')), h('p.kb-dim', tr('Les livres choisis arrivent tout seuls à chaque synchronisation. La page, le temps de lecture et les passages reviennent ici.'))), known?.may && btn(tr('Ajouter une Kobo'), 'plus', create, list.length ? 'btn-ghost' : 'btn-primary')),
    ...(known && !known.may ? [h('p.kb-warn', tr('Votre compte ne peut pas télécharger de fichiers. Demandez-le à l\'administrateur.'))] : list.length ? list.map(device) : [h('div.kb-empty', h('img', { src: 'logo/owl-searching.webp', alt: '', width: 190 }), h('p', tr('Aucune liseuse pour l\'instant.')))]))
}

// ------------------------------------------------------------------ sending from the rest of the site

async function send(body) {
  const list = known?.devices ?? [], to = async d => { const r = await doing(() => A.api.post(`${API}/${d.id}/books`, body)); if (!r) return; A.toast(r.added ? many(r.added, '{n} livre partira à la prochaine synchronisation.', '{n} livres partiront à la prochaine synchronisation.') : tr('Seuls les livres de texte vont sur une Kobo.'), r.added ? 'ok' : 'error', 3500); void load() }
  if (list.length === 1) return to(list[0])
  A.ui.dialog({ title: tr('Sur quelle liseuse ?'), render: (el, close) => el.append(h('div.kb-form', list.map(d => btn(d.name, 'kobo', () => { close(); void to(d) })))) })
}

function register() {
  A.pages.register('devices', { title: tr('Ma Kobo'), icon: ICONS.kobo, menu: false, account: { text: tr('Vos étagères sur la liseuse ; la page et les passages reviennent ici.'), button: tr('Mes liseuses') }, configures: ID, render: el => { page = h('div.kb'); el.append(page); draw(); void load().then(draw).catch(oops) } })
  const some = () => (known?.devices.length ?? 0) > 0, fits = d => d.kind === 'book'
  A.details.registerMenu('send', d => (some() && fits(d) ? [{ label: tr('Envoyer sur ma Kobo'), icon: ICONS.send, run: () => void send(d.type === 'item' ? { add: [d.card.id] } : { series: [d.id] }) }] : []))
  A.chosen.registerActions('send', c => (some() ? [{ label: 'Kobo', title: tr('Envoyer sur ma Kobo'), icon: ICONS.send, run: () => { void send({ series: c.series }); c.close() } }] : []))
  A.filters.registerActions('shelf', f => (some() && f.query ? [{ label: tr('Sur ma Kobo'), title: tr('Une étagère de la liseuse, qui se remplit avec ce filtre'), icon: ICONS.kobo, run: () => void (async () => { const d = known.devices[0], name = f.title || f.text || tr('Mes livres'); if (await doing(() => A.api.put(`${API}/${d.id}`, { shelves: [...d.shelves, { name: name.slice(0, 80), query: f.query }] }))) { A.toast(tr('« {name} » sera une collection sur la liseuse.', { name }), 'ok'); void load() } })() }] : []))
}
register(); window.addEventListener('ath:lang', register); void load().catch(() => {})
