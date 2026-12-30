/*
 * Athenaeum Requests: the request page (/p/requests/list), "ask for it" under the search results,
 * and the header button. Runs on window.Athenaeum 1.4; ICONS comes from icons.js.
 */
'use strict'
if (!window.Athenaeum || window.__athRequests) return
window.__athRequests = true
const A = window.Athenaeum.plugin('requests')
// An older server has no plugin pages: nothing to draw on.
if (!A.pages) { console.warn('[Requests] Athenaeum Server 1.6 is needed'); return }

// ================================================================== text (French source, English below, the other languages in lang.js)

const EN = {
  'Demandes': 'Requests', 'Demander un livre': 'Request a book', 'Titre, auteur ou ISBN': 'Title, author or ISBN', 'Chercher': 'Search',
  'Livre': 'Book', 'Livre audio': 'Audiobook', 'BD ou manga': 'Comic or manga', 'Demander : {type}': 'Request: {type}',
  'Mes demandes': 'My requests', 'Toutes les demandes': 'All requests', 'Connexions': 'Connections',
  'Dans la bibliothèque': 'In the library', 'Pas dans la bibliothèque ?': 'Not in the library?', 'Chercher « {q} » ailleurs': 'Look for “{q}” elsewhere',
  'À demander': 'Available to request', 'Recherche chez les sources…': 'Searching the sources…', 'Aucun livre trouvé pour « {q} ».': 'No book found for “{q}”.',
  'Demandé.': 'Requested.', 'Demande envoyée : un administrateur doit l\'accepter.': 'Request sent: an administrator has to accept it.',
  'Attend un administrateur': 'Waiting for an administrator', 'Recherche en cours': 'Searching', 'Pas encore trouvé, la recherche continue': 'Not found yet, still looking',
  'À vérifier': 'Needs a look', 'Téléchargement': 'Downloading', 'Rangement': 'Importing', 'Arrivé': 'Arrived', 'Arrivé, pas encore dans une bibliothèque': 'Arrived, not in a library yet',
  'Échec': 'Failed', 'Refusée': 'Declined', 'Annulée': 'Cancelled', 'Ouvrir': 'Open', 'Accepter': 'Accept', 'Refuser': 'Decline', 'Réessayer': 'Try again',
  'Annuler la demande': 'Cancel the request', 'Retirer de la liste': 'Remove from the list', 'Annuler la demande de « {t} » ?': 'Cancel the request for “{t}”?',
  'par {name}': 'by {name}', 'Aucune demande.': 'No requests.', 'Cherchez un livre ci-dessus pour le demander.': 'Search for a book above to request it.',
  '« {t} » est arrivé.': '“{t}” has arrived.', '{n} livres demandés sont arrivés.': '{n} requested books have arrived.', 'supprimée là-bas': 'deleted there', 'à acheter': 'has to be bought',
  'Rien n\'est encore relié. Donnez l\'adresse et la clé de Shelfarr ou de Readarr dans Administration › Plugins › Athenaeum Requests › Réglages.':
    'Nothing is connected yet. Give the address and key of Shelfarr or Readarr in Administration › Plugins › Athenaeum Requests › Settings.',
  'Les demandes ne sont pas ouvertes pour votre compte.': 'Requests are not open for your account.', 'Les demandes ne sont pas encore disponibles.': 'Requests are not available yet.',
  'Ouvrir les réglages': 'Open the settings', 'Vérifier de nouveau': 'Check again', 'Relié': 'Connected', 'Relié, version {v}': 'Connected, version {v}', 'Pas réglé': 'Not set up',
  'Deuxième Readarr (livres audio)': 'Second Readarr (audiobooks)', 'Prévenir Athenaeum à chaque livre': 'Notify Athenaeum of every book',
  'Readarr prévient Athenaeum dès qu\'un livre arrive.': 'Readarr notifies Athenaeum as soon as a book arrives.',
  'Sans cela, Athenaeum le remarque quand même, un peu plus tard.': 'Without it, Athenaeum still notices, a little later.', 'Readarr est relié.': 'Readarr is connected.',
  'Athenaeum comme bibliothèque de Shelfarr': 'Athenaeum as the library of Shelfarr',
  'Shelfarr sait alors quels livres vous avez déjà et fait mettre la bibliothèque à jour après chaque arrivée. Dans Shelfarr : Settings › Library Platform › Audiobookshelf, collez ceci :':
    'Shelfarr then knows which books you already have and has the library updated after each arrival. In Shelfarr: Settings › Library Platform › Audiobookshelf, paste this:',
  'Adresse': 'Address', 'Clé': 'Key', 'Copier': 'Copy', 'Copié.': 'Copied.', 'Choisissez ensuite, dans Shelfarr, la bibliothèque de chaque sorte de livre.': 'Then choose, in Shelfarr, the library for each kind of book.',
  'Shelfarr prévient Athenaeum': 'Shelfarr notifies Athenaeum', 'Dans Shelfarr : Settings › Webhook Notifications, activez-les et collez ceci :': 'In Shelfarr: Settings › Webhook Notifications, turn them on and paste this:',
  'Jeton': 'Token', 'Nouvelle clé': 'New key', 'Faire une nouvelle clé ? L\'ancienne cesse de fonctionner : il faudra la remplacer dans Shelfarr et relier Readarr de nouveau.': 'Make a new key? The old one stops working: you will have to replace it in Shelfarr and connect Readarr again.',
  'Dossiers donnés à Shelfarr': 'Folders given to Shelfarr', 'Ils doivent être ceux que Shelfarr voit. S\'il est dans Docker, faites correspondre les dossiers dans les réglages du plugin.':
    'They must be the ones Shelfarr sees. If it runs in Docker, match the folders in the plugin settings.',
  'Qui cherche quoi': 'Who looks for what', 'personne': 'nobody', 'Aucune bibliothèque.': 'No library.', 'Fermer': 'Close', 'Erreur': 'Error',
  // From the server
  'Shelfarr ne répond pas.': 'Shelfarr does not answer.', 'Readarr ne répond pas.': 'Readarr does not answer.', 'Shelfarr met trop de temps à répondre.': 'Shelfarr takes too long to answer.', 'Readarr met trop de temps à répondre.': 'Readarr takes too long to answer.',
  'Shelfarr refuse la clé.': 'Shelfarr refuses the key.', 'Readarr refuse la clé.': 'Readarr refuses the key.', 'Shelfarr a refusé.': 'Shelfarr refused.', 'Readarr a refusé.': 'Readarr refused.',
  'La clé de Shelfarr n\'a pas les droits nécessaires.': 'The Shelfarr key does not have the rights it needs.', 'La clé de Readarr n\'a pas les droits nécessaires.': 'The Readarr key does not have the rights it needs.',
  'Ce n\'est pas Shelfarr qui répond à cette adresse.': 'Something other than Shelfarr answers at this address.', 'Ce n\'est pas Readarr qui répond à cette adresse.': 'Something other than Readarr answers at this address.',
  'L\'adresse de Shelfarr n\'est pas valide.': 'The address of Shelfarr is not valid.', 'L\'adresse de Readarr n\'est pas valide.': 'The address of Readarr is not valid.',
  'Shelfarr ne connaît plus cette demande.': 'Shelfarr no longer knows this request.', 'Readarr ne connaît plus cette demande.': 'Readarr no longer knows this request.',
  'Shelfarr ne trouve pas le compte à qui attribuer la demande : indiquez-le dans les réglages du plugin.': 'Shelfarr cannot find the account for this request: name it in the plugin settings.',
  'Readarr ne surveille pas cet auteur : activez-le dans Readarr.': 'Readarr does not monitor this author: turn it on in Readarr.',
  'Readarr n\'a pas de dossier racine.': 'Readarr has no root folder.', 'Readarr n\'a pas ce dossier racine.': 'Readarr does not have this root folder.', 'Readarr n\'a pas ce profil.': 'Readarr does not have this profile.', 'Readarr n\'a pas de profil.': 'Readarr has no profile.',
  'Readarr n\'a pas de connexion « Webhook ».': 'Readarr has no “Webhook” connection.', 'Les demandes sont réservées aux administrateurs.': 'Requests are for administrators only.',
  'Cette recherche a expiré : cherchez le livre à nouveau.': 'This search has expired: search for the book again.', 'Demande invalide.': 'Invalid request.',
  'Ce livre est déjà dans la bibliothèque.': 'This book is already in the library.', 'Ce livre est déjà demandé.': 'This book has already been requested.',
}
const tr = (s, vars) => {
  const l = A.lang()
  let r = l === 'fr' ? s : LANGS[l]?.[s] ?? EN[s] ?? s
  if (vars) for (const k of Object.keys(vars)) r = r.split(`{${k}}`).join(String(vars[k]))
  return r
}

// ================================================================== small tools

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
const API = 'api/plugins/requests'
const errorText = e => [tr(e?.message || 'Erreur'), e?.detail].filter(Boolean).join(' ')
const fail = e => A.toast(errorText(e), 'error', 6000)
/** Runs a button's work once at a time, with its errors shown. */
const busy = work => async ev => {
  const b = ev.currentTarget
  if (b.disabled) return
  b.disabled = true
  try { await work() } catch (e) { fail(e) } finally { b.disabled = false }
}
const spinner = text => h('div', { class: 'rq-wait', role: 'status' }, h('span', { class: 'rq-spin' }), text)
const TYPES = { ebook: ['Livre', 'book-text'], audiobook: ['Livre audio', 'headphones'], comicbook: ['BD ou manga', 'layers'], manga: ['Manga', 'layers'] }
/** Once an application looks for manga, "comic" means only comics. */
const typeName = t => tr(t === 'comicbook' && state?.types.includes('manga') ? 'BD' : TYPES[t][0])
const STATUS = {
  waiting: ['Attend un administrateur', 'hourglass', 'warn'], searching: ['Recherche en cours', 'search', ''], notfound: ['Pas encore trouvé, la recherche continue', 'clock', ''],
  attention: ['À vérifier', 'triangle-alert', 'warn'], downloading: ['Téléchargement', 'download', 'on'], importing: ['Rangement', 'download', 'on'],
  arrived: ['Arrivé', 'check', 'good'], failed: ['Échec', 'triangle-alert', 'bad'], declined: ['Refusée', 'x', 'bad'], cancelled: ['Annulée', 'x', ''],
}
const isOpen = s => ['waiting', 'searching', 'notfound', 'attention', 'downloading', 'importing'].includes(s)
function chip(status, title, text) {
  const [label, ic, tone] = STATUS[status] || STATUS.searching
  return h('span', { class: `rq-chip ${tone ? 'rq-' + tone : ''}`, svg: ic, title }, h('span', {}, text || tr(label)))
}
const cover = (src, type) => src
  ? h('img', { class: 'rq-cover', src, alt: '', loading: 'lazy', referrerPolicy: 'no-referrer', onerror: ev => ev.currentTarget.replaceWith(cover(null, type)) })
  : h('span', { class: 'rq-cover rq-nocover', svg: (TYPES[type] || TYPES.ebook)[1] })

// ================================================================== state, header button

let state = null
let told = new Set()
const listeners = new Set()
const changed = () => listeners.forEach(f => f())

async function loadState() {
  state = await A.api.get(`${API}/state`)
  const show = state.canAsk && state.types.length > 0 || A.me()?.isAdmin
  if (show) {
    const open = () => A.navigate('/p/requests/list')
    A.header.register('open', { label: tr('Demandes'), icon: ICONS['book-plus'], badge: state.waiting + state.arrived.length, run: open })
    A.pages.register('list', { title: tr('Demandes'), icon: ICONS['book-plus'], badge: state.waiting + state.arrived.length, render: page })
  }
  const fresh = state.arrived.filter(r => !told.has(r.id))
  if (fresh.length) {
    fresh.forEach(r => told.add(r.id))
    A.toast(fresh.length === 1 ? tr('« {t} » est arrivé.', { t: fresh[0].title }) : tr('{n} livres demandés sont arrivés.', { n: fresh.length }), 'ok', 6000)
  }
}
const refreshState = () => loadState().catch(() => {})

// ================================================================== search results

async function ask(result, type, done) {
  const r = await A.api.post(API, { offer: result.offers[type].id, type })
  result.have[type] = { status: r.status }
  A.toast(r.status === 'waiting' ? tr('Demande envoyée : un administrateur doit l\'accepter.') : tr('Demandé.'), 'ok', 4000)
  done(); changed(); refreshState()
}

function resultCard(result) {
  const box = h('div', { class: 'rq-act' })
  const draw = () => box.replaceChildren(...Object.keys(TYPES).filter(t => result.offers[t]).map(t => {
    const have = result.have[t]
    if (have?.itemId || have?.seriesId) return h('button', { class: 'rq-chip rq-good', svg: 'book-open', onclick: () => A.navigate(have.itemId ? `/item/${have.itemId}` : `/series/${have.seriesId}`) }, `${typeName(t)} : ${tr('Ouvrir')}`)
    if (have?.status) return chip(have.status, have.by ? tr('par {name}', { name: have.by }) : null, `${typeName(t)} : ${tr(STATUS[have.status][0])}`)
    return h('button', { class: 'btn btn-ghost rq-ask', svg: TYPES[t][1], 'aria-label': tr('Demander : {type}', { type: typeName(t) }) + ` (${result.title})`, onclick: busy(() => ask(result, t, draw)) }, typeName(t))
  }))
  draw()
  return h('article', { class: 'surface rq-card' }, cover(result.cover, Object.keys(result.offers)[0]),
    h('div', { class: 'rq-text' }, h('h3', {}, result.title), h('p', {}, [result.author, result.year].filter(Boolean).join(', ')), result.series && h('p', { class: 'rq-series' }, result.series),
      (result.parts || result.source && Object.keys(result.offers).some(t => t === 'manga' || t === 'comicbook' || result.offers[t].service === 'free')) && h('p', { class: 'rq-from' }, [result.source, result.parts && tr(result.parts === 1 ? '1 numéro' : '{n} numéros', { n: result.parts })].filter(Boolean).join(', ')), box))
}

/** Asks the services for `q` and draws the cards into `el`. */
async function searchInto(el, q, alive) {
  el.replaceChildren(spinner(tr('Recherche chez les sources…')))
  try {
    const list = await A.api.get(`${API}/search?q=${encodeURIComponent(q)}`)
    if (!alive()) return
    el.replaceChildren(list.length ? h('div', { class: 'rq-grid' }, list.map(resultCard)) : h('p', { class: 'rq-empty' }, tr('Aucun livre trouvé pour « {q} ».', { q })))
  } catch (e) { if (alive()) el.replaceChildren(h('p', { class: 'rq-error', role: 'alert' }, errorText(e))) }
}

// Under the search of the libraries: at once when they have nothing, else behind a button.
A.search.registerSection('ask', (el, { q, found }) => {
  let on = true
  const start = async () => {
    if (!state) await loadState().catch(() => {})
    if (!on || !state?.canAsk || !state.types.length || q.trim().length < 2) return
    const out = h('div', {})
    const go = () => { button.remove(); void searchInto(out, q, () => on) }
    const button = h('button', { class: 'btn btn-ghost', svg: 'search', onclick: go }, tr('Chercher « {q} » ailleurs', { q }))
    el.append(h('section', { class: 'rq-section' }, h('h2', { class: 'rq-h2' }, tr(found ? 'Pas dans la bibliothèque ?' : 'À demander')), found ? button : null, out))
    if (!found) go()
  }
  void start()
  return () => { on = false }
})

// ================================================================== the page

function page(root, at) {
  // /p/requests/list/discover, or /p/requests/list/ask/<words>
  const [side, ...words] = (at?.rest ?? '').split('/')
  let on = true, tab = ['discover', 'feeds', 'links', 'all'].includes(side) ? side : 'mine', timer
  const admin = !!A.me()?.isAdmin
  const alive = () => on
  const results = h('div', { class: 'rq-results' }), body = h('div', {}), tabs = h('div', { class: 'rq-tabs', role: 'tablist' })
  const input = h('input', { class: 'input', type: 'search', placeholder: tr('Titre, auteur ou ISBN'), 'aria-label': tr('Titre, auteur ou ISBN'), enterKeyHint: 'search' })
  const form = h('form', { class: 'rq-form', onsubmit: ev => { ev.preventDefault(); if (input.value.trim().length > 1) void searchInto(results, input.value.trim(), alive); else results.replaceChildren() } },
    input, h('button', { class: 'btn btn-primary', svg: 'search', type: 'submit' }, h('span', { class: 'rq-wide' }, tr('Chercher'))))
  const head = h('div', {})

  const drawHead = () => {
    const ready = state?.types.length > 0
    head.replaceChildren(ready && state.canAsk ? h('div', {}, form, results)
      : h('p', { class: 'surface rq-note' }, tr(!ready && admin ? 'Rien n\'est encore relié. Ouvrez Connexions, ci-dessous, pour choisir où chercher.'
        : ready ? 'Les demandes ne sont pas ouvertes pour votre compte.' : 'Les demandes ne sont pas encore disponibles.'),
        !ready && admin && h('button', { class: 'btn btn-primary', svg: 'plug', onclick: () => { tab = 'links'; drawTabs(); void drawBody(true) } }, tr('Connexions'))))
  }
  const drawTabs = () => {
    const list = admin ? [['mine', 'Mes demandes'], ['discover', 'Découvrir'], ['all', 'Toutes les demandes', state?.waiting], ['feeds', 'Abonnements'], ['links', 'Connexions']] : [['mine', 'Mes demandes'], ...(state?.canAsk ? [['discover', 'Découvrir']] : [])]
    tabs.replaceChildren(...list.map(([k, label, n]) => h('button', { class: `rq-tab ${tab === k ? 'on' : ''}`, role: 'tab', 'aria-selected': String(tab === k), onclick: () => { tab = k; drawTabs(); void drawBody(true) } }, tr(label), n ? h('span', { class: 'rq-count' }, n) : null)))
  }
  let shown = ''
  async function drawBody(wait) {
    clearTimeout(timer)
    const now = tab
    if (wait) { shown = ''; body.replaceChildren(spinner('')) }
    try {
      if (now === 'discover') { await discoverTab(body, () => on && tab === now, q => { input.value = q; void searchInto(results, q, alive); window.scrollTo({ top: 0, behavior: 'smooth' }) }); return }
      if (now === 'feeds') { const f = await A.api.get(`${API}/feeds`); if (on && tab === now) body.replaceChildren(feedsTab(f, alive, () => { if (on && tab === 'feeds') void drawBody() })); return }
      if (now === 'links') { const c = await A.api.get(`${API}/connect`); if (on && tab === now) body.replaceChildren(connections(c, async () => { await drawBody(true); await refreshState(); drawHead() })); return }
      const list = await A.api.get(`${API}/${now === 'all' ? '?all=true' : ''}`)
      if (!on || tab !== now) return
      // Redrawn only when something changed, so a button never moves under a finger.
      const key = JSON.stringify([now, A.lang(), list])
      if (key !== shown) {
        shown = key
        body.replaceChildren(list.length ? h('div', { class: 'rq-list' }, list.map(r => row(r, now === 'all', admin, () => { void drawBody(); void refreshState().then(drawTabs) })))
          : h('p', { class: 'rq-empty' }, tr('Aucune demande.'), ' ', now === 'mine' && state?.canAsk && state.types.length ? tr('Cherchez un livre ci-dessus pour le demander.') : ''))
      }
      if (list.some(r => r.mine && r.status === 'arrived' && r.itemId)) { await A.api.post(`${API}/seen`); void refreshState() }
      if (list.some(r => isOpen(r.status) || r.status === 'arrived' && !r.itemId)) timer = setTimeout(() => { if (on) void drawBody() }, 12000)
    } catch (e) { if (on && tab === now) body.replaceChildren(h('p', { class: 'rq-error', role: 'alert' }, errorText(e))) }
  }

  root.append(h('div', { class: 'rq-page' }, h('h1', { class: 'rq-h1' }, tr('Demandes')), head, tabs, body))
  const onChange = () => { if (tab === 'mine' || tab === 'all') void drawBody() }
  listeners.add(onChange)
  if (side === 'ask' && words.length) input.value = decodeURIComponent(words.join('/'))
  drawHead(); drawTabs(); void drawBody(true)
  void refreshState().then(() => { if (on) { if (!form.isConnected || !state?.types.length) drawHead(); drawTabs(); if (side === 'ask' && input.value.trim().length > 1 && state?.canAsk) void searchInto(results, input.value.trim(), alive) } })
  return () => { on = false; clearTimeout(timer); listeners.delete(onChange) }
}

function row(r, everyone, admin, reload) {
  const act = (method, path, text, ic, kind = 'btn-ghost') => h('button', { class: `btn ${kind} rq-small`, svg: ic, onclick: busy(async () => { await A.api[method](`${API}/${r.id}${path}`); await reload() }) }, text)
  const words = { deleted: tr('supprimée là-bas'), awaiting_purchase: tr('à acheter'), unwanted: tr('Mylar3 ne cherche que les numéros voulus : dans ses réglages, faites-lui vouloir tous les numéros d\'une nouvelle série.'), source: tr('la source ne répond pas') }
  const date = new Date(/Z$/.test(r.createdAt) ? r.createdAt : `${r.createdAt}Z`).toLocaleDateString(A.locale?.() ?? (A.lang() === 'fr' ? 'fr-CA' : 'en-CA'), { day: 'numeric', month: 'long' })
  const buttons = []
  if (r.itemId) buttons.push(h('button', { class: 'btn btn-primary rq-small', svg: 'book-open', onclick: () => A.navigate(`/item/${r.itemId}`) }, tr('Ouvrir')))
  if (admin && everyone && r.status === 'waiting') buttons.push(act('post', '/approve', tr('Accepter'), 'check', 'btn-primary'), act('post', '/decline', tr('Refuser'), 'x'))
  else if (admin && ['failed', 'notfound', 'attention', 'cancelled'].includes(r.status)) buttons.push(act('post', '/retry', tr('Réessayer'), 'refresh-cw'))
  else if (admin && everyone && r.status === 'declined') buttons.push(act('post', '/approve', tr('Accepter'), 'check'))
  const label = tr(isOpen(r.status) ? 'Annuler la demande' : 'Retirer de la liste')
  buttons.push(h('button', { class: 'btn btn-ghost btn-icon rq-small', svg: isOpen(r.status) ? 'x' : 'trash-2', title: label, 'aria-label': label, onclick: busy(async () => {
    if (isOpen(r.status) && !confirm(tr('Annuler la demande de « {t} » ?', { t: r.title }))) return
    await A.api.del(`${API}/${r.id}`); await reload()
  }) }))
  return h('article', { class: 'surface rq-row' }, cover(r.cover, r.type),
    h('div', { class: 'rq-text' }, h('h3', {}, r.title), h('p', {}, [r.author, typeName(r.type), date, everyone && tr('par {name}', { name: r.userName })].filter(Boolean).join(', ')),
      h('div', { class: 'rq-state' }, chip(r.status, null, r.status === 'arrived' && !r.itemId ? tr('Arrivé, pas encore dans une bibliothèque') : null), r.detail && h('span', { class: 'rq-detail' }, words[r.detail] || tr(r.detail)))),
    h('div', { class: 'rq-buttons' }, buttons))
}

// ================================================================== connections (administrators)

function connections(c, reload) {
  const NAMES = { shelfarr: 'Shelfarr', readarr: 'Readarr', readarrAudio: tr('Deuxième Readarr (livres audio)'), ...Object.fromEntries(c.known.map(a => [a.id, a.name])) }
  const copyRow = (label, value) => h('div', { class: 'rq-copy' }, h('span', { class: 'rq-copy-l' }, label), h('code', {}, value),
    h('button', { class: 'btn btn-ghost btn-icon rq-small', svg: 'copy', title: tr('Copier'), 'aria-label': `${tr('Copier')} : ${label}`, onclick: () => copy(value) }))
  const card = s => h('section', { class: 'surface rq-box' },
    h('div', { class: 'rq-box-head' }, h('h3', {}, NAMES[s.id]), !s.set ? h('span', { class: 'rq-chip' }, tr('Pas réglé')) : s.ok ? h('span', { class: 'rq-chip rq-good', svg: 'check' }, s.version ? tr('Relié, version {v}', { v: s.version }) : tr('Relié')) : h('span', { class: 'rq-chip rq-bad', svg: 'triangle-alert' }, tr(s.error))),
    s.detail && h('p', { class: 'rq-detail' }, s.detail),
    s.ok && s.hook === true && h('p', {}, tr('Readarr prévient Athenaeum dès qu\'un livre arrive.')),
    s.ok && s.hook === false && [h('button', { class: 'btn btn-primary rq-small', svg: 'plug', onclick: busy(async () => { await A.api.post(`${API}/connect/${s.id}`); A.toast(tr('Readarr est relié.'), 'ok'); await reload() }) }, tr('Prévenir Athenaeum à chaque livre')),
      h('p', { class: 'rq-detail' }, tr('Sans cela, Athenaeum le remarque quand même, un peu plus tard.'))])
  const kinds = { ebook: 'Livre', audiobook: 'Livre audio', comicbook: 'BD', manga: 'Manga' }
  return h('div', { class: 'rq-connect' },
    h('div', { class: 'rq-bar' }, h('button', { class: 'btn btn-ghost rq-small', svg: 'refresh-cw', onclick: busy(reload) }, tr('Vérifier de nouveau')), h('button', { class: 'btn btn-ghost rq-small', onclick: () => A.navigate('/admin/plugins') }, tr('Ouvrir les réglages'))),
    h('div', { class: 'rq-boxes' }, c.services.filter(s => s.set).map(card),
      h('section', { class: 'surface rq-box' }, h('h3', {}, tr('Qui cherche quoi')), Object.keys(kinds).map(k => whoLooks(k, tr(kinds[k]), c, NAMES, reload)))),
    freeBox(c, reload), appsBox(c, reload),
    h('details', { class: 'surface rq-box rq-more' }, h('summary', {}, tr('Shelfarr et Readarr : livres et livres audio')),
     h('p', {}, tr('Donnez l\'adresse et la clé de Shelfarr ou de Readarr dans Administration › Plugins › Athenaeum Requests › Réglages.')), h('h3', {}, tr('Athenaeum comme bibliothèque de Shelfarr')),
      h('p', {}, tr('Shelfarr sait alors quels livres vous avez déjà et fait mettre la bibliothèque à jour après chaque arrivée. Dans Shelfarr : Settings › Library Platform › Audiobookshelf, collez ceci :')),
      copyRow(tr('Adresse'), c.address), copyRow(tr('Clé'), c.key), h('p', {}, tr('Choisissez ensuite, dans Shelfarr, la bibliothèque de chaque sorte de livre.')),
      h('h4', {}, tr('Dossiers donnés à Shelfarr')), h('p', { class: 'rq-detail' }, tr('Ils doivent être ceux que Shelfarr voit. S\'il est dans Docker, faites correspondre les dossiers dans les réglages du plugin.')),
      c.libraries.length ? h('ul', { class: 'rq-folders' }, c.libraries.map(l => h('li', {}, h('strong', {}, l.name), l.folders.map(f => h('code', {}, f))))) : h('p', {}, tr('Aucune bibliothèque.')),
     h('h3', {}, tr('Shelfarr prévient Athenaeum')), h('p', {}, tr('Dans Shelfarr : Settings › Webhook Notifications, activez-les et collez ceci :')),
      copyRow('URL', c.shelfarrHook), copyRow(tr('Jeton'), c.key),
      h('button', { class: 'btn btn-ghost rq-small', svg: 'refresh-cw', onclick: busy(async () => {
        if (!confirm(tr('Faire une nouvelle clé ? L\'ancienne cesse de fonctionner : il faudra la remplacer dans Shelfarr et relier Readarr de nouveau.'))) return
        await A.api.post(`${API}/key`); await reload()
      }) }, tr('Nouvelle clé'))))
}

/** The clipboard API needs https; on http://192.168.x.x the old way still works. */
async function copy(text) {
  try { await navigator.clipboard.writeText(text) }
  catch {
    const area = h('textarea', { value: text, style: 'position:fixed;opacity:0' })
    document.body.append(area); area.select(); document.execCommand('copy'); area.remove()
  }
  A.toast(tr('Copié.'), 'ok', 1500)
}

// ================================================================== start

void refreshState()
setInterval(() => { if (!document.hidden) void refreshState() }, 60000)
document.addEventListener('visibilitychange', () => { if (!document.hidden) void refreshState() })
