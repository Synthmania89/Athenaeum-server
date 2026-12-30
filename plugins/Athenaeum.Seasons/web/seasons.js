// ================================================================== what shows, and the little scene in the corner

const API = 'api/plugins/seasons', ID = '6b1f0e94-2c7d-4a58-9f3e-d15a8c60b7e2'
const START = { on: true, place: 'auto', fall: 'normal', piles: true, string: true, friend: true, size: 'm', side: 'end', hat: true, hello: true, world: true, feasts: {}, own: [] }

/** French is the text itself; the other languages come from words/, one at a time. */
const LANGS = A.words('Athenaeum.Seasons')
const tr = (s, vars) => {
  const l = A.lang()
  let r = l === 'fr' ? s : LANGS[l]?.[s] ?? s
  if (vars) for (const k of Object.keys(vars)) r = r.split(`{${k}}`).join(String(vars[k]))
  return r
}
const parse = s => { try { const v = JSON.parse(s ?? 'null'); return v && typeof v === 'object' ? v : null } catch { return null } }
const keep = (k, v) => { try { localStorage.setItem(k, v) } catch { /* off */ } }
const kept = k => { try { return localStorage.getItem(k) } catch { return null } }
const art = name => new URL(`${API}/art/${name}.webp?v=${VERSION}`, document.baseURI).href

/** What the administrator chose for everybody: a copy is kept here, so that nothing waits for the server. */
let house = parse(kept('ath.seasons.house')) ?? {}
let mine = parse(A.prefs.get('choice')) ?? {}
/** Mine over those of the house, over those of the plugin. Turning everything off always belongs to each person. */
function mixed(a = house, b = mine) {
  if (a.locked) return { ...START, ...a, own: a.own ?? [], ...(b.on === false && { on: false }), ...(b.fall === 'none' && { fall: 'none' }) }
  return { ...START, ...a, ...b, feasts: { ...a.feasts, ...b.feasts }, own: [...(a.own ?? []), ...(b.own ?? [])], now: b.now === undefined ? a.now : b.now }
}
/** What is on now: { f, look, from, to, pinned } or null. */
let testDay = null
const day = () => testDay ?? today()
function current(choice = mixed(), n = day()) {
  if (!choice.on) return null
  const { list } = arrange(choice)
  if (choice.now && choice.now !== 'calendar') { const f = list.find(x => x.id === choice.now); if (f) return { f, look: lookOf(f), pinned: true, scene: sceneOf(f, n, null) } }
  const w = winner(windows(list, dateOf(n).getUTCFullYear()), n)
  return w && { f: w.f, look: lookOf(w.f), from: w.from, to: w.to, s: w.s, e: w.e, scene: sceneOf(w.f, n, w.s) }
}

// ------------------------------------------------------------------ on the page
const quiet = matchMedia('(prefers-reduced-motion: reduce)')
let shown = null, tone = '', friend = null, line = null, hat = null, beat = 0, low = false, power = true
const make = (tag, cls, parent) => { const e = document.createElement(tag); e.className = cls; e.setAttribute('aria-hidden', 'true'); parent?.append(e); return e }

/** Puts on the page what is on today, and takes away what is not. Cheap to call again. */
function apply() {
  const choice = mixed(), path = A.path(), now = path.startsWith('/read/') ? null : current(choice)
  document.documentElement.toggleAttribute('data-seasons-on', !!now)
  if (!now) { Sky.stop(); Ledges.stop(); for (const e of [friend, line, hat]) e?.remove(); friend = line = hat = null; clearInterval(beat); beat = 0; shown = null; return }
  const t = document.documentElement.dataset.tone ?? 'dark', key = `${now.f.id}|${now.scene}|${t}`
  if (shown !== key) {
    shown = key; tone = t
    const root = document.documentElement.style
    root.setProperty('--fete-pile', pileUrl(now.look))
    root.setProperty('--fete-string', stringUrl(now.look)[0])
    line?.remove(); line = null; friend?.remove(); friend = null; hat?.remove(); hat = null
  }
  document.documentElement.style.setProperty('--fete-size', { s: '5.8rem', m: '7.8rem', l: '11.5rem' }[choice.size] ?? '7.8rem')
  // Someone who looks after the server needs to see its forms, not the snow.
  const work = path.startsWith('/admin')
  if (choice.fall !== 'none' && !work && !quiet.matches && power) Sky.start(now.look, choice.fall); else Sky.stop()
  if (choice.piles && !work) Ledges.start(); else Ledges.stop()

  if (choice.string && !line) {
    line = make('div', 'fete-string', document.body)
    if (now.look.string === 'lights') for (const turn of [0, 1]) make('i', '', line).style.backgroundImage = glowUrl(now.look, turn)
    line.toggleAttribute('data-away', scrollY > 24)
  } else if (!choice.string) { line?.remove(); line = null }
  if (choice.friend && !work && !friend) friend = scene(now)
  else if (!choice.friend || work) { friend?.remove(); friend = null }
  if (friend) friend.dataset.side = choice.side
  if (choice.hat && now.look.hat) dress(now.look.hat); else { hat?.remove(); hat = null }
  if (!beat && !quiet.matches) beat = setInterval(tick, 850)
  if (friend && choice.hello) greet(now)
  Ledges.measure(600)
}
function scene(now) {
  const box = make('div', 'fete-friend'), img = make('img', '', box), marks = MARKS[now.scene] ?? { eyes: [], lamps: [] }
  img.alt = ''; img.width = img.height = 280; img.decoding = 'async'; img.src = art(now.scene)
  const put = (cls, [x, y, size, colour], k = 1) => { const i = make('i', cls, box); i.style.cssText = `left:${x}%;top:${y}%;width:${size * k}%;height:${size * k}%`; return [i, colour] }
  for (const e of marks.eyes) { const [i, c] = put('fete-lid', e); i.style.backgroundColor = c }
  for (const e of marks.lamps) { const [i, c] = put('fete-lamp', e, 2); i.style.background = `radial-gradient(closest-side, #fff9 0, ${c} 26%, ${c}00)` }
  img.onerror = () => box.remove()
  document.body.append(box)
  return box
}
/** A small hat for the owl of the bar. */
function dress(name) {
  const logo = document.querySelector('.bar a img:is([src*="logo/"], [data-logo^="line."], [data-logo^="book."], [data-logo^="shelf."], [data-logo^="facets."])'), r = logo?.getBoundingClientRect()
  if (!r?.width) { hat?.remove(); hat = null; return }
  if (!hat) { hat = make('img', 'fete-hat', document.body); hat.alt = '' }
  if (!hat.src.includes(`hat-${name}.`)) hat.src = art(`hat-${name}`)
  const w = r.width * (name === 'witch' || name === 'leprechaun' ? .82 : name === 'party' ? .42 : .66), tall = name === 'bunny' ? .5 : name === 'party' ? .42 : .3
  hat.style.cssText = `width:${w}px;left:${r.left + r.width * .44 - w / 2}px;top:${r.top - r.width * tall + r.width * .16}px`
}

/** The lights take turns, and the owl blinks now and then: one small change at a time, nothing that runs without end. */
let count = 0, blinkAt = 4
function tick() {
  if (document.hidden) return
  count++
  if (line && scrollY <= 24) [...line.children].forEach((e, i) => e.toggleAttribute('data-lit', (count >> 1) % 2 === i))
  if (!friend || low) return
  const lamps = friend.querySelectorAll('.fete-lamp')
  if (lamps.length) lamps.forEach((e, i) => e.toggleAttribute('data-lit', (i * 7 + count) % 3 !== 0))
  if (count >= blinkAt) { const f = friend; f.dataset.blink = ''; setTimeout(() => delete f.dataset.blink, 150); blinkAt = count + 3 + Math.floor(Math.random() * 6) }
}

/** A word on the first visit of the feast, then once on each of its own days. */
let saying = 0
function greet(now) {
  const own = now.f.own, words = own ? now.f.name : tr(now.f.hello), who = own ? null : A.me()?.name
  const mark = `${now.f.id}@${now.pinned ? 'pinned' : day() >= now.s && day() <= now.e ? day() : now.from}`
  if (kept('ath.seasons.hello') === mark) return
  keep('ath.seasons.hello', mark)
  clearTimeout(saying)
  saying = setTimeout(() => {
    if (!friend?.isConnected) return
    friend.querySelector('.fete-hello')?.remove()
    const b = document.createElement('div'); b.className = 'fete-hello'; b.setAttribute('role', 'status')
    b.textContent = who ? tr('{hello}, {name} !', { hello: words, name: who }) : tr('{hello} !', { hello: words })
    friend.append(b); friend.removeAttribute('aria-hidden')
    setTimeout(() => { b.dataset.bye = ''; setTimeout(() => { b.remove(); friend?.setAttribute('aria-hidden', 'true') }, 600) }, 7000)
  }, 1600)
}

// ------------------------------------------------------------------ it keeps out of the way
let near = 0
window.addEventListener('pointermove', e => {
  if (!friend || e.pointerType !== 'mouse' || e.timeStamp - near < 80) return
  near = e.timeStamp
  const r = friend.getBoundingClientRect(), m = 28
  friend.toggleAttribute('data-away', e.clientX > r.left - m && e.clientX < r.right + m && e.clientY > r.top - m && e.clientY < r.bottom + m)
}, { passive: true })
let still = 0
window.addEventListener('scroll', () => {
  line?.toggleAttribute('data-away', scrollY > 24)
  if (!friend) return
  if (!low) { low = true; friend.dataset.low = '' }
  clearTimeout(still); still = setTimeout(() => { low = false; delete friend?.dataset.low }, 550)
}, { passive: true })
let sized = 0
window.addEventListener('resize', () => { clearTimeout(sized); sized = setTimeout(apply, 250) })

A.on('route', () => setTimeout(apply, 0))
quiet.addEventListener('change', () => { clearInterval(beat); beat = 0; apply() })
new MutationObserver(() => { if (shown && (document.documentElement.dataset.tone ?? 'dark') !== tone) { apply(); Sky.redraw() } }).observe(document.documentElement, { attributes: true, attributeFilter: ['data-tone'] })
window.addEventListener('ath:prefs', () => { mine = parse(A.prefs.get('choice')) ?? {}; apply() })
window.addEventListener('ath:look', () => setTimeout(apply, 300))
// Midnight: another day, perhaps another feast.
let last = today()
setInterval(() => { if (today() !== last) { last = today(); apply() } }, 60_000)
// A laptop that is nearly empty has no snow to spare.
navigator.getBattery?.().then(b => { const see = () => { const ok = b.charging || b.level > .2; if (ok !== power) { power = ok; apply() } }; b.addEventListener('levelchange', see); b.addEventListener('chargingchange', see); see() }).catch(() => {})

/** What the administrator chose, asked once the page is there. */
async function refreshHouse() {
  try {
    const h = await A.api.get(`${API}/house`), s = JSON.stringify(h)
    if (s !== JSON.stringify(house)) { house = h; keep('ath.seasons.house', s); apply(); window.dispatchEvent(new Event('ath:seasons')) }
  } catch { /* the copy will do */ }
}
const whenReady = f => { const el = () => document.querySelector('.bar'); if (el()) f(); else { const o = new MutationObserver(() => { if (el()) { o.disconnect(); f() } }); o.observe(document.body, { childList: true, subtree: true }) } }
whenReady(() => { apply(); setTimeout(() => void refreshHouse(), 900) })

/** For screenshots and tests: Athenaeum.seasons.day('2026-10-31'), .steady() so that a slow machine keeps its snow. */
window.Athenaeum.seasons = {
  day: s => { testDay = s ? dayOf(...s.split('-').map(Number)) : null; apply() },
  steady: () => { Sky.steady = true; try { sessionStorage.removeItem('ath.seasons.rest') } catch { /* off */ } apply() },
  state: () => { const c = current(); return { feast: c?.f.id ?? null, scene: c?.scene ?? null, boxes: Ledges.count(), ...Sky.state() } },
}
