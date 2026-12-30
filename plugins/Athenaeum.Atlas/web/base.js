const A = window.Athenaeum.plugin('atlas'), API = 'api/plugins/atlas', ID = 'a3b1f7c6-90d4-4f5e-8c1b-5de2a7f04c19'
/** French is the text itself; the other languages come from words/, one at a time. */
const LANGS = A.words('Athenaeum.Atlas')

// ------------------------------------------------------------------ words, elements

/** The text of the interface: the French one is its name. */
const tr = (s, vars) => { let r = (A.lang() === 'fr' ? null : LANGS[A.lang()]?.[s]) ?? s; if (vars) for (const k of Object.keys(vars)) r = r.split(`{${k}}`).join(String(vars[k])); return r }
const num = (n, d = 0) => Number(n).toLocaleString(A.locale(), { maximumFractionDigits: d })
const many = (n, one, more) => { const kind = new Intl.PluralRules(A.locale()).select(n), few = kind === 'few' || kind === 'two' ? LANGS[A.lang()]?.[`${more}|${kind}`] ?? LANGS[A.lang()]?.[`${more}|few`] : null; return few ? few.split('{n}').join(num(n)) : tr(kind === 'one' ? one : more, { n: num(n) }) }
/** h('div.card', { onclick }, 'words', another): what somebody typed is always text, never HTML. */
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
/** Puts these in an element, in place of what it had; what is null or false is nothing. */
const fill = (el, ...inside) => el.replaceChildren(...inside.flat(5).filter(x => x != null && x !== false && x !== ''))
const NS = 'http://www.w3.org/2000/svg'
const s = (tag, attrs, ...inside) => { const e = document.createElementNS(NS, tag); for (const [k, v] of Object.entries(attrs ?? {})) if (v != null && v !== false) k.startsWith('on') ? e[k] = v : e.setAttribute(k, String(v)); e.append(...inside.flat(5).filter(x => x != null && x !== false)); return e }
const ic = name => { const x = h('span.at-i'); x.innerHTML = ICONS[name] ?? ''; return x }
const button = (cls, name, icon, run, label) => h(`button${cls}`, { type: 'button', title: name, 'aria-label': name, onclick: run }, icon && ic(icon), label)
/** What the server says, in the language of the page. A number in it is a value. */
const said = text => { const n = /\d+/.exec(text ?? '')?.[0], known = tr(text); return !text ? tr('Le serveur ne répond pas.') : known !== text || !n ? known : tr(text.replace(n, '{n}'), { n }) }
const oops = e => A.toast(said(e?.message), 'error')
const uid = () => Array.from(crypto.getRandomValues(new Uint8Array(6)), b => b.toString(16).padStart(2, '0')).join('')
const pref = (k, or) => { try { return JSON.parse(A.prefs.get(k)) ?? or } catch { return or } }
/** The same numbers for the same name: what is drawn by chance is drawn alike on every device. */
const dice = seed => { let a = 2166136261; for (const c of String(seed)) a = Math.imul(a ^ c.charCodeAt(0), 16777619); return () => { a |= 0; a = a + 0x6D2B79F5 | 0; let t = Math.imul(a ^ a >>> 15, 1 | a); t = t + Math.imul(t ^ t >>> 7, 61 | t) ^ t; return ((t ^ t >>> 14) >>> 0) / 4294967296 } }
const clamp = (v, a, b) => Math.max(a, Math.min(b, v))
const calm = () => matchMedia('(prefers-reduced-motion: reduce)').matches

// ------------------------------------------------------------------ the worlds

let known = null, asking = null, askedAt = 0
function all(fresh) { if (!fresh && known && Date.now() - askedAt < 60_000) return Promise.resolve(known); return asking ??= A.api.get(API).then(x => { known = x; askedAt = Date.now(); A.refresh(); return x }).finally(() => { asking = null }) }
const worldsOf = (itemId, seriesId) => (known?.worlds ?? []).filter(w => w.sheets.length && (w.items.includes(itemId) || w.series.includes(seriesId)))
const pictureUrl = (world, name) => new URL(`${API}/${world}/picture/${name}`, document.baseURI).href

// ------------------------------------------------------------------ a place in the story

/**
 * Where a reader is in a world of several books: 2.4 is four tenths into the third. The books come in the order of the story, and the same one read
 * and listened to is one step. What is learned at a moment is known when the reader has come to it.
 */
function storyOf(x) {
  const steps = x.steps, of = new Map(); steps.forEach((st, i) => st.books.forEach(b => of.set(b.id, i)))
  const at = m => (!m ? -1 : m.book < 0 ? -m.book - 1 + m.at : of.has(m.book) ? of.get(m.book) + m.at : 0)
  let mine = 0; steps.forEach((st, i) => { for (const b of st.books) mine = Math.max(mine, b.finished ? i + 1 : b.percent > 0 ? i + b.percent : 0) })
  return {
    steps, count: Math.max(1, steps.length), at, mine, of,
    /** A few words about a moment: "Livre 2, 34 %". */
    say: v => (v <= 0 ? tr('Dès le début') : v >= steps.length ? tr('À la fin') : steps.length > 1 ? tr('{book}, {n} %', { book: steps[Math.floor(v)]?.title ?? tr('Livre {n}', { n: Math.floor(v) + 1 }), n: Math.round(v % 1 * 100) }) : tr('{n} %', { n: Math.round(v % 1 * 100) })),
    /** From a number to what is kept: the first form of the book at that step. */
    moment: v => { if (v <= 0) return null; const i = Math.min(Math.floor(v), steps.length - 1), b = steps[i]?.books[0]; return { book: b ? b.id : -i - 1, at: +(v - i).toFixed(4) } },
    /** Further on, as the person reads on: the reader and the player say so. */
    move(id, percent) { if (of.has(id)) { const v = of.get(id) + percent; this.here = v; if (v > this.mine) this.mine = v } },
  }
}
