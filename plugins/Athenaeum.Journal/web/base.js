const A = window.Athenaeum.plugin('journal'), API = 'api/plugins/journal', ID = '6f0d8a52-2f6b-4d0e-9d57-0b7c1e9a43f1', C = A.charts
/** French is the text itself; the other languages come from words/, one at a time. */
const LANGS = A.words('Athenaeum.Journal')

// ------------------------------------------------------------------ words, numbers, elements

/** The text of the interface: the French one is its name. */
const tr = (s, vars) => { let r = (A.lang() === 'fr' ? null : LANGS[A.lang()]?.[s]) ?? s; if (vars) for (const k of Object.keys(vars)) r = r.split(`{${k}}`).join(String(vars[k])); return r }
const num = (n, digits = 0) => Number(n).toLocaleString(A.locale(), { maximumFractionDigits: digits })
/** One, or several; Russian and Arabic have their word for a few in "…|few". */
const many = (n, one, more) => { const kind = new Intl.PluralRules(A.locale()).select(n), few = kind === 'few' || kind === 'two' ? LANGS[A.lang()]?.[`${more}|${kind}`] ?? LANGS[A.lang()]?.[`${more}|few`] : null; return few ? few.split('{n}').join(num(n)) : tr(kind === 'one' ? one : more, { n: num(n) }) }

/** h('div.card', { onclick }, 'words', another): what comes from a file is always text, never HTML. */
function h(what, props, ...inside) {
  const [tag, ...classes] = what.split('.'), el = document.createElement(tag || 'div')
  if (classes.length) el.className = classes.join(' ')
  if (props && (props instanceof Node || typeof props !== 'object' || Array.isArray(props))) { inside.unshift(props); props = null }
  for (const [k, v] of Object.entries(props ?? {})) {
    if (v == null) continue
    if (k.startsWith('data-')) { el.setAttribute(k, String(v)); continue }
    if (v === false) continue
    if (k === 'class') el.className += ` ${v}`
    else if (k === 'style') for (const [n, x] of Object.entries(v)) n.startsWith('--') ? el.style.setProperty(n, x) : el.style[n] = x
    else if (k.startsWith('on') || k === 'value' || k === 'checked' || k === 'disabled') el[k] = v
    else el.setAttribute(k, v === true ? '' : v)
  }
  el.append(...inside.flat(9).filter(x => x != null && x !== false && x !== ''))
  return el
}
const ic = name => { const s = h('span.jo-i'); s.innerHTML = ICONS[name] ?? ''; return s }
/** Draws something that a function of the interface puts in an element. */
const into = (what, f) => { const el = h(what); queueMicrotask(() => f(el)); return el }

const zone = (() => { try { return Intl.DateTimeFormat().resolvedOptions().timeZone } catch { return '' } })()
const Z = `zone=${encodeURIComponent(zone)}`
const local = d => new Date(`${d}T12:00:00`)
const day = (d, o = { weekday: 'long', day: 'numeric', month: 'long' }) => local(d).toLocaleDateString(A.locale(), o)
const short = d => day(d, { day: 'numeric', month: 'short', year: 'numeric' })
/** "25 min", "3 h", "3 h 20". */
const time = s => { const m = Math.round(s / 60); return m < 60 ? tr('{n} min', { n: m }) : m < 600 && m % 60 ? tr('{h} h {m}', { h: Math.floor(m / 60), m: String(m % 60).padStart(2, '0') }) : tr('{n} h', { n: num(m / 60) }) }
const hours = s => tr('{n} h', { n: num(s / 3600, s < 36000 ? 1 : 0) })
const cover = (key, w = 200) => (key ? `img/${key}/${w}` : null)
const open = b => A.navigate(`/item/${b.itemId ?? b.id}`)
const COLOURS = { yellow: '#e2b93b', green: '#5bb974', blue: '#5a9cf0', pink: '#e5739d', violet: '#a184ec' }
const pref = (k, or) => { try { return JSON.parse(A.prefs.get(k)) ?? or } catch { return or } }

/** A cover, with the drawn one of the interface when there is none. */
const picture = (b, w = 90) => (b.cover ? h('img.jo-pic', { src: cover(b.cover, w > 120 ? 400 : 200), alt: '', loading: 'lazy' }) : h('span.jo-pic.jo-none', { 'aria-hidden': 'true' }, ic('book')))

// ------------------------------------------------------------------ what the server says

let known = null, asking = null, askedAt = 0
/** The first page and the cards share one answer, kept for a minute. */
function mine(fresh) {
  if (!fresh && known && Date.now() - askedAt < 60_000) return Promise.resolve(known)
  return asking ??= A.api.get(`${API}?${Z}`).then(x => { known = x; askedAt = Date.now(); return x }).finally(() => { asking = null })
}
const watchers = new Set()
/** After a change: whatever is on the page is drawn again. */
const changed = async () => { askedAt = 0; await mine(true).catch(() => {}); watchers.forEach(f => f()) }
function alive(el, draw) { const again = () => { if (el.isConnected) draw(); else watchers.delete(again) }; watchers.add(again); draw(); return () => watchers.delete(again) }
/** What the server says, in the language of the page. A number in it is a value. */
const said = text => { const n = /\d+/.exec(text ?? '')?.[0], known = tr(text); return !text ? tr('Le serveur ne répond pas.') : known !== text || !n ? known : tr(text.replace(n, '{n}'), { n }) }
const oops = e => A.toast(said(e?.message), 'error')

// ------------------------------------------------------------------ badges

/** Their names, what they ask for, and the drawing in the middle. {n} is the number of the level. */
const BADGES = {
  books: ['Rat de bibliothèque', '{n} livres lus', 'book'], drawn: ['Bulles en tête', '{n} BD et mangas lus', 'layers'], told: ['Tout ouïe', '{n} livres audio écoutés', 'headphones'], shows: ['Dans le poste', '{n} épisodes écoutés', 'mic'],
  big: ['Les gros morceaux', '{n} livres de plus de 13 heures', 'mountain'], small: ['Petites douceurs', '{n} livres courts', 'cookie'], again: ['On y revient', '{n} livres relus', 'repeat'], sagas: ['Jusqu\'au dernier tome', '{n} séries lues en entier', 'library'],
  pages: ['Tourne-page', '{n} pages tournées', 'file'], read: ['Le temps de lire', '{n} heures de lecture', 'hourglass'], heard: ['Le temps d\'écouter', '{n} heures d\'écoute', 'audio'], days: ['Jour après jour', '{n} jours de lecture', 'calendar'], streak: ['Sans interruption', '{n} jours de suite', 'flame'],
  night: ['Oiseau de nuit', '{n} nuits à lire après minuit', 'moon'], dawn: ['Lève-tôt', '{n} matins à lire avant 8 h', 'sunrise'], noon: ['La pause de midi', '{n} midis avec un livre', 'coffee'],
  authors: ['Carnet d\'adresses', '{n} auteurs différents', 'feather'], genres: ['Touche-à-tout', '{n} genres différents', 'shapes'], voices: ['Les voix', '{n} narrateurs différents', 'speech'], tongues: ['Polyglotte', 'Des livres en {n} langues', 'languages'],
  old: ['Vieilles pages', '{n} livres d\'avant 1930', 'scroll'], fresh: ['Encre fraîche', '{n} livres lus l\'année de leur sortie', 'sparkles'], ages: ['Voyage dans le temps', 'Des livres de {n} décennies', 'clock'], devices: ['Partout avec soi', 'Lu sur {n} sortes d\'appareils', 'devices'],
  marks: ['Le surligneur', '{n} passages surlignés', 'highlighter'], notes: ['Dans la marge', '{n} notes écrites', 'pencil'], stars: ['Bon juge', '{n} livres notés', 'star'], back: ['Mieux vaut tard', '{n} livres repris après deux mois et finis', 'undo'], gulp: ['D\'une traite', '{n} livres finis le jour même', 'zap'], promises: ['Promesse tenue', '{n} défis du mois réussis', 'target'],
  newyear: ['Premier de l\'an', 'Lire dans les trois premières heures de l\'année', 'party'], leap: ['Le jour en plus', 'Lire un 29 février', 'calendar'], ghosts: ['Nuit des fantômes', 'Lire tard le soir du 31 octobre', 'ghost'], gift: ['Sous le sapin', 'Finir un livre à Noël', 'gift'], friday: ['Même pas peur', 'Lire un vendredi 13', 'cat'],
  three: ['Trois dans la journée', 'Finir trois livres le même jour', 'layers'], answer: ['La réponse', 'Finir son quarante-deuxième livre', 'rocket'], clock: ['Tour du cadran', 'Lire à huit heures différentes le même jour', 'clock'], both: ['Des yeux et des oreilles', 'Lire un livre, puis l\'écouter', 'headphones'], patience: ['Longue patience', 'Finir un livre commencé un an plus tôt', 'hourglass'], marathon: ['Marathon', 'Six heures de lecture dans la journée', 'mountain'], summer: ['Le plus long jour', 'Lire une demi-heure au solstice d\'été', 'sun'],
}
/** The first of its kind, when one is enough for a level. */
const FIRST = { books: 'Un premier livre lu', drawn: 'Une première BD lue', told: 'Un premier livre audio écouté', big: 'Un livre de plus de 13 heures', again: 'Un livre relu', sagas: 'Une série lue en entier', old: 'Un livre d\'avant 1930', fresh: 'Un livre lu l\'année de sa sortie', marks: 'Un premier passage surligné', notes: 'Une première note écrite', stars: 'Un premier livre noté', back: 'Un livre repris après deux mois et fini', gulp: 'Un livre fini le jour même', promises: 'Un défi du mois réussi' }
const asksFor = (key, n) => (n === 1 && FIRST[key] ? tr(FIRST[key]) : tr(BADGES[key][1], { n: num(n) }))
const GROUPS = { shelf: 'La bibliothèque', time: 'Le temps', far: 'Les horizons', pen: 'La plume', secret: 'Les secrets' }
const levelOf = b => b.won.filter(Boolean).length
/** From copper to gold, then to stones: the metal says how far it goes, whatever the number of levels. */
const METALS = [['#6d727b', '#3f434a'], ['#d08c5c', '#7c4322'], ['#c9d2de', '#6f7c8d'], ['#f3cf6b', '#a87412'], ['#7fe0c3', '#17795f'], ['#8fb8ff', '#2a56b8'], ['#e6a0ff', '#7a2fb0'], ['#ff9a8d', '#b02a35']]
const metalOf = b => { const n = levelOf(b); return b.secret ? (n ? 6 : 0) : n === 0 ? 0 : n === b.steps.length ? Math.min(7, Math.max(3, n)) : Math.min(n, 6) }
/** A seal of wax in its metal, with a drawing, and a small dot for each level. */
function seal(b, size = 84) {
  const [light, dark] = METALS[metalOf(b)], n = levelOf(b), id = `jo${Math.random().toString(36).slice(2, 8)}`, el = h('span.jo-seal', { style: { width: `${size}px` }, 'data-won': n > 0 })
  // A wavy edge: twenty small waves around the circle.
  const p = Array.from({ length: 121 }, (_, i) => { const a = i / 120 * 2 * Math.PI, r = 44 + 2.4 * Math.cos(a * 20); return `${(50 + r * Math.sin(a)).toFixed(1)} ${(50 - r * Math.cos(a)).toFixed(1)}` }).join('L')
  const dots = b.secret ? '' : b.steps.map((_, i) => { const a = (i - (b.steps.length - 1) / 2) * .26 + Math.PI; return `<circle cx="${(50 + 37 * Math.sin(a) * -1).toFixed(1)}" cy="${(50 - 37 * Math.cos(a)).toFixed(1)}" r="2.1" fill="${i < n ? '#fff' : 'rgba(255,255,255,.25)'}"/>` }).join('')
  el.innerHTML = `<svg viewBox="0 0 100 100" aria-hidden="true"><defs><linearGradient id="${id}" x1="0" y1="0" x2=".7" y2="1"><stop stop-color="${light}"/><stop offset="1" stop-color="${dark}"/></linearGradient></defs><path d="M${p}Z" fill="url(#${id})"/><circle cx="50" cy="50" r="33" fill="rgba(0,0,0,.2)" stroke="rgba(255,255,255,.35)" stroke-width="1"/>${dots}</svg>`
  el.append(ic(b.secret && !n ? 'question' : BADGES[b.key]?.[2] ?? 'star'))
  return el
}
const badgeName = b => (b.secret && !levelOf(b) ? tr('Encore un secret') : tr(BADGES[b.key][0]))
const badgeText = b => { const n = levelOf(b); return b.secret ? (n ? tr(BADGES[b.key][1]) : tr('On ne le découvre qu\'en le gagnant.')) : asksFor(b.key, b.steps[Math.min(n, b.steps.length - 1)]) }
