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
/** The words of a map in the language of the page; failing that in English, which more people read than the language it happened to be made in. French has its own: a map that says nothing of it was made in it. */
const inWords = (all, text) => all?.[A.lang()] || (A.lang() !== 'fr' && all?.en) || text || ''
/** What a thing is called: "Port-Réal" for "King's Landing". */
const called = x => inWords(x?.names, x?.name)
/** What is said of a thing. */
const noted = x => inWords(x?.notes, x?.note) || null
/** A few words that are a text of their own: about a world, or what one learns. */
const stated = x => inWords(x?.texts, x?.text)
const clamp = (v, a, b) => Math.max(a, Math.min(b, v))
/** The engines that draw in three dimensions: they come the first time that something needs them. */
let engine = null; const engines = () => (engine ??= import(new URL(`${API}/engines.js?v=${known?.engines ?? ''}`, document.baseURI).href).catch(e => { engine = null; throw e }))
const solid = (() => { let ok = null; return () => { if (pref('flat', false)) return false; if (ok == null) try { const c = document.createElement('canvas').getContext('webgl2'); ok = !!c && c.getParameter(c.MAX_TEXTURE_SIZE) >= 4096 && !!c.getExtension('EXT_color_buffer_float') | !!c?.getExtension('EXT_color_buffer_half_float'); c?.getExtension('WEBGL_lose_context')?.loseContext() } catch { ok = false } return !!ok } })()
const weak = () => Math.min(innerWidth, innerHeight) < 620 || (navigator.deviceMemory ?? 8) < 4 || (navigator.hardwareConcurrency ?? 8) < 4
/** Something is only drawn while it can be seen: a page may have several maps. */
const whenSeen = (el, on, off) => { const o = new IntersectionObserver(e => { e.at(-1).isIntersecting ? on() : off?.() }, { rootMargin: '160px' }); o.observe(el); return () => o.disconnect() }
const calm = () => matchMedia('(prefers-reduced-motion: reduce)').matches

// ------------------------------------------------------------------ the worlds

let known = null, asking = null, askedAt = 0
function all(fresh) { if (!fresh && known && Date.now() - askedAt < 60_000) return Promise.resolve(known); return asking ??= A.api.get(API).then(x => { known = x; askedAt = Date.now(); A.refresh(); return x }).finally(() => { asking = null }) }
const worldsOf = (itemId, seriesId) => (known?.worlds ?? []).filter(w => w.sheets.length && (w.items.includes(itemId) || w.series.includes(seriesId)))
const pictureUrl = (world, name) => new URL(`${API}/${world}/picture/${name}`, document.baseURI).href

// ------------------------------------------------------------------ a place in the story

/** What is a moment in a sheet, wherever it is written. */
const moments = sheet => [...(sheet.places ?? []).flatMap(p => [p.when, ...(p.told ?? []).map(f => f.when)]), ...(sheet.lines ?? []).flatMap(l => [l.when, l.until, ...(l.stages ?? []).map(g => g.when)]), ...(sheet.people ?? []).flatMap(p => [p.when, ...p.facts.map(f => f.when)]), ...(sheet.ties ?? []).map(v => v.when)].filter(Boolean)

/**
 * Where a reader is in a world of several books: 2.4 is four tenths into the third. The books come in the order of the story, and the same one read
 * and listened to is one step. What is learned at a moment is known when the reader has come to it. A map that counts in chapters says "13 of 73": the place in a book
 * is then counted in its chapters too, once the server has said where they end in that very one.
 */
function storyOf(x) {
  // `vol`: a volume that holds several books of the story, or a part of one: where each of them ends in it, where it begins in the first and where it stops in the last.
  const steps = x.steps, of = new Map(), ends = new Map(), vol = new Map(); steps.forEach((st, i) => { st.name = st.title; st.books.forEach(b => { of.set(b.id, i); if (b.last) { const n = b.last - i; vol.set(b.id, { ends: b.ends?.length === n ? b.ends : Array.from({ length: n }, (_, k) => (k + 1) / n), from: b.from ?? 0, until: b.until ?? 1 }) } }) })
  const at = m => (!m ? -1 : Array.isArray(m) ? m[0] - 1 + (m.length > 2 ? m[1] / m[2] : m[1]) : m.book < 0 ? -m.book - 1 + m.at : of.has(m.book) ? of.get(m.book) + m.at : 0)
  const scaled = (id, p) => { const o = vol.get(id); if (o) { const n = o.ends.length; if (p >= 1) return n - 1 + o.until; if (p <= 0) return o.from; const k = Math.max(0, o.ends.findIndex(v => p < v)), a = k ? o.ends[k - 1] : 0, lo = k ? 0 : o.from, hi = k === n - 1 ? o.until : 1; return k + lo + (p - a) / (o.ends[k] - a) * (hi - lo) } const e = ends.get(id); if (!e || p <= 0 || p >= 1) return clamp(p, 0, 1); let k = 0; while (k < e.length && e[k] <= p) k++; const a = k ? e[k - 1] : 0, b = e[k] ?? 1; return clamp((k + (b > a ? (p - a) / (b - a) : 0)) / e.length, 0, .9999) }
  const count = () => { let m = 0; steps.forEach((st, i) => { for (const b of st.books) m = Math.max(m, b.finished ? i + (vol.has(b.id) ? scaled(b.id, 1) : 1) : b.percent > 0 ? i + scaled(b.id, b.percent) : 0) }); return m }
  const need = new Map(), chapters = m => { if (Array.isArray(m) ? m.length > 2 : m?.of) { const r = Array.isArray(m) ? m[0] : m.book < 0 ? -m.book : (of.get(m.book) ?? -1) + 1; if (r > 0) need.set(r, Array.isArray(m) ? m[2] : m.of) } }
  for (const v of x.world.sheets) { moments(v).forEach(chapters); for (const y of v.sky?.years ?? []) chapters(y[0]) }
  const story = {
    // None of its books is in the library: nobody can be told too much, and all of it is shown.
    steps, count: Math.max(1, steps.length), at, mine: steps.some(st => st.books.length) ? count() : steps.length, of, need,
    /** "Livre 2, chapitre 14", or "Livre 2, 34 %" when nobody counted. */
    say: v => {
      if (v <= 0) return tr('Dès le début'); if (v >= steps.length) return tr('À la fin')
      const i = Math.floor(v), n = need.get(i + 1), book = called(steps[i]) || tr('Livre {n}', { n: i + 1 }), part = n ? tr('chapitre {n}', { n: Math.min(n, Math.max(1, Math.ceil(v % 1 * n - 1e-6))) }) : tr('{n} %', { n: Math.round(v % 1 * 100) })
      return steps.length > 1 ? tr('{book}, {part}', { book, part }) : part[0].toUpperCase() + part.slice(1)
    },
    /** From a number to what is kept: the first form of the book at that step. */
    moment: v => { if (v <= 0) return null; const i = Math.min(Math.floor(v), steps.length - 1), b = steps[i]?.books.find(v => !vol.has(v.id)), n = need.get(i + 1), m = { book: b ? b.id : -i - 1, at: +(v - i).toFixed(4) }; return n && Math.abs((v - i) * n - Math.round((v - i) * n)) < .01 ? { ...m, chapter: Math.round((v - i) * n), of: n } : m },
    /** Further on, as the person reads on: the reader and the player say so. */
    move(id, percent) { if (of.has(id)) { const v = of.get(id) + scaled(id, percent); this.here = v; if (v > this.mine) this.mine = v } },
    /** Asks where the chapters end; `then` is called when that changed the place of the reader. */
    async count2(then) {
      if (!need.size || !steps.some(st => st.books.length)) return
      let r; try { r = await A.api.get(`${API}/${x.world.id}/chapters?need=${[...need].map(([a, b]) => `${a}:${b}`).join(',')}`) } catch { return }
      for (const [id, e] of Object.entries(r)) ends.set(+id, e); const m = count(); if (ends.size && Math.abs(m - this.mine) > 1e-4) { this.mine = m; then?.() }
    },
  }
  return story
}
