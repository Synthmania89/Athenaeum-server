/*
 * Athenaeum Discord 1.0.1: tells the server what is being read or played here, and draws the page where each person links their
 * account and arranges their card (/p/discord/me). Runs on window.Athenaeum 2.1; ICONS comes from icons.js, LANGS from lang.js.
 */
'use strict'
if (!window.Athenaeum || window.__athDiscord) return
window.__athDiscord = true
const A = window.Athenaeum.plugin('discord')
/** French is the text itself; the other languages come from words/, one at a time. */
const LANGS = A.words('Athenaeum.Discord')
const API = 'api/plugins/discord'
const ID = '9c4e2b71-0d5a-4f83-b6e9-51c7a8f2d034'

const tr = (s, vars) => {
  const l = A.lang()
  let r = l === 'fr' ? s : LANGS[l]?.[s] ?? s
  if (vars) for (const k of Object.keys(vars)) r = r.split(`{${k}}`).join(String(vars[k]))
  return r
}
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
const errorText = e => tr(e?.message || 'Erreur')
const busy = work => async ev => { const b = ev.currentTarget; if (b.disabled) return; b.disabled = true; try { await work() } catch (e) { A.toast(errorText(e), 'error', 6000) } finally { b.disabled = false } }

// ================================================================== what happens here, told to the server

let state = null, last = null, wait = 0
const zone = () => new Date().getTimezoneOffset()

function current() {
  const p = A.player.state(), r = A.reader.state()
  const sound = p?.itemId && {
    item: p.itemId, position: p.position, rate: p.rate, percent: p.duration > 0 ? Math.min(1, p.position / p.duration) : 0,
    chapter: p.chapters?.length > 1 ? p.chapters.filter(c => c.start <= p.position + .5).pop()?.title ?? null : null,
  }
  // Reading and listening together: the voice has the clock, so it is the one that is shown.
  if (sound && p.playing) return { ...sound, doing: 'listen' }
  if (r?.itemId) return { item: r.itemId, doing: 'read', page: r.page, percent: r.percent, chapter: r.chapter ?? null }
  return sound ? { ...sound, doing: 'paused' } : null
}
function send(b, leaving) {
  const body = JSON.stringify({ ...b, lang: A.lang(), timeZone: zone(), address: A.base() })
  return fetch(new URL(`${API}/beat`, document.baseURI), { method: 'POST', credentials: 'same-origin', keepalive: !!leaving, headers: { 'Content-Type': 'application/json' }, body }).catch(() => {})
}
function tell(force) {
  if (!state?.linked) return
  const c = current(), now = Date.now()
  if (!c) { if (last) { send({ item: last.item, doing: 'close' }); last = null } return }
  const key = JSON.stringify([c.item, c.doing, c.chapter, c.rate, c.doing === 'read' ? [c.page, Math.round(c.percent * 400)] : 0])
  // Sound goes on by itself on the card: only a jump is worth a message.
  const jump = last && c.doing === 'listen' && Math.abs(last.position + (now - last.at) / 1000 * (last.rate || 1) - c.position) > 5
  if (last && key === last.key && !jump && !(force && now - last.at > 50000)) return
  // Pages turned one after the other: the last one is enough.
  if (last && now - last.at < 2500 && last.item === c.item && last.doing === c.doing) { clearTimeout(wait); wait = setTimeout(() => tell(true), 2600); return }
  if (last && last.item !== c.item) send({ item: last.item, doing: 'close' })
  last = { ...c, key, at: now }
  send(c)
}
A.on('reader', () => tell()); A.on('player', () => tell())
let tick = 0
A.on('player:time', () => { const n = Date.now(); if (n - tick > 2000) { tick = n; tell() } })
// A tab left open behind the others is not somebody reading; sound goes on.
setInterval(() => { if (!document.hidden || last?.doing === 'listen') tell(true) }, 15000)
document.addEventListener('visibilitychange', () => { if (!document.hidden) tell(true) })
window.addEventListener('pagehide', () => { if (state?.linked && last) { send({ item: last.item, doing: 'close' }, true); last = null } })
window.addEventListener('pageshow', () => tell(true))

async function load() {
  state = await A.api.get(`${API}/state`)
  const show = state.may && (state.ready || A.me()?.isAdmin) || state.linked
  if (show) {
    // The card of the plugin in the administration leads here, and so does "Linked accounts" in everybody's profile (server 2.1.2): its only place for whoever reads.
    A.pages.register('me', {
      title: 'Discord', icon: ICONS['message-circle-heart'], menu: false, render: page,
      configures: ID, todo: state.ready ? null : tr('Il reste à créer l\'application Discord et à coller son Application ID. Après, chacun relie son compte depuis son profil.'),
      account: state.ready || state.linked ? { linked: state.linked, button: tr(state.linked ? 'Régler ma carte' : 'Relier mon compte Discord'), text: tr(state.linked ? 'Votre compte est relié. Choisissez ce que vos amis voient.' : 'Montrez sur votre profil ce que vous lisez ou écoutez.') } : null,
    })
  }
  A.details.registerActions('hide', d => {
    if (!state?.linked) return null
    const id = d.type === 'series' ? d.id : d.card?.seriesId
    const off = state.noSeries.includes(id)
    return [{ label: tr(off ? 'Montrer sur Discord' : 'Cacher de Discord'), title: tr(off ? 'Cette série est cachée de votre profil Discord.' : 'Ne jamais montrer cette série sur votre profil Discord.'), icon: ICONS[off ? 'eye-off' : 'eye'], active: off,
      run: async () => { const r = await A.api.post(`${API}/me/hide`, { series: id, hidden: !off }); state.noSeries = r.noSeries; A.refresh(); A.toast(tr(off ? 'Cette série peut de nouveau être montrée.' : 'Cette série ne sera pas montrée sur Discord.'), 'ok') } }]
  })
  tell(true)
}

// ================================================================== the page

const PRESETS = [['classic', 'Classique'], ['detailed', 'Détaillé'], ['minimal', 'Discret'], ['playful', 'Espiègle'], ['stats', 'Palmarès'], ['mystery', 'Mystérieux'], ['custom', 'À ma façon']]
const LANGUAGES = [['', null], ['en', 'English'], ['fr', 'Français'], ['es', 'Español'], ['it', 'Italiano'], ['pt', 'Português'], ['de', 'Deutsch'], ['ru', 'Русский'], ['ja', '日本語'], ['ar', 'العربية']]
const KINDS = [['book', 'Livres'], ['comic', 'BD et comics'], ['manga', 'Mangas'], ['audiobook', 'Livres audio'], ['podcast', 'Podcasts']]
const BUTTONS = [['none', 'Aucun'], ['about', 'Page du livre sur un site public'], ['open', 'Ouvrir dans ce serveur'], ['project', 'Le site d\'Athenaeum'], ['own', 'Mon lien']]
const VERBS = { 0: 'Joue à {x}', 2: 'Écoute {x}', 3: 'Regarde {x}', 5: 'Participe à {x}' }
const WHY = {
  off: 'Coupé : rien n\'est montré.', nothing: 'Rien à montrer pour l\'instant : ouvrez un livre.', idle: 'Caché : aucune page tournée depuis un moment.', paused: 'Caché pendant la pause.', kind: 'Caché : vous ne montrez pas ce genre.',
  library: 'Caché : cette bibliothèque n\'est pas montrée.', series: 'Caché : cette série n\'est pas montrée.', adult: 'Caché : contenu 18+.', source: 'Caché : cette application ne compte pas.',
}
const PROBLEMS = {
  app: 'Discord refuse cette application. Vérifiez les étapes de l\'administrateur, plus bas.', down: 'Discord ne répond pas. Nouvel essai bientôt.', refused: 'Discord a refusé cette carte. Essayez un autre style ou d\'autres boutons.',
  noapp: 'Un administrateur doit d\'abord préparer le plugin.', denied: 'Vous avez refusé sur Discord.', expired: 'Le code a expiré. Demandez-en un autre.',
}
const clock = s => { s = Math.max(0, Math.floor(s)); const m = Math.floor(s / 60) % 60, k = Math.floor(s / 3600); return (k ? `${k}:${String(m).padStart(2, '0')}` : m) + ':' + String(s % 60).padStart(2, '0') }

function page(root) {
  let on = true, me = null, choices = null, setup = null, doing = '', seen = null, saving = 0, asking = 0, asked = 0, recent = {}
  const timers = []
  const every = (ms, f) => timers.push(setInterval(() => { if (on) f() }, ms))
  const card = h('div', { class: 'dp-card' }), status = h('div', { class: 'dp-status', role: 'status' }), side = h('div', { class: 'dp-side' }), main = h('div', { class: 'dp-main' })
  const wrap = h('div', { class: 'dp' }, h('h1', { class: 'dp-h1' }, 'Discord'), h('p', { class: 'dp-lead' }, tr('Ce que vous lisez ou écoutez, sur votre profil Discord. Le serveur s\'en occupe : rien à installer, et ça marche aussi pour le téléphone, KOReader et Mihon.')), h('div', { class: 'dp-cols' }, main, side))
  root.append(wrap)

  // ---------------------------------------------------------------- saving, and the card
  const change = (patch, redraw) => {
    choices = { ...choices, ...patch }
    if (redraw) drawMain()
    clearTimeout(asking); asking = setTimeout(preview, 120)
    clearTimeout(saving); saving = setTimeout(save, 500)
  }
  async function save() {
    saving = 0
    try { const c = await A.api.put(`${API}/me/choices`, { choices }); if (state) state.on = c.on; setTimeout(drawStatus, 2500) } catch (e) { A.toast(errorText(e), 'error') }
  }
  async function preview() {
    const n = ++asked
    const sound = doing === 'listen' || doing === 'paused'
    try {
      const r = await A.api.post(`${API}/me/preview`, { choices, doing: doing || null, item: (sound ? recent.sound : recent.pages) ?? recent.sound ?? null, lang: A.lang(), timeZone: zone() })
      if (!on || n !== asked) return
      seen = r; drawCard(); drawSamples(); drawWords()
    } catch { /* the page still works without it */ }
  }

  const bar = h('i', {}), left = h('span', {}), right = h('span', {}), times = h('div', { class: 'dp-time' })
  function drawTime() {
    const c = seen?.card
    if (!c?.start) return
    const now = Date.now(), a = Date.parse(c.start), b = c.end ? Date.parse(c.end) : 0
    if (b) { bar.style.width = `${Math.min(100, Math.max(0, (now - a) / (b - a) * 100))}%`; left.textContent = clock(Math.min(now, b) / 1000 - a / 1000); right.textContent = clock((b - a) / 1000) }
    else left.textContent = clock((now - a) / 1000)
  }
  function drawCard() {
    const c = seen?.card, link = me.link, name = link?.name || A.me()?.name || ''
    const tabs = h('div', { class: 'dp-tabs', role: 'tablist' }, [['', 'book-open', 'Lecture'], ['listen', 'headphones', 'Écoute'], ['paused', 'pause', 'Pause'], ['done', 'party-popper', 'Fini']].map(([k, ic, t]) =>
      h('button', { class: doing === k ? 'on' : '', role: 'tab', 'aria-selected': String(doing === k), svg: ic, onclick: () => { doing = k; drawCard(); void preview() } }, h('span', {}, tr(t)))))
    if (!c) { card.replaceChildren(tabs, h('div', { class: 'dp-profile dp-none' }, h('p', {}, tr('Ajoutez un livre à la bibliothèque pour voir votre carte.')))); return }
    if (c.start && c.end) times.replaceChildren(left, h('b', {}, bar), right)
    else times.replaceChildren(h('span', { svg: 'clock' }), left)
    times.className = `dp-time ${c.end ? 'dp-bar' : 'dp-clock'}`
    const listed = c.list === 'app' ? c.app : c.list === 'line' && c.two ? c.two : c.one
    const face = h('img', { src: link?.avatar || `api/users/${A.me()?.id}/avatar`, alt: '', referrerPolicy: 'no-referrer' })
    card.replaceChildren(tabs,
      h('div', { class: 'dp-profile', dir: 'auto' },
        h('div', { class: 'dp-banner' }), h('div', { class: 'dp-face' }, face, h('em', {})),
        h('div', { class: 'dp-name' }, name),
        h('div', { class: 'dp-act' },
          h('div', { class: 'dp-verb' }, tr(VERBS[c.verb] ?? VERBS[0], { x: c.app })),
          h('div', { class: 'dp-body' },
            h('div', { class: 'dp-art', title: c.big || null }, h('img', { src: c.picture, alt: c.big || '' }), c.icon && h('img', { class: 'dp-icon', src: c.icon, alt: c.small, title: c.small })),
            h('div', { class: 'dp-lines' }, h('strong', { dir: 'auto' }, c.one), c.two && h('span', { dir: 'auto' }, c.two), c.big && h('span', { class: 'dp-dim', dir: 'auto' }, c.big), c.start && !c.end && times)),
          c.start && c.end && times,
          c.buttons.length > 0 && h('div', { class: 'dp-buttons' }, c.buttons.map(b => h('a', { href: b.url, target: '_blank', rel: 'noreferrer', title: b.url }, b.label))))),
      h('div', { class: 'dp-row', 'aria-label': tr('Dans la liste d\'amis') }, h('div', { class: 'dp-face dp-mini' }, face.cloneNode(true), h('em', {})), h('div', {}, h('b', {}, name), h('span', { dir: 'auto' }, tr(VERBS[c.verb] ?? VERBS[0], { x: listed })))),
      h('p', { class: 'dp-hint' }, seen.live ? tr('C\'est ce que vous faites en ce moment.') : tr('Un exemple, avec un de vos livres.')))
    drawTime()
  }
  async function drawStatus() {
    if (!me?.link) { status.replaceChildren(); return }
    let s; try { s = await A.api.get(`${API}/me/state`) } catch { return }
    if (!on) return
    const [tone, ic, text] = s.problem ? ['bad', 'triangle-alert', PROBLEMS[s.problem]] : s.showing ? ['good', 'eye', 'Visible sur votre profil en ce moment.'] : s.why ? ['', 'eye-off', WHY[s.why] ?? WHY.nothing] : ['', 'clock', 'La carte part vers Discord…']
    status.replaceChildren(h('div', { class: `dp-state dp-${tone || 'calm'}`, svg: ic }, h('span', {}, tr(text))))
  }

  // ---------------------------------------------------------------- pieces of the form
  const box = (ic, title, ...c) => h('section', { class: 'surface dp-box' }, h('h2', { svg: ic }, tr(title)), c)
  const toggle = (value, label, help, set) => h('label', { class: 'dp-switch' }, h('input', { type: 'checkbox', role: 'switch', checked: value, onchange: e => set(e.target.checked) }), h('i', {}), h('span', {}, tr(label), help && h('small', {}, tr(help))))
  const select = (label, value, options, set, help) => h('label', { class: 'dp-field' }, h('span', { class: 'label' }, tr(label)), h('select', { class: 'input', onchange: e => set(e.target.value) }, options.map(([v, t]) => h('option', { value: v, selected: String(v) === String(value) }, t))), help && h('small', {}, tr(help)))
  const names = list => list.map(([v, t]) => [v, tr(t)])
  const field = (label, value, set, more) => h('label', { class: 'dp-field' }, h('span', { class: 'label' }, tr(label)), h('input', { class: 'input', value: value ?? '', dir: 'auto', oninput: e => set(e.target.value), ...more }))
  const without = (list, v, off) => off ? [...new Set([...list, v])] : list.filter(x => x !== v)
  const pick = (values, value, set) => h('div', { class: 'dp-pick', role: 'radiogroup' }, values.map(([v, label, extra]) => h('button', { class: value === v ? 'on' : '', role: 'radio', 'aria-checked': String(value === v), onclick: () => set(v) }, extra, h('span', {}, tr(label)))))

  let samples = {}
  function drawSamples() { for (const [k, el] of Object.entries(samples)) { const x = seen?.presets?.[k]; if (x) el.replaceChildren(h('b', { dir: 'auto' }, x.one), h('span', { dir: 'auto' }, x.two || ' ')) } }
  let words = null, target = null
  const SKIP = ['page', 'pages', 'title', 'author', 'narrator']
  function drawWords() {
    if (!words || !seen?.words) return
    words.replaceChildren(...Object.entries(seen.words).filter(([k]) => !SKIP.includes(k)).map(([k, v]) => h('button', { class: 'chip', title: v || tr('Vide pour ce livre'), onpointerdown: e => e.preventDefault(), onclick: () => {
      if (!target?.isConnected) return
      const at = target.selectionStart ?? target.value.length, t = (/[^\s·[(]$/.test(target.value.slice(0, at)) ? ' · ' : '') + `{${k}}`
      target.setRangeText(t, at, target.selectionEnd ?? at, 'end'); target.dispatchEvent(new Event('input')); target.focus()
    } }, `{${k}}`, h('i', { dir: 'auto' }, v || '–'))))
  }

  // ---------------------------------------------------------------- linking
  function account() {
    if (me.link) return box('link-2', 'Votre compte',
      h('div', { class: 'dp-linked' }, h('img', { src: me.link.avatar || `api/users/${A.me()?.id}/avatar`, alt: '', referrerPolicy: 'no-referrer' }),
        h('div', {}, h('b', {}, me.link.name || tr('Compte Discord relié')), h('small', {}, tr('Relié le {d}', { d: new Date(me.link.since).toLocaleDateString(A.locale(), { day: 'numeric', month: 'long', year: 'numeric' }) }))),
        h('button', { class: 'btn btn-ghost', svg: 'unlink', onclick: busy(async () => { if (!confirmed(tr('Délier votre compte Discord ? La carte disparaît tout de suite.'))) return; await A.api.del(`${API}/me/link`); await load(); await fetchAll() }) }, tr('Délier'))),
      toggle(choices.on, 'Montrer ce que je lis', 'Coupez-le quand vous voulez rester tranquille : le compte reste relié.', v => { change({ on: v }) }))
    const place = h('div', {})
    const start = busy(async () => { follow(await A.api.post(`${API}/me/link`)) })
    let ask = 0
    function follow(r) {
      clearInterval(ask)
      if (r.state !== 'wait') { place.replaceChildren(h('p', { class: 'dp-bad', role: 'alert' }, tr(PROBLEMS[r.state] ?? PROBLEMS.down)), h('button', { class: 'btn btn-primary', svg: 'link-2', onclick: start }, tr('Réessayer'))); return }
      const time = h('small', {})
      place.replaceChildren(h('ol', { class: 'dp-steps' },
        h('li', {}, h('a', { class: 'btn btn-primary', href: r.open, target: '_blank', rel: 'noreferrer', svg: 'external-link' }, tr('Ouvrir Discord')), h('small', {}, tr('ou, sur un autre appareil : {u}', { u: r.url.replace(/^https:\/\//, '') }))),
        h('li', {}, h('span', {}, tr('Vérifiez que le code est bien celui-ci :')), h('button', { class: 'dp-code', title: tr('Copier'), onclick: () => navigator.clipboard?.writeText(r.code).then(() => A.toast(tr('Copié.'), 'ok')) }, r.code)),
        h('li', {}, tr('Autorisez, puis revenez ici.'), time)))
      const tock = () => { const s = (Date.parse(r.until) - Date.now()) / 1000; time.textContent = s > 0 ? ' ' + tr('Encore {t}.', { t: clock(s) }) : '' }
      tock()
      let n = 0
      ask = setInterval(async () => {
        if (!on || !place.isConnected) { clearInterval(ask); return }
        tock()
        if (++n % 3) return
        let s; try { s = await A.api.get(`${API}/me/link`) } catch { return }
        if (s.state === 'ok') { clearInterval(ask); A.toast(tr('Votre compte Discord est relié.'), 'ok', 4000); await load(); await fetchAll() } else if (s.state !== 'wait') { clearInterval(ask); follow(s) }
      }, 1000)
    }
    place.append(h('button', { class: 'btn btn-primary', svg: 'link-2', disabled: !me.ready || !me.may, onclick: start }, tr('Relier mon compte Discord')))
    return box('link-2', 'Votre compte', me.lost && h('p', { class: 'dp-bad' }, tr('Discord n\'accepte plus l\'ancien lien. Reliez votre compte de nouveau.')),
      h('p', { class: 'dp-p' }, tr(!me.may ? 'Sur ce serveur, seuls les administrateurs relient leur compte.' : me.ready ? 'Un code, un clic sur Discord, et c\'est fait. Votre mot de passe reste chez Discord.' : me.admin ? 'Préparez d\'abord le plugin, juste au-dessus.' : PROBLEMS.noapp)), place)
  }
  const confirmed = text => window.confirm(text)

  // ---------------------------------------------------------------- for administrators
  function forAdmins() {
    const d = { app: setup.app, address: setup.address, covers: setup.covers, adminsOnly: setup.adminsOnly, open: setup.open }
    const out = h('div', {})
    const tellAddress = () => out.replaceChildren(setup.used ? h('p', { class: setup.reached ? 'dp-good' : 'dp-bad', svg: setup.reached ? 'check' : 'triangle-alert' }, tr(setup.reached ? 'Discord peut prendre les couvertures ici : {u}' : 'Cette adresse ne mène pas à ce serveur depuis l\'extérieur : {u}', { u: setup.used }))
      : h('p', { class: 'dp-p' }, tr('Ce serveur n\'est pas sur Internet : les couvertures viendront d\'Open Library quand le livre a un ISBN, sinon d\'une chouette.')))
    const put = async text => { setup = await A.api.put(`${API}/setup`, d); me.ready = !!setup.app; tellAddress(); if (text) A.toast(tr(text), 'ok'); if (state && state.ready !== me.ready) void load() }
    tellAddress()
    return h('section', { class: 'surface dp-box dp-admin' }, h('h2', { svg: 'server' }, tr('Préparer le plugin'), h('small', {}, tr('administrateur'))),
      h('details', { open: !setup.app }, h('summary', {}, tr('Créer l\'application Discord, une seule fois')),
        h('ol', { class: 'dp-steps' },
          h('li', {}, h('span', {}, tr('Ouvrez le portail des développeurs, puis « New Application ». Son nom est celui que vos amis verront.')), h('a', { class: 'btn btn-ghost', href: 'https://discord.com/developers/applications', target: '_blank', rel: 'noreferrer', svg: 'external-link' }, 'discord.com/developers')),
          h('li', {}, tr('Page « OAuth2 » : activez « Public Client », puis enregistrez.')),
          h('li', {}, tr('Page « Discord Social SDK › Getting Started » : remplissez le petit formulaire.')),
          h('li', {}, tr('Page « General Information » : copiez l\'« Application ID » et collez-le ici. C\'est un numéro public. Le « Client Secret » et le « Bot Token » ne servent pas : ne les donnez à personne.')))),
      h('form', { class: 'dp-line', onsubmit: e => { e.preventDefault(); void busy(async () => { await put('Enregistré.'); drawMain() })({ currentTarget: e.submitter ?? e.target.querySelector('button') }) } },
        field('Application ID', d.app, v => { d.app = v }, { inputMode: 'numeric', placeholder: '1234567890123456789', autocomplete: 'off' }), h('button', { class: 'btn btn-primary', type: 'submit' }, tr('Enregistrer'))),
      h('details', {}, h('summary', {}, tr('Couvertures et accès')),
        h('div', { class: 'dp-grid' },
          select('D\'où viennent les couvertures', d.covers, names([['auto', 'Automatique'], ['here', 'De ce serveur'], ['web', 'D\'Open Library'], ['owl', 'Aucune : nos chouettes']]), v => { d.covers = v; void put('Enregistré.') }),
          field('Adresse publique de ce serveur', d.address, v => { d.address = v }, { placeholder: setup.seen || 'https://books.example.com/', onchange: () => put('Enregistré.').catch(e => A.toast(errorText(e), 'error', 6000)) })),
        out, h('p', { class: 'dp-p' }, tr('Des curieux peuvent lire cette adresse dans les images et le bouton des cartes. Choisissez « D\'Open Library » ou « Aucune », et coupez le bouton, si elle doit rester entre vous.')),
        toggle(d.open, 'Permettre le bouton « Ouvrir dans ce serveur »', 'Il n\'ouvre le livre qu\'à ceux qui ont un compte ici.', v => { d.open = v; me.open = v && !!setup.used; void put().then(() => { drawMain(); void preview() }) }),
        toggle(d.adminsOnly, 'Réserver aux administrateurs', null, v => { d.adminsOnly = v; void put() }),
        h('p', { class: 'dp-p' }, tr('Comptes reliés : {n}', { n: setup.linked }))))
  }

  // ---------------------------------------------------------------- the form
  function drawMain() {
    const c = choices
    samples = {}; words = null
    const first = [account()]
    if (me.admin && setup) first.push(forAdmins())
    if (!me.ready && !me.link) { main.replaceChildren(...(me.admin ? [first[1], first[0]] : first)); return }
    const styles = h('div', { class: 'dp-presets', role: 'radiogroup', 'aria-label': tr('Style') }, PRESETS.map(([k, t]) => {
      const s = k === 'custom' ? h('div', {}, h('b', {}, tr('Vos propres textes')), h('span', {}, tr('avec les mots que vous voulez'))) : samples[k] = h('div', {}, h('b', {}, ' '), h('span', {}, ' '))
      return h('button', { class: c.preset === k ? 'on' : '', role: 'radio', 'aria-checked': String(c.preset === k), onclick: () => change({ preset: k }, true) }, h('em', {}, tr(t)), s)
    }))
    const lines = (key, title) => h('fieldset', {}, h('legend', {}, tr(title)), [['one', 'Première ligne'], ['two', 'Deuxième ligne'], ['big', 'Sous l\'image']].map(([k, t]) =>
      field(t, c[key][k], v => change({ [key]: { ...choices[key], [k]: v } }), { maxLength: 200, spellcheck: false, onfocus: e => { target = e.target } })))
    const own = c.preset === 'custom' && h('div', { class: 'dp-own' }, h('div', { class: 'dp-grid' }, lines('read', 'Quand je lis'), lines('listen', 'Quand j\'écoute')),
      h('p', { class: 'dp-p' }, tr('Cliquez dans une ligne, puis sur un mot. Entre [crochets], un morceau disparaît quand il est vide : {x}', { x: '{by}[ · {left}]' })), words = h('div', { class: 'dp-words' }))
    const libs = me.libraries.filter(l => !l.adult)
    const buttons = names(BUTTONS.filter(([k]) => k !== 'open' || me.open))
    main.replaceChildren(...first,
      box('palette', 'Style', styles, own,
        h('div', { class: 'dp-grid' },
          select('Verbe', c.verb, names([['auto', 'Automatique : regarde un livre, écoute un son'], ['playing', 'Joue à'], ['watching', 'Regarde'], ['listening', 'Écoute'], ['competing', 'Participe à']]), v => change({ verb: v }), 'Discord n\'a pas de mot pour « lit ».'),
          select('Dans la liste d\'amis', c.list, names([['title', 'Le titre'], ['line', 'La deuxième ligne'], ['app', 'Le nom de l\'application']]), v => change({ list: v })),
          select('Temps', c.time, names([['auto', 'Automatique : barre pour le son, chrono pour les pages'], ['bar', 'Barre d\'avancement'], ['clock', 'Chrono depuis le début'], ['none', 'Rien']]), v => change({ time: v }), c.time === 'bar' ? 'Pour les pages, la barre montre où vous en êtes ; les heures sont une estimation.' : null),
          select('Langue de la carte', c.lang, LANGUAGES.map(([v, t]) => [v, t ?? tr('Celle de mon interface')]), v => change({ lang: v })),
          field('Nom en haut de la carte', c.app, v => change({ app: v }), { maxLength: 60 }))),
      box('image', 'Image', pick([['soft', 'Entière, sur fond flou'], ['full', 'Plein cadre'], ['frame', 'Encadrée d\'or'], ['owl', 'Une chouette']], c.cover, v => change({ cover: v }, true)),
        toggle(c.badge, 'Petit rond sur l\'image', 'Lecture, écoute, pause ou fini.', v => change({ badge: v }))),
      box('mouse-pointer-click', 'Boutons', h('div', { class: 'dp-grid' }, select('Premier bouton', c.button1, buttons, v => change({ button1: v }, true)), select('Deuxième bouton', c.button2, buttons, v => change({ button2: v }, true)),
        [c.button1, c.button2].includes('own') && [field('Texte de mon lien', c.ownLabel, v => change({ ownLabel: v }), { maxLength: 32 }), field('Adresse de mon lien', c.ownUrl, v => change({ ownUrl: v }), { type: 'url', placeholder: 'https://', maxLength: 256 })]),
        h('p', { class: 'dp-p' }, tr('Sur Discord, vos amis voient les boutons ; vous, pas toujours sur votre propre profil.'))),
      box('shield', 'Ce qui reste entre nous',
        h('div', { class: 'dp-chips' }, h('span', { class: 'label' }, tr('Montrer')), KINDS.map(([k, t]) => { const off = c.noKinds.includes(k); return h('button', { class: `chip ${off ? 'dp-off' : 'chip-accent'}`, 'aria-pressed': String(!off), svg: off ? 'eye-off' : 'eye', onclick: () => change({ noKinds: without(c.noKinds, k, !off) }, true) }, tr(t)) })),
        libs.length > 1 && h('div', { class: 'dp-chips' }, h('span', { class: 'label' }, tr('Bibliothèques')), libs.map(l => { const off = c.noLibraries.includes(l.id); return h('button', { class: `chip ${off ? 'dp-off' : 'chip-accent'}`, 'aria-pressed': String(!off), svg: off ? 'eye-off' : 'eye', onclick: () => change({ noLibraries: without(c.noLibraries, l.id, !off) }, true) }, l.name) })),
        h('div', { class: 'dp-chips' }, h('span', { class: 'label' }, tr('Lu avec')), [['web', 'Athenaeum'], ['koreader', 'KOReader'], ['mihon', 'Mihon']].map(([k, t]) => { const off = c.noSources.includes(k); return h('button', { class: `chip ${off ? 'dp-off' : 'chip-accent'}`, 'aria-pressed': String(!off), svg: off ? 'eye-off' : 'eye', onclick: () => change({ noSources: without(c.noSources, k, !off) }, true) }, t) })),
        h('div', { class: 'dp-grid' },
          select('Contenu 18+', c.adult, names([['hide', 'Ne rien montrer'], ['secret', 'Une carte secrète, sans titre ni couverture']]), v => change({ adult: v })),
          select('Cacher si aucune page n\'est tournée depuis', c.idle, [5, 10, 15, 30, 60].map(n => [n, tr('{n} minutes', { n })]), v => change({ idle: Number(v) })),
          select('Annoncer un livre fini', c.done, [[0, tr('Non')], ...[5, 10, 30, 60].map(n => [n, tr('Pendant {n} minutes', { n })])], v => change({ done: Number(v) }))),
        toggle(c.paused, 'Garder la carte pendant une pause', null, v => change({ paused: v })),
        h('div', { class: 'dp-chips' }, h('span', { class: 'label' }, tr('Séries cachées')), me.hidden.length ? me.hidden.map(s => h('button', { class: 'chip', title: tr('Montrer de nouveau'), svg: 'x', onclick: busy(async () => { const r = await A.api.post(`${API}/me/hide`, { series: s.id, hidden: false }); if (state) state.noSeries = r.noSeries; me.hidden = me.hidden.filter(x => x.id !== s.id); drawMain() }) }, s.name))
          : h('small', {}, tr('Aucune. Sur la page d\'une série, le bouton « Cacher de Discord » la garde pour vous.')))))
    drawSamples(); drawWords()
  }

  async function fetchAll() {
    me = await A.api.get(`${API}/me`)
    if (!on) return
    choices = me.choices
    if (me.admin) setup = await A.api.get(`${API}/setup`)
    if (!on) return
    drawMain(); drawCard(); void drawStatus(); void preview()
  }
  side.append(card, status)
  main.append(h('div', { class: 'dp-spin' }))
  void (async () => {
    // The card shows a book of theirs: the last ones read and played.
    try {
      const row = (await A.api.get('api/home'))?.continueItems ?? []
      const items = row.map(x => x.item)
      recent = { sound: items.find(i => i.format === 'audio')?.id, pages: items.find(i => i.format !== 'audio')?.id }
    } catch { /* any book will do */ }
    try { await fetchAll() } catch (e) { if (on) main.replaceChildren(h('p', { class: 'dp-bad', role: 'alert' }, errorText(e))) }
  })()
  every(1000, drawTime); every(8000, drawStatus); every(30000, () => { if (seen?.live) void preview() })
  return () => { on = false; timers.forEach(clearInterval); if (saving) { clearTimeout(saving); void save() } }
}

window.addEventListener('ath:lang', () => setTimeout(() => load().catch(() => {}), 0))
load().catch(() => {})
