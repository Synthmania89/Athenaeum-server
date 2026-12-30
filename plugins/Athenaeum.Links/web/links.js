const A = window.Athenaeum.plugin('links'), API = 'api/plugins/links', ID = '2d9c6b70-58ae-4f3b-9a15-e06f4b81c7d2'
/** French is the text itself; the other languages come from words/, one at a time. */
const LANGS = A.words('Athenaeum.Links')

/** The French text is its name. */
const tr = (s, vars) => { let r = (A.lang() === 'fr' ? null : LANGS[A.lang()]?.[s]) ?? s; if (vars) for (const k of Object.keys(vars)) r = r.split(`{${k}}`).join(String(vars[k])); return r }
const num = n => Number(n).toLocaleString(A.locale())
const many = (n, one, more) => { const kind = new Intl.PluralRules(A.locale()).select(n), few = kind === 'few' || kind === 'two' ? LANGS[A.lang()]?.[`${more}|${kind}`] ?? LANGS[A.lang()]?.[`${more}|few`] : null; return few ? few.split('{n}').join(num(n)) : tr(kind === 'one' ? one : more, { n: num(n) }) }
const ago = d => { const s = (Date.now() - new Date(d)) / 1000, f = new Intl.RelativeTimeFormat(A.locale(), { numeric: 'auto' }); return s < 3600 ? f.format(-Math.max(0, Math.round(s / 60)), 'minute') : s < 86400 ? f.format(-Math.round(s / 3600), 'hour') : f.format(-Math.round(s / 86400), 'day') }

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
const ic = name => { const s = h('span.lk-i', { 'aria-hidden': 'true' }); s.innerHTML = ICONS[name] ?? ''; return s }
const btn = (name, i, run, look = 'btn-ghost', more = {}) => h(`button.btn.${look}`, { type: 'button', onclick: run, ...more }, i && ic(i), name)
/** What the server says, in the language of the page. A number in it is a value. */
const said = text => { const n = /\d+/.exec(text ?? '')?.[0], known = tr(text); return !text ? tr('Le serveur ne répond pas.') : known !== text || !n ? known : tr(text.replace(n, '{n}'), { n }) }
const oops = e => A.toast(said(e?.message), 'error')
const doing = async f => { try { return await f() } catch (e) { oops(e); return undefined } }

let known = null, page = null
const load = async () => { known = await A.api.get(`${API}/`); A.refresh(); if (page?.isConnected) draw(); return known }
const field = (name, el, help) => h('label.lk-field', h('span.label', name), el, help && h('small', help))

// ------------------------------------------------------------------ the news

const KINDS = { new: ['Les nouveaux tomes et épisodes de ce que je suis', 'Avec la cloche de chaque page.'], arrived: ['Les livres que j\'ai demandés, quand ils arrivent', ''], asked: ['Les demandes des autres', ''], security: ['Un compte à regarder', 'Trop de mots de passe ratés.'], scan: ['Des fichiers que le scan n\'a pas pu lire', ''], quay: ['Des fichiers sur le quai', ''] }
/** What each way needs. A key is typed by the person, here, and never comes back to the page. */
const WAYS = {
  browser: { name: 'Ce navigateur', text: 'Un avis sur cet appareil, même quand le site est fermé.', fields: [] },
  ntfy: { name: 'ntfy', text: 'L\'app gratuite ntfy, avec un sujet que vous inventez.', fields: [['url', 'Serveur', 'https://ntfy.sh', 'Le vôtre, ou celui de ntfy.'], ['to', 'Sujet', 'mes-livres-7f3k', 'Long et difficile à deviner : qui le connaît peut lire vos avis.'], ['secret', 'Jeton (facultatif)', '', '']] },
  telegram: { name: 'Telegram', text: 'Un robot à vous, créé en une minute avec @BotFather.', fields: [['secret', 'Clé du robot', '', 'BotFather vous la donne.'], ['to', 'Numéro de la conversation', '', 'Écrivez d\'abord à votre robot ; @userinfobot vous dit votre numéro.']] },
  discord: { name: 'Discord', text: 'Un salon de votre serveur, par un webhook.', fields: [['secret', 'Adresse du webhook', 'https://discord.com/api/webhooks/…', 'Dans le salon : Paramètres, Intégrations, Webhooks.']] },
  pushover: { name: 'Pushover', text: 'L\'app Pushover, sur le téléphone.', fields: [['to', 'Clé de l\'utilisateur', '', ''], ['secret', 'Clé de l\'application', '', '']] },
  mail: { name: 'Courriel', text: 'Un court message à votre adresse.', fields: [['to', 'Adresse', 'moi@exemple.com', '']], mail: true },
  webhook: { name: 'Webhook', text: 'Du JSON à une adresse, pour Home Assistant et les autres.', fields: [['url', 'Adresse', 'https://…', ''], ['secret', 'Jeton (facultatif)', '', 'Envoyé dans « Authorization: Bearer ».']] },
}
const canBrowser = () => 'serviceWorker' in navigator && 'PushManager' in window && 'Notification' in window && isSecureContext

/** Asks the browser for the right to tell something, and for the address where it can be told. */
async function subscribe() {
  if (await Notification.requestPermission() !== 'granted') throw new Error(tr('Ce navigateur n\'a pas donné sa permission.'))
  const reg = await Promise.race([A.worker ? A.worker() : navigator.serviceWorker.ready, new Promise((_, no) => setTimeout(() => no(new Error(tr('Ce navigateur ne sait pas recevoir d\'avis ici.'))), 8000))])
  const raw = atob(known.browserKey.replace(/-/g, '+').replace(/_/g, '/')), key = Uint8Array.from(raw, c => c.charCodeAt(0))
  const old = await reg.pushManager.getSubscription(); if (old) await old.unsubscribe().catch(() => {})
  const s = (await reg.pushManager.subscribe({ userVisibleOnly: true, applicationServerKey: key })).toJSON()
  return { type: 'browser', url: s.endpoint, secret: `${s.keys.p256dh} ${s.keys.auth}`, name: (/(Edg|Firefox|Chrome|Safari)/.exec(navigator.userAgent)?.[1] ?? tr('Navigateur')).replace('Edg', 'Edge') + (/Android|iPhone|iPad/.test(navigator.userAgent) ? ` · ${/Android/.test(navigator.userAgent) ? 'Android' : 'iPhone'}` : '') }
}

const kinds = (list, on) => h('div.lk-kinds', list.map(k => h('label', h('input', { type: 'checkbox', checked: on.has(k), onchange: e => { if (e.target.checked) on.add(k); else on.delete(k) } }), h('span', tr(KINDS[k][0]), KINDS[k][1] && h('small', tr(KINDS[k][1]))))))
const allKinds = () => Object.keys(KINDS).filter(k => k === 'new' || k === 'arrived' || known.admin)

function addWay() {
  A.ui.dialog({
    title: tr('Être prévenu'), wide: true,
    render: (el, close) => {
      const box = h('div'); el.append(box)
      const send = async body => { const r = await doing(() => A.api.post(`${API}/channels`, { ...body, language: A.lang() })); if (!r) return; close(); await load(); A.toast(r.error ? tr('Gardé, mais l\'essai n\'est pas parti : {why}', { why: said(r.error) }) : tr('Un essai vient de partir.'), r.error ? 'error' : 'ok', 5000) }
      const ask = type => {
        const w = WAYS[type], put = {}, on = new Set(allKinds())
        box.replaceChildren(h('form.lk-form', { onsubmit: e => { e.preventDefault(); void send({ type, name: tr(w.name), kinds: [...on], ...Object.fromEntries(w.fields.map(([k]) => [k, put[k].value.trim()])) }) } }, h('p.lk-dim', tr(w.text)),
          w.fields.map(([k, name, place, help]) => field(tr(name), put[k] = h('input.input', { type: k === 'secret' ? 'password' : 'text', autocomplete: 'off', placeholder: place, value: k === 'url' && type === 'ntfy' ? 'https://ntfy.sh' : '' }), help && tr(help))),
          h('span.label', tr('Me prévenir pour')), kinds(allKinds(), on), h('div.lk-foot', btn(tr('Retour'), null, choose), h('button.btn.btn-primary', { type: 'submit' }, tr('Brancher et essayer')))))
        box.querySelector('input')?.focus()
      }
      const choose = () => box.replaceChildren(h('div.lk-ways', Object.entries(WAYS).filter(([k, w]) => !w.mail || known.mail).map(([k, w]) => h('button.choice', { type: 'button', disabled: k === 'browser' && !canBrowser(), onclick: () => { if (k !== 'browser') ask(k); else void doing(async () => send({ ...await subscribe(), kinds: allKinds() })) } }, ic(k), h('b', tr(w.name)), h('small', tr(k === 'browser' && !canBrowser() ? 'Il faut une adresse https et un navigateur récent.' : w.text))))))
      choose()
    },
  })
}

function way(c) {
  const on = new Set(c.kinds)
  return h('div.lk-line', { 'data-off': String(!c.on) }, ic(c.type), h('div.lk-grow', h('b', c.name || tr(WAYS[c.type]?.name ?? c.type)), h('small', c.error ? h('span.lk-bad', said(c.error)) : [c.to && c.type !== 'pushover' && c.to, c.lastAt ? tr('dernier avis {when}', { when: ago(c.lastAt) }) : tr('rien n\'est encore parti')].filter(Boolean).join(' · '))),
    btn(tr('Régler'), null, () => A.ui.dialog({ title: c.name || tr(WAYS[c.type]?.name ?? c.type), render: (el, close) => {
      const secret = WAYS[c.type]?.fields.some(f => f[0] === 'secret') && h('input.input', { type: 'password', autocomplete: 'off', placeholder: c.secret ? '••••••••' : '' })
      el.append(h('div.lk-form', h('span.label', tr('Me prévenir pour')), kinds(allKinds(), on), secret && field(tr('Changer la clé'), secret), h('div.lk-foot',
        btn(tr('Débrancher'), 'trash', async () => { await doing(() => A.api.del(`${API}/channels/${c.id}`)); close(); void load() }, 'btn-danger'), btn(tr('Essayer'), 'send', async () => { const r = await doing(() => A.api.post(`${API}/channels/${c.id}/try`, {})); if (r) A.toast(r.error ? said(r.error) : tr('Un essai vient de partir.'), r.error ? 'error' : 'ok', 4500) }), btn(tr(c.on ? 'Mettre en pause' : 'Reprendre'), null, async () => { await doing(() => A.api.put(`${API}/channels/${c.id}`, { on: !c.on })); close(); void load() }),
        btn(tr('Enregistrer'), 'check', async () => { if (await doing(() => A.api.put(`${API}/channels/${c.id}`, { kinds: [...on], secret: secret?.value || undefined }))) { close(); void load() } }, 'btn-primary'))))
    } })))
}

// ------------------------------------------------------------------ books by mail

function addAddress(after) {
  A.ui.dialog({ title: tr('Une adresse'), render: (el, close) => {
    const name = h('input.input', { placeholder: tr('Mon Kindle'), maxlength: 60 }), mail = h('input.input', { type: 'email', placeholder: 'nom_123@kindle.com', required: true })
    el.append(h('form.lk-form', { onsubmit: async e => { e.preventDefault(); const a = await doing(() => A.api.post(`${API}/addresses`, { name: name.value, mail: mail.value })); if (!a) return; close(); await load(); after?.(a) } }, field(tr('Nom'), name), field(tr('Adresse'), mail, tr('Celle du Kindle est dans les réglages de votre compte Amazon. Il faut aussi y approuver l\'adresse qui envoie.')), h('div.lk-foot', h('button.btn.btn-primary', { type: 'submit' }, tr('Ajouter')))))
    name.focus()
  } })
}
async function mail(items) {
  const go = async a => { A.toast(tr('Envoi à {name}…', { name: a.name }), 'ok', 4000); const r = await doing(() => A.api.post(`${API}/mail`, { address: a.id, items })); if (!r) return; const bad = r.find(x => x.error), good = r.filter(x => !x.error).length; A.toast(bad ? bad.error : many(good, '{n} livre parti à {name}.', '{n} livres partis à {name}.').replace('{name}', a.name), bad ? 'error' : 'ok', 5000); void load() }
  if (!known.addresses.length) return addAddress(a => void go(a))
  if (known.addresses.length === 1) return go(known.addresses[0])
  A.ui.dialog({ title: tr('À quelle adresse ?'), render: (el, close) => el.append(h('div.lk-form', known.addresses.map(a => btn(`${a.name} · ${a.mail}`, 'mail', () => { close(); void go(a) })))) })
}

// ------------------------------------------------------------------ the services

function service(key, name, text, where, link, old) {
  const s = known[key]
  const connect = () => A.ui.dialog({ title: name, render: (el, close) => {
    const input = h('input.input', { type: 'password', autocomplete: 'off', required: true }), all = h('input', { type: 'checkbox' })
    el.append(h('form.lk-form', { onsubmit: async e => { e.preventDefault(); if (await doing(() => A.api.put(`${API}/${key}`, { key: input.value, old: all.checked }))) { close(); void load(); A.toast(tr('Branché.'), 'ok') } } }, field(tr('Votre clé'), input, h('span', tr(where), ' ', h('a', { href: link, target: '_blank', rel: 'noreferrer' }, new URL(link).host))), h('label.lk-check', all, tr(old)), h('div.lk-foot', h('button.btn.btn-primary', { type: 'submit' }, tr('Brancher')))))
    input.focus()
  } })
  return h('div.lk-line', ic(key === 'hardcover' ? 'book' : 'quote'), h('div.lk-grow', h('b', name, s?.name && h('i', ` ${s.name}`)), h('small', s?.error ? h('span.lk-bad', said(s.error)) : s ? [s.lastAt ? tr('à jour {when}', { when: ago(s.lastAt) }) : tr('commence…'), s.count > 0 && many(s.count, '{n} chose envoyée', '{n} choses envoyées')].filter(Boolean).join(' · ') : tr(text))),
    s ? btn(tr('Débrancher'), null, async () => { await doing(() => A.api.put(`${API}/${key}`, {})); void load() }) : btn(tr('Brancher'), 'plus', connect))
}

const section = (title, text, ...inside) => h('section.surface.lk-card', h('header', h('h2', title), text && h('p.lk-dim', text)), ...inside)
function draw() {
  const k = known
  page.replaceChildren(h('header.lk-head', h('h1.page-title', tr('Mes liens')), h('p.lk-dim', tr('Rien ne sort du serveur tant que vous n\'avez rien branché. Vos clés restent ici et ne reviennent jamais dans la page.'))),
    section(tr('Être prévenu'), tr('Un avis hors du site quand il se passe quelque chose pour vous.'), h('div.lk-lines', k.channels.map(way)), k.admin && !k.address && k.channels.length > 0 && h('p.lk-warn', tr('Pour que les avis mènent au bon livre, écrivez l\'adresse du site dans Administration, Réglages.')), h('div.lk-row', btn(tr('Ajouter'), 'plus', addWay, k.channels.length ? 'btn-ghost' : 'btn-primary'))),
    section(tr('Livres par courriel'), k.books ? tr('Vers un Kindle, une liseuse ou quelqu\'un. Un livre s\'envoie depuis ses trois points.') : tr(k.mail ? 'Votre compte ne peut pas envoyer de livres.' : 'L\'administrateur doit d\'abord régler le courriel du serveur.'),
      k.books && [h('div.lk-lines', k.addresses.map(a => h('div.lk-line', ic('mail'), h('div.lk-grow', h('b', a.name), h('small', a.mail)), btn('', 'x', async () => { await doing(() => A.api.del(`${API}/addresses/${a.id}`)); void load() }, 'btn-ghost.btn-icon', { title: tr('Retirer'), 'aria-label': tr('Retirer') })))), h('div.lk-row', btn(tr('Ajouter une adresse'), 'plus', () => addAddress())),
        k.sent.length > 0 && h('details.lk-log', h('summary', tr('Déjà envoyés')), h('ul', k.sent.map(s => h('li', h('span', s.title, h('small', ` → ${s.to}`), s.error && h('small.lk-bad', ` ${said(s.error)}`)), h('time', ago(s.at))))))]),
    section(tr('Ce que je lis'), tr('Dit à ceux où vous le gardez aussi. Rien n\'en revient.'), h('div.lk-lines',
      service('hardcover', 'Hardcover', 'À lire, en cours, lu, vos étoiles, et la page où vous en êtes.', 'Dans Hardcover : Réglages, Hardcover API.', 'https://hardcover.app/account/api', 'Envoyer aussi ce que j\'ai déjà lu'),
      service('readwise', 'Readwise', 'Vos passages et vos notes.', 'La page des jetons :', 'https://readwise.io/access_token', 'Envoyer aussi les passages que j\'ai déjà'),
      h('div.lk-line', ic('notes'), h('div.lk-grow', h('b', 'Obsidian'), h('small', tr('Une note en Markdown par livre, avec ses passages.'))), k.vault && h('label.lk-check', h('input', { type: 'checkbox', checked: k.notes, onchange: async e => { await doing(() => A.api.put(`${API}/notes`, { on: e.target.checked })); void load() } }), tr('Dans mon dossier du serveur')), h('a.btn.btn-ghost', { href: `${API}/notes.zip`, download: '' }, ic('download'), tr('Télécharger'))))))
}

function register() {
  A.pages.register('mine', { title: tr('Mes liens'), icon: ICONS.links, menu: false, account: { text: tr('Être prévenu hors du site, envoyer un livre par courriel, et garder vos notes ailleurs aussi.'), button: tr('Régler') }, configures: ID, render: el => { page = h('div.lk'); el.append(page); void load().catch(oops) } })
  const sends = d => known?.books && ((d.type === 'item' && (d.card.format === 'epub' || d.card.format === 'pdf')))
  A.details.registerMenu('mail', d => (sends(d) ? [{ label: tr('Envoyer par courriel'), icon: ICONS.mail, run: () => void mail([d.card.id]) }] : []))
  A.chosen.registerActions('mail', c => (known?.books && c.items.length ? [{ label: tr('Courriel'), title: tr('Envoyer par courriel'), icon: ICONS.mail, run: () => { void mail(c.items); c.close() } }] : []))
}
register(); window.addEventListener('ath:lang', register); void load().catch(() => {})
