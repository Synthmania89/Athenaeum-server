// ================================================================== text: French here, the other languages come from words/, one at a time

const LANGS = A.words('Athenaeum.Collections')
const tr = (s, vars) => {
  const l = A.lang()
  // "BD|s": a word that is the same for one and for several in French, but not elsewhere.
  let r = (l === 'fr' ? null : LANGS[l]?.[s]) ?? s.replace(/\|\w+$/, '')
  if (vars) for (const k of Object.keys(vars)) r = r.split(`{${k}}`).join(String(vars[k]))
  return r
}
/** One, or several: "{n} livre", "{n} livres". Russian and Arabic have their word for a few in "…|few". */
const many = (n, one, more) => {
  const kind = new Intl.PluralRules(A.locale()).select(n), few = kind === 'few' || kind === 'two' ? LANGS[A.lang()]?.[`${more}|${kind}`] ?? LANGS[A.lang()]?.[`${more}|few`] : null
  return few ? few.split('{n}').join(num(n)) : tr(kind === 'one' ? one : more, { n: num(n) })
}
const num = n => n.toLocaleString(A.locale())
const KINDS = {
  book: { icon: 'book-text', name: 'Livres', one: '{n} livre', more: '{n} livres' },
  audiobook: { icon: 'headphones', name: 'Livres audio', one: '{n} livre audio', more: '{n} livres audio' },
  comic: { icon: 'layers', name: 'BD et comics', one: '{n} BD', more: '{n} BD|s' },
  manga: { icon: 'book-open', name: 'Mangas', one: '{n} manga', more: '{n} mangas' },
  podcast: { icon: 'mic', name: 'Podcasts', one: '{n} émission', more: '{n} émissions' },
}
const square = kind => kind === 'audiobook' || kind === 'podcast'

// ================================================================== elements

/** h('button.btn', { onclick }, 'text', icon('plus')) */
function h(what, props, ...inside) {
  const [tag, ...classes] = what.split('.')
  const el = document.createElement(tag || 'div')
  if (classes.length) el.className = classes.join(' ')
  if (props && (props instanceof Node || typeof props !== 'object' || Array.isArray(props))) { inside.unshift(props); props = null }
  for (const [k, v] of Object.entries(props ?? {})) {
    if (v == null || v === false) continue
    if (k === 'class') el.className += ` ${v}`
    else if (k === 'style') for (const [n, x] of Object.entries(v)) n.startsWith('--') ? el.style.setProperty(n, x) : el.style[n] = x
    else if (k.startsWith('on') || k === 'value' || k === 'checked' || k === 'disabled') el[k] = v
    else el.setAttribute(k, v === true ? '' : v)
  }
  el.append(...inside.flat(9).filter(x => x != null && x !== false && x !== ''))
  return el
}
const icon = name => { const s = h('span.co-ico'); s.innerHTML = ICONS[name] ?? ''; s.setAttribute('aria-hidden', 'true'); return s }
const button = (name, i, run, look = 'btn-ghost', more = {}) => h(`button.btn.${look}`, { type: 'button', onclick: run, ...more }, i && icon(i), name)
const picture = (key, width) => `img/${key}/${width}`
/** Runs something that asks the server; says what went wrong. */
async function doing(what) {
  try { return await what() } catch (e) { A.toast(e?.message ? trServer(e.message) : tr('Erreur'), 'error', 4500); return undefined }
}
const trServer = s => (A.lang() === 'fr' ? s : LANGS[A.lang()]?.[s] ?? s)

// ================================================================== what the server says

let known = null, asked = null, at = 0
/** The collections this person sees, kept for a short while. */
function all(fresh) {
  if (!fresh && known && Date.now() - at < 30_000) return Promise.resolve(known)
  return asked ??= A.api.get(API).then(x => { known = x; at = Date.now(); return x }).finally(() => { asked = null })
}
const changed = () => { at = 0; watchers.forEach(f => f()); void all(true).then(() => A.refresh()).catch(() => {}) }
const watchers = new Set()
/** Draws, and draws again after a change, as long as the element is on the page. */
function alive(el, draw) {
  const again = () => { if (el.isConnected) void draw(); else watchers.delete(again) }
  watchers.add(again)
  void draw()
  return () => watchers.delete(again)
}

const years = x => (x.from ? (x.to && x.to !== x.from ? `${x.from} – ${x.to}` : String(x.from)) : null)
/** "4 sagas, 12 livres, 5 livres audio" */
function counted(c) {
  const n = c.counts
  if (c.kind === 'listen') return [n.show && many(n.show, '{n} émission', '{n} émissions'), n.episode && many(n.episode, '{n} épisode', '{n} épisodes')].filter(Boolean)
  return [n.saga && many(n.saga, '{n} saga', '{n} sagas'), ...['book', 'audiobook', 'comic', 'manga'].filter(k => n[k]).map(k => many(n[k], KINDS[k].one, KINDS[k].more))].filter(Boolean)
}
const day = d => new Date(d).toLocaleDateString(A.locale(), { day: 'numeric', month: 'long', year: 'numeric', timeZone: String(d).includes('T00:00:00') ? 'UTC' : undefined })
const to = c => `/p/collections/c/${c.id}`

/** A link of the interface: no reload. */
function link(path, props, ...inside) {
  const el = h('a', { ...props, href: new URL(path.replace(/^\//, ''), document.baseURI).pathname }, ...inside)
  el.addEventListener('click', e => { if (e.ctrlKey || e.metaKey || e.shiftKey || e.button) return; e.preventDefault(); A.navigate(path) })
  return el
}

// ================================================================== covers

/** One picture whole, or up to four covers side by side. A square one stays square. */
function face(cover, kind, width = 400) {
  const box = h('div.card-img.co-face', { class: kind === 'listen' ? 'co-sq' : 'bound' })
  const one = cover.url ?? (cover.key && picture(cover.key, width))
  if (one) {
    const img = h('img', { src: one, alt: '', loading: 'lazy' })
    img.onload = () => { if (kind !== 'listen' && img.naturalWidth > img.naturalHeight * .85) { box.classList.add('co-sq'); box.classList.remove('bound') } }
    box.append(img)
  } else if (cover.keys?.length) {
    const some = cover.keys.slice(0, 4)
    if (some.length > 1) box.classList.add('co-four')
    box.append(...some.map((k, n) => h('img', { src: picture(k, some.length > 1 && !(n === 0 && some.length < 4) ? 200 : width), alt: '', loading: 'lazy' })))
  } else box.append(h('div.co-bare', icon('collection')))
  return box
}

/** A collection in a list: its wide picture, three of its covers like books in the hand, its years, what is in it, and its first words. The rest of them opens on the card itself. */
function tile(c) {
  const wide = c.banner?.url ?? (c.banner?.key && picture(c.banner.key, 960))
  const back = c.cover.url ?? ((c.cover.key ?? c.cover.keys?.[0]) && picture(c.cover.key ?? c.cover.keys[0], 200))
  const own = c.cover.url ? [{ url: c.cover.url }] : c.cover.key ? [{ key: c.cover.key }] : []
  const hand = [...own, ...(c.cover.keys ?? []).map(key => ({ key }))].slice(0, 3)
  const y = years(c)
  const more = c.text && h('button.co-chevron', { type: 'button', hidden: true, title: tr('Tout lire'), 'aria-label': tr('Tout lire'), 'aria-expanded': 'false' }, icon('chevron-down'))
  const words = c.text && h('p.co-first', c.text)
  const el = link(to(c), { class: `card co-tile ${c.kind === 'listen' ? 'co-listen' : ''}`, 'aria-label': c.name },
    h('div.card-img.co-tile-in',
      wide ? h('img.co-wide', { src: wide, alt: '', loading: 'lazy' }) : back ? h('img.co-wide.co-far', { src: back, alt: '', loading: 'lazy' }) : null,
      h('div.co-shade'),
      h('div.co-hand', { 'data-n': hand.length }, hand.map(k => h('span', h('img', { src: k.url ?? picture(k.key, 200), alt: '', loading: 'lazy' }))).reverse()),
      h('div.co-said', { class: c.text ? 'co-says' : '' },
        h('div.co-name', c.name),
        y && !c.text && h('div.co-years', y),
        h('div.co-count', [c.text && y, ...counted(c)].filter(Boolean).join(' · ') || tr('Vide')),
        words),
      more,
      (c.personal || c.adult) && h('div.co-marks', c.adult && h('b', '18+'), c.personal && h('span', { title: tr(c.lent ? 'On vous la montre' : c.shown ? 'Montrée à quelques-uns' : 'Vous êtes seul à la voir') }, icon(c.shown || c.lent ? 'users' : 'lock'))),
      c.total > 0 && c.done > 0 && c.kind !== 'listen' && h('div.progress-track.co-done', h('div.progress-bar', { style: { width: `${100 * c.done / c.total}%` } }))))
  if (words) opens(el, words, more, c)
  return el
}

/** The words of a card, all of them when that is asked for: the card grows where it stands. The server is asked for the rest then. */
function opens(el, words, more, c) {
  const inner = el.querySelector('.co-tile-in'), some = c.text.endsWith('…')
  // Whole lines only: as many as the name and the numbers leave.
  const look = () => {
    if (inner.classList.contains('co-whole') || !el.isConnected) return
    const said = words.parentElement, room = said.clientHeight - [...said.children].reduce((n, x) => n + (x === words ? 9 : x.offsetHeight + 5), 0)
    words.style.webkitLineClamp = String(Math.max(1, Math.floor(room / parseFloat(getComputedStyle(words).lineHeight))))
    more.hidden = !some && words.scrollHeight <= words.clientHeight + 3
  }
  new ResizeObserver(look).observe(inner)
  let all = null
  more.onclick = e => {
    e.preventDefault(); e.stopPropagation()
    const whole = inner.classList.toggle('co-whole'); if (whole) words.style.webkitLineClamp = ''; else look()
    const say = tr(whole ? 'Réduire' : 'Tout lire')
    more.title = say; more.setAttribute('aria-label', say); more.setAttribute('aria-expanded', String(whole)); words.scrollTop = 0
    words.textContent = whole && all ? all : c.text
    if (whole && some && !all) void A.api.get(`${API}/${c.id}`).then(x => { all = x.text; if (all && inner.classList.contains('co-whole')) words.textContent = all }).catch(() => {})
  }
}

// ================================================================== the page of all of them

const EMPTY = 'logo/owl-welcome.webp'
let sorting = false
function listPage(el, where) {
  const library = Number(/^library\/(\d+)$/.exec(where?.rest ?? '')?.[1] ?? 0)
  let kind = null
  const draw = async () => {
    const x = await doing(() => all(true))
    if (!x || !el.isConnected) return
    let list = x.collections, name = null
    if (library) {
      const libs = await A.api.get('api/libraries'), l = libs.find(v => v.library.id === library)?.library
      name = l?.name
      if (l) kind ??= l.kind === 'podcast' ? 'listen' : 'read'
    }
    const both = list.some(c => c.kind === 'listen') && list.some(c => c.kind === 'read')
    const shown = list.filter(c => !kind || c.kind === kind || (!library && !both))
    const make = () => openCreate(kind ?? 'read')
    el.replaceChildren(h('div.page.co-all',
      h('header.co-top',
        h('span.co-badge', icon('collection')),
        h('div.co-grow', h('h1.page-title', tr('Collections')), h('p', name ? tr('De la bibliothèque {name}', { name }) : list.length ? many(list.length, '{n} collection', '{n} collections') : '\u00a0')),
        both && h('div.segments', { role: 'tablist' }, [[null, 'Toutes'], ['read', 'Livres et BD'], ['listen', 'Podcasts']].map(([k, n]) => h('button', { type: 'button', role: 'tab', 'aria-selected': String(kind === k), onclick: () => { kind = k; void draw() } }, tr(n)))),
        x.share && list.length > 1 && button(sorting ? tr('Terminé') : tr('Ranger'), sorting ? 'check' : 'sliders-horizontal', () => { sorting = !sorting; void draw() }, sorting ? 'btn-primary' : 'btn-ghost'),
        x.create && !sorting && button(tr('Nouvelle collection'), 'plus', make, 'btn-primary')),
      // Those that folders make and that an administrator took away: they can come back.
      !library && x.hidden?.length > 0 && h('details.co-away', h('summary', many(x.hidden.length, '{n} collection écartée', '{n} collections écartées')), h('p', tr('Des dossiers font ces collections, et vous n\'en vouliez pas.')),
        h('div.co-row', x.hidden.map(c => { const say = tr('Remettre « {name} »', { name: c.name }); return button(c.name, 'undo-2', async () => { if (await doing(async () => { await A.api.post(`${API}/${c.id}/back`); return true })) changed() }, 'btn-ghost', { title: say, 'aria-label': say }) }))),
      shown.length
        ? h('div.co-tiles', shown.map((c, n) => h('div', tile(c), sorting && h('div.co-move',
          button('', 'arrow-left', () => move(shown, n, -1), 'btn-ghost.btn-icon', { disabled: n === 0, 'aria-label': tr('Avancer') }),
          button('', 'arrow-right', () => move(shown, n, 1), 'btn-ghost.btn-icon', { disabled: n === shown.length - 1, 'aria-label': tr('Reculer') })))))
        : h('div.co-none', h('img', { src: EMPTY, alt: '', width: 210 }),
          h('p.co-lead', tr(kind === 'listen' ? 'Aucune collection de podcasts.' : 'Aucune collection.')),
          h('p', tr(x.create ? 'Réunissez un univers, un auteur ou une époque : les livres, les livres audio et les BD ensemble, chaque saga à sa place.' : 'Les collections que les administrateurs feront paraîtront ici.')),
          x.create && button(tr('Nouvelle collection'), 'plus', make, 'btn-primary'))))
  }
  const move = async (list, n, by) => {
    const ids = list.map(c => c.id);
    [ids[n], ids[n + by]] = [ids[n + by], ids[n]]
    await doing(() => A.api.put(`${API}/order`, ids)); changed()
  }
  return alive(el, draw)
}

// ================================================================== the page of one

function onePage(el, where) {
  const id = where.rest
  let by = 'saga', undo = [], first = true
  // The hand of covers stays the same by year.
  const kept = {}
  const clear = () => { undo.forEach(f => f()); undo = [] }
  const draw = async () => {
    let x
    try { x = await A.api.get(`${API}/${encodeURIComponent(id)}${by === 'year' ? '?by=year' : ''}`) } catch (e) {
      clear()
      el.replaceChildren(h('div.page.co-none', h('img', { src: 'logo/owl-oops.webp', alt: '', width: 230 }), h('p.co-lead', e?.status === 404 ? tr('Cette collection n\'est pas là.') : trServer(e?.message ?? '')), link('/p/collections/all', { class: 'btn btn-ghost' }, tr('Toutes les collections'))))
      return
    }
    if (!el.isConnected) return
    clear()
    const c = x.card, listen = c.kind === 'listen'
    const body = h('div.co-body'), glance = h('div.co-glance')
    const facts = [years(c), ...counted(c), !listen && x.duration > 0 && c.counts.audiobook && hours(x.duration), listen && x.last && tr('Dernier épisode le {day}', { day: day(x.last) })].filter(Boolean)
    const sagas = x.sections.filter(s => s.type === 'saga')
    // More than two sagas: all of them at a glance first, each one with its volumes behind it.
    const brief = !listen && by === 'saga' && sagas.length > 2 && sagas.every(s => s.card)
    const page = h('div.co-page',
      blurred(c),
      h('div.co-sheet',
        head(x, facts, () => openEdit(c.id, 'contents'), () => openEdit(c.id, 'about'), Object.assign(kept, { year: by === 'year' })),
        brief && glance,
        !listen && !brief && by === 'saga' ? body : [!listen && x.years.length > 2 && timeline(x.years, y => { by = 'year'; void draw().then(() => jump(`y${y}`)) }), body]))
    el.replaceChildren(page)
    fits(page)
    if (brief) undo.push(A.ui.shelf(glance, { label: c.name, kind: sagas[0].kind, rows: sagas.length > 12 ? 2 : 1, parts: atGlance(x) }))
    if (listen) undo.push(...drawShows(body, x))
    else undo.push(...drawBooks(body, x, by, v => { by = v; void draw() }))
    // What other plugins say of all of it: the map of its world, its pictures.
    if (!listen && A.details.drawSections) { const wide = h('div.co-others'); body.after(wide); undo.push(A.details.drawSections(wide, { type: 'group', id: c.id, name: c.name, kind: c.kind, series: [...new Set(x.sections.flatMap(s => [s.series, ...(s.cards ?? []).map(k => k.item?.seriesId ?? k.id)]).filter(Number))], items: [...new Set(x.sections.flatMap(s => (s.cards ?? []).map(k => k.item?.id)).filter(Number))] })) }
    if (c.total === 0) body.replaceChildren(h('div.co-none', h('img', { src: 'logo/owl-searching.webp', alt: '', width: 210 }), h('p.co-lead', tr('Rien ici pour l\'instant.')), h('p', tr('Ajoutez des séries et des livres, ou dites ce qui doit y entrer tout seul.')),
      h('div.co-row', button(tr('Ajouter'), 'plus', () => openEdit(c.id, 'contents'), 'btn-primary'), button(tr('Remplissage automatique'), 'sparkles', () => openEdit(c.id, 'rules')))))
    if (first) { first = false; const ask = takeAsk(id); if (ask) openEdit(id, ask) }
  }
  const stop = alive(el, draw)
  return () => { stop(); clear() }
}

/** The picture of the collection, very much out of focus, behind the whole page. */
function blurred(c) {
  const key = c.banner?.key ?? c.cover.key ?? c.cover.keys?.[0], url = c.banner?.url ?? c.cover.url ?? (key && picture(key, 200))
  return url && h('div.atmosphere', { 'aria-hidden': 'true' }, h('div', h('img', { src: url, alt: '', 'data-on': 'true' })))
}

/** The head of the page: the card of the home page, as wide as the page. Its covers are held like a hand of books, and each leads to its book. */
function head(x, facts, add, edit, kept) {
  const c = x.card, listen = c.kind === 'listen'
  const wide = c.banner?.url ?? (c.banner?.key && picture(c.banner.key, 1920)), tall = c.banner?.tall
  const own = c.cover.url ? [{ src: c.cover.url, name: c.name }] : c.cover.key ? [{ src: picture(c.cover.key, 400), name: c.name }] : []
  const all = [...own, ...x.sections.flatMap(s => (s.type === 'saga' || s.type === 'show' ? [{ key: s.cover, name: s.title, to: s.series && `/series/${s.series}` }] : s.type === 'solo' || s.type === 'covers'
    ? s.cards.slice(0, 6).map(k => (k.item ? { key: k.item.cover, name: k.item.title ?? k.seriesName, to: `/item/${k.item.id}` } : { key: k.cover, name: k.name, to: `/series/${k.id}` })) : [])).filter(v => v.key).map(v => ({ ...v, src: picture(v.key, 400) }))]
  // A collection of one saga: its volumes.
  if (all.length < 3) for (const s of x.sections) if (s.type === 'saga') all.push(...s.cards.slice(1, 5).filter(k => k.item?.cover).map(k => ({ src: picture(k.item.cover, 400), name: k.item.title ?? '', to: `/item/${k.item.id}` })))
  const seen = new Set(), hand = all.filter(v => !seen.has(v.src) && seen.add(v.src)), some = kept.year && kept.hand ? kept.hand : (kept.hand = hand.slice(0, hand.length === 4 ? 3 : 5))
  return h('header.deal', { class: listen ? 'deal-square' : '' },
    h('div.deal-back', { 'aria-hidden': 'true' }, wide ? h('picture', tall && h('source', { media: '(max-aspect-ratio: 4/5)', srcset: picture(tall, 960) }), h('img', { src: wide, alt: '' })) : some[0] && h('img.deal-far', { src: some[0].src, alt: '' })),
    h('div.deal-said',
      h('nav.path', link('/p/collections/all', {}, tr('Collections'))),
      h('h1', c.name),
      h('div.facts', facts.map(f => h('span', f)), c.adult && h('span', h('b.co-age', '18+')), c.personal && h('span.co-mine', icon(c.shown || c.lent ? 'users' : 'lock'), tr(c.lent ? 'On vous la montre' : c.shown ? 'Montrée à quelques-uns' : 'À vous seul'))),
      x.text && about(x.text, kept),
      h('div.co-do',
        x.next && button(`${tr(x.next.started ? 'Reprendre' : square(x.next.kind) ? 'Écouter' : 'Commencer')}`, square(x.next.kind) ? 'headphones' : 'book-open', () => begin(x.next), 'btn-primary', { title: x.next.title }),
        x.next && h('span.co-next', x.next.title),
        pinButton(c),
        c.edits && button(tr('Ajouter'), 'plus', add),
        c.edits && button(tr('Modifier'), 'pencil', edit)),
      !listen && c.done > 0 && h('div.co-read', h('div.meter', h('span', { style: { width: `${100 * c.done / c.total}%` } })), h('p', tr('{n} sur {total} terminés', { n: num(c.done), total: num(c.total) })))),
    h('div.deal-hand', some.map((v, n) => {
      const side = some.length === 2 ? n - .5 : Math.ceil(n / 2) * (n % 2 ? -1 : 1), pic = h('img', { src: v.src, alt: '' })
      return h(v.to ? 'button' : 'span', { style: { '--at': String(side), zIndex: String(10 - n) }, ...(v.to ? { type: 'button', title: v.name, 'aria-label': v.name, onclick: () => A.navigate(v.to) } : {}) }, pic)
    })))
}

/** Those that somebody keeps in the side menu, by their number. */
const pins = () => { try { return JSON.parse(A.prefs.get('pins') ?? '[]') } catch { return [] } }
function pin(id, on) { const now = pins().filter(v => v !== id); A.prefs.set('pins', JSON.stringify(on ? [...now, id] : now)); at = 0; void all().then(() => A.refresh()) }
function pinButton(c) {
  const b = h('button.btn.btn-ghost.btn-icon', { type: 'button' })
  const draw = () => { const on = pins().includes(c.id), name = tr(on ? 'Retirer du menu' : 'Garder dans le menu'); b.replaceChildren(icon(on ? 'pin-off' : 'pin')); b.title = name; b.setAttribute('aria-label', name); b.setAttribute('aria-pressed', String(on)) }
  b.onclick = () => { const on = !pins().includes(c.id); pin(c.id, on); draw(); A.toast(tr(on ? 'Dans le menu, sous les bibliothèques.' : 'Retirée du menu.'), 'ok') }
  draw(); return b
}

/** What the collection is about, under its name: its first lines, and the rest when it is asked for. */
function about(text, kept) {
  const p = h('p.co-about', text), more = h('button.co-more', { type: 'button', hidden: true })
  const draw = () => { p.classList.toggle('open', !!kept.said); more.textContent = tr(kept.said ? 'Réduire' : 'Tout lire'); more.setAttribute('aria-expanded', String(!!kept.said)) }
  more.onclick = () => { kept.said = !kept.said; draw() }
  draw()
  return h('div.co-story', p, more)
}
/** The button is there only when lines are missing. */
function fits(page) {
  const p = page.querySelector('.co-about'), more = page.querySelector('.co-more')
  if (!p) return
  const look = () => { if (!p.classList.contains('open')) more.hidden = p.scrollHeight <= p.clientHeight + 2 }
  look(); more.hidden &&= !p.classList.contains('open')
  new ResizeObserver(look).observe(p)
}

/** The parts of the shelf at the top: the sagas, then what stands alone. */
function atGlance(x) {
  const parts = [], sagas = x.sections.filter(s => s.type === 'saga')
  parts.push({ key: tr('Sagas et séries'), cards: sagas.map(s => ({ series: s.card, book: null, hand: s.hand ?? null })) })
  for (const s of x.sections) if (s.type === 'solo') parts.push({ key: tr(ALONE[s.kind] ?? ''), total: s.count, cards: s.cards.slice(0, 40).map(k => ({ series: null, book: k, hand: null })) })
  return parts
}

function hours(s) { const n = Math.round(s / 3600); return n > 0 ? tr('{n} h d\'écoute', { n: num(n) }) : null }
function begin(next) { if (square(next.kind)) void A.player.playItem(next.id); else A.navigate(`/read/${next.id}`) }
const jump = key => document.querySelector(`[data-part="${CSS.escape(key)}"]`)?.scrollIntoView({ behavior: matchMedia('(prefers-reduced-motion: reduce)').matches ? 'auto' : 'smooth', block: 'start' })

/** How many books came out each year, from the first to the last. A bar leads to its year. */
function timeline(list, go) {
  const from = list[0][0], end = list.at(-1)[0], span = end - from + 1
  // Four thousand years do not fit: several years a bar, then.
  const step = [1, 2, 5, 10, 25, 50, 100, 250].find(n => span / n <= 110) ?? 500
  const start = Math.floor(from / step) * step, bars = []
  for (let y = start; y <= end; y += step) bars.push({ y, books: list.filter(([v]) => v >= y && v < y + step) })
  const most = Math.max(...bars.map(b => b.books.reduce((n, v) => n + v[1], 0)))
  return h('div.co-time', { role: 'group', 'aria-label': tr('Par année') },
    h('span.co-end', from),
    h('div.co-bars', bars.map(b => {
      const n = b.books.reduce((s, v) => s + v[1], 0)
      if (!n) return h('i')
      const first = b.books[0][0], name = `${step === 1 ? first : `${b.y} – ${b.y + step - 1}`} : ${many(n, '{n} titre', '{n} titres')}`
      return h('button', { type: 'button', title: name, 'aria-label': name, onclick: () => go(first) }, h('span', { style: { height: `${22 + 78 * Math.sqrt(n / most)}%` } }))
    })),
    h('span.co-end', end))
}

/** Books, audiobooks, comics and manga: each saga on a shelf of its own, then those that stand alone, by kind. */
function drawBooks(body, x, by, turn) {
  const undo = [], sagas = x.sections.filter(s => s.type === 'saga')
  if (x.years.length > 1) body.append(h('div.co-bar',
    h('div.segments', { role: 'tablist' }, [['saga', 'collection', 'Par saga'], ['year', 'calendar-range', 'Par année']].map(([k, i, n]) => h('button', { type: 'button', role: 'tab', 'aria-selected': String(by === k), onclick: () => turn(k) }, icon(i), tr(n)))),
    by === 'saga' && x.sections.length > 3 && h('div.co-jump', x.sections.map(s => h('button.chip', { type: 'button', onclick: () => jump(s.key) }, icon(KINDS[s.kind]?.icon ?? 'layers'), sectionName(s))))))
  const both = new Set(sagas.map(s => s.kind)).size > 1, apart = new Set(sagas.map(s => s.kind))
  // Two short sagas that follow each other share a line.
  const short = s => s?.type === 'saga' && s.count <= (square(s.kind) ? 3 : 4)
  const half = new Set()
  x.sections.forEach((s, n) => { if (short(s) && !half.has(s.key) && short(x.sections[n + 1])) { half.add(s.key); half.add(x.sections[n + 1].key) } })
  const shelves = sagas.length ? h('div.co-sagas') : null
  if (shelves) body.append(shelves)
  for (const s of x.sections) {
    const shelf = h('div')
    const head = [years(s), many(s.count, s.type === 'covers' ? '{n} série' : KINDS[s.kind]?.one ?? '{n} titre', s.type === 'covers' ? '{n} séries' : KINDS[s.kind]?.more ?? '{n} titres')]
    if (s.type === 'saga') {
      shelves.append(h('section.surface.co-saga', { 'data-part': s.key, class: half.has(s.key) ? 'co-half' : '' },
        s.cover && h('div.co-wash', h('img', { src: picture(s.cover, 200), alt: '', loading: 'lazy' })),
        h('header',
          h('div.co-grow',
            h('h2', s.series ? link(`/series/${s.series}`, {}, s.title) : s.title),
            h('div.facts', both && h('span.co-kind', icon(KINDS[s.kind].icon), tr(KINDS[s.kind].name)), head.filter(Boolean).map(f => h('span', f)), s.authors && h('span', s.authors.split(',')[0]))),
          s.done > 0 && h('div.co-mini', { title: tr('{n} sur {total} terminés', { n: s.done, total: s.count }) }, h('div.meter', h('span', { style: { width: `${100 * s.done / s.count}%` } })), `${s.done} / ${s.count}`),
          s.series && s.count > s.cards.length && link(`/series/${s.series}`, { class: 'btn btn-ghost co-small' }, tr('Tout voir'))),
        shelf))
      undo.push(A.ui.row(shelf, { inside: true, cards: s.cards.map(k => volume(k)) }))
    } else if (s.type === 'year') {
      // A year is as wide as its books: the years follow each other like the pages of a calendar.
      const n = s.cards.length, line = body.lastElementChild?.classList.contains('co-years-line') ? body.lastElementChild : body.appendChild(h('div.co-years-line'))
      line.append(h('section', { 'data-part': s.key, style: { width: `min(100%, calc(${n} * 10.25rem * var(--card-scale, 1) + ${n - 1} * var(--card-gap, 1.25rem) * 1.14))` } }, h('h2', s.title ?? tr('Sans date'), n > 1 && h('small', num(s.count))), shelf))
      undo.push(A.ui.grid(shelf, { square: false, cards: s.cards.map(k => ({ ...k, under: authorOf(k) ?? undefined })) }))
    } else {
      body.append(h('section.co-solo', { 'data-part': s.key },
        h('h2.sect-title', s.type === 'solo' && apart.has(s.kind) ? tr(ALONE[s.kind]) : sectionName(s), h('small', num(s.count))), shelf))
      // Next to each other, a book that stands alone says who wrote it, and when.
      undo.push(A.ui.grid(shelf, { square: square(s.kind), cards: s.cards.map(k => (k.item ? { ...k, under: [authorOf(k), k.item.year].filter(Boolean).join(' · ') || undefined } : k)) }))
    }
  }
  return undo
}
/** Under the name of its saga, a book has its number and its title: "Volume 3 Journey to the Centre of the Earth". */
const volume = k => ({ ...k, here: true, seriesName: k.item.saga ? '' : k.seriesName, under: k.item.year ? String(k.item.year) : undefined, item: k.item.saga ? { ...k.item, saga: null, sagaNumber: null, number: k.item.sagaNumber ?? k.item.number, numberKind: (k.item.sagaNumber ?? k.item.number) == null ? 'none' : 'volume', numberLabel: null } : k.item })
const ALONE = { book: 'Livres hors saga', audiobook: 'Livres audio hors saga', comic: 'BD seules', manga: 'Mangas seuls' }
const authorOf = k => k.authors?.split(',')[0] ?? null
const sectionName = s => (s.type === 'saga' ? s.title : s.type === 'covers' ? tr('Sagas et séries') : tr(KINDS[s.kind]?.name ?? ''))

/** Podcasts: what came out last on one side, the shows on the other. */
function drawShows(body, x) {
  const part = t => x.sections.filter(s => s.type === t), shows = part('show')
  const lists = [[tr('Épisodes choisis'), part('chosen')[0]], [tr('Derniers épisodes'), part('latest')[0]]].filter(l => l[1]).map(([title, s]) => ({ s, title, box: h('div') }))
  const main = h('div.co-main', lists.map(l => h('section', { 'data-part': l.s.key }, h('h2.sect-title', l.title, h('small', num(l.s.count))), l.box)))
  const side = shows.length > 0 && h('aside.co-shows', h('h2.sect-title', tr('Émissions'), h('small', num(shows.length))), h('div', shows.map(s => {
    const last = s.cards[0]
    return h('div.surface.co-show',
      link(`/series/${s.series}`, { class: 'card', tabindex: -1 }, h('div.card-img', s.cover ? h('img', { src: picture(s.cover, 200), alt: '', loading: 'lazy' }) : h('div.co-bare', icon('mic')))),
      h('div.co-grow',
        h('h3', link(`/series/${s.series}`, {}, s.title)),
        s.authors && h('p', s.authors.split(',').slice(0, 2).join(', ')),
        h('p', [many(s.count, '{n} épisode', '{n} épisodes'), s.last && day(s.last)].filter(Boolean).join(' · ')),
        last && h('button.co-last', { type: 'button', title: tr('Écouter'), onclick: () => void A.player.playItem(last.episode.item.id) }, icon('play'), h('span', last.episode.item.title ?? last.episode.item.fileName))))
  })))
  body.append(h('div.co-two', { class: side && lists.length ? '' : 'co-one' }, lists.length > 0 && main, side))
  return lists.map(l => A.ui.episodes(l.box, { cards: l.s.cards, named: true }))
}
