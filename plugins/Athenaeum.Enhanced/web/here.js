/*
 * Who is here: a button in the header with the number of people who are connected, and a window with what each one reads or listens to.
 * What a person may not open (18+, a closed library) never reaches this script: the server only says "personal". A pane of stained glass stands
 * where the cover would be.
 */
function whoIsHere({ A, tr, esc, icon, locale }) {
  const API = 'api/plugins/enhanced/here'
  const USERS = '<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><path d="M16 21v-2a4 4 0 0 0-4-4H6a4 4 0 0 0-4 4v2"/><circle cx="9" cy="7" r="4"/><path d="M22 21v-2a4 4 0 0 0-3-3.87"/><path d="M16 3.13a4 4 0 0 1 0 7.75"/></svg>'
  const client = (() => {
    const make = () => [...crypto.getRandomValues(new Uint8Array(9))].map(b => b.toString(36).padStart(2, '0')).join('')
    try { let c = sessionStorage.getItem('ath.here'); if (!c) sessionStorage.setItem('ath.here', c = make()); return c } catch { return make() }
  })()
  // The button is there at once, where it was last time, and not a second later at the end of the row.
  const KNOWN = 'ath.here.on'
  const known = () => { try { return localStorage.getItem(KNOWN) !== '0' } catch { return true } }
  let data = { on: known(), count: 1, show: 'all', people: [] }, wanted = true, off = null, sent = 0, last = '', wait = 0, asleep = 0

  // ---------------------------------------------------------------- what this page says of itself

  function current() {
    const p = A.player.state(), r = A.reader.state()
    const sound = p?.itemId ? { item: p.itemId, percent: p.duration > 0 ? p.position / p.duration : 0, left: p.duration > 0 ? (p.duration - p.position) / (p.rate || 1) : 0 } : null
    // Reading and listening together: the voice is what goes on by itself.
    if (sound && p.playing) return { ...sound, doing: 'listen' }
    if (r?.itemId) return { item: r.itemId, doing: 'read', percent: r.percent, page: (r.page ?? 0) + 1 }
    return sound ? { ...sound, doing: 'paused' } : {}
  }
  async function tell(leaving) {
    clearTimeout(wait); wait = 0
    const c = current(); sent = Date.now(); last = `${c.item}|${c.doing}`
    try {
      const res = await fetch(new URL(API, document.baseURI), { method: 'POST', credentials: 'same-origin', keepalive: !!leaving, headers: { 'Content-Type': 'application/json' }, body: JSON.stringify({ client, ...c, leaving: !!leaving }) })
      if (!leaving && res.ok) got(await res.json())
    } catch { /* the server is away: the interface says so already */ }
  }
  /** Something changed: at once when it is another book, and not more than every few seconds for pages that are turned. */
  function changed() {
    const c = current(), other = last !== `${c.item}|${c.doing}`
    const due = other ? 700 : 12000 - (Date.now() - sent)
    if (wait && !other) return
    clearTimeout(wait); wait = setTimeout(tell, Math.max(300, due))
  }
  // A tab that is behind the others and silent is still somebody for ten minutes, not for the night.
  const awake = () => !document.hidden || A.player.state()?.playing || Date.now() - asleep < 600000
  document.addEventListener('visibilitychange', () => { if (document.hidden) asleep = Date.now(); else void tell() })
  window.addEventListener('pagehide', () => void tell(true))
  window.addEventListener('pageshow', e => { if (e.persisted) void tell() })
  A.on('reader', changed); A.on('player', changed)
  setInterval(() => { if (awake() && Date.now() - sent > 38000) void tell() }, 10000)
  setInterval(() => { if (pop.el && !document.hidden) void look() }, 7000)
  const look = async () => { try { got(await A.api.get(API)) } catch { /* next time */ } }

  // ---------------------------------------------------------------- the button

  const label = n => (n === 1 ? tr('1 personne connectée') : tr('{n} personnes connectées', { n }))
  let drawn = ''
  function button() {
    const on = wanted && data?.on, key = on ? `${data.count}|${A.lang()}` : ''
    if (key === drawn) return
    drawn = key
    if (!on) { off?.(); off = null; pop.close(); return }
    off = A.header.register('here', { label: label(data.count), icon: USERS, badge: data.count, run: () => pop.toggle() })
  }
  function got(x) { if (!x || !Array.isArray(x.people)) return; data = x; try { localStorage.setItem(KNOWN, x.on ? '1' : '0') } catch { /* private window */ } button(); draw() }

  // ---------------------------------------------------------------- the window

  const span = s => {
    const m = Math.max(1, Math.round(s / 60)), h = Math.floor(m / 60)
    return h ? `${h} h${m % 60 ? ` ${String(m % 60).padStart(2, '0')}` : ''}` : `${m} min`
  }
  const since = at => span((Date.now() - Date.parse(at)) / 1000)
  /** Panes of coloured glass, held by lead. Which ones depends on the person, so that two of them are not alike. */
  function pane(seed) {
    let s = seed * 9301 + 49297
    const next = () => (s = (s * 9301 + 49297) % 233280) / 233280
    const x = 14 + next() * 16, y = 18 + next() * 28, hue = next() * 360
    const shapes = [[0, 0, 44, 0, x, y], [44, 0, 44, 30, x, y], [44, 30, 44, 64, x, y], [44, 64, 12, 64, x, y], [12, 64, 0, 64, 0, 34, x, y], [0, 34, 0, 0, x, y]]
    return `<svg class="ah-pane" viewBox="0 0 44 64" preserveAspectRatio="none" aria-hidden="true">${shapes.map((p, i) => `<polygon points="${p.map(n => n.toFixed(1)).join(' ')}" style="--h:${Math.round(hue + i * 47) % 360}"/>`).join('')}<circle cx="${x.toFixed(1)}" cy="${y.toFixed(1)}" r="6.5" style="--h:${Math.round(hue + 200) % 360}"/></svg>`
  }
  const sign = n => (n.doing === 'read' ? '<i class="ah-book" aria-hidden="true"><b></b></i>' : `<i class="ah-bars${n.doing === 'paused' ? ' still' : ''}" aria-hidden="true"><b></b><b></b><b></b></i>`)
  const verb = n => (n.doing === 'paused' ? tr('en pause') : n.sound ? tr('écoute') : tr('lit'))
  const secret = n => (n.podcast ? tr('Podcast personnel') : n.sound ? tr('Écoute personnelle') : tr('Lecture personnelle'))

  function doing(n, p, i) {
    if (n.personal) return `<div class="ah-now ah-secret">${pane(p.id * 7 + i)}<div class="ah-text"><p class="ah-verb">${sign(n)}${esc(verb(n))}</p><p class="ah-title">${esc(secret(n))}</p><p class="ah-dim">${esc(tr('Le titre reste privé.'))}</p></div></div>`
    const it = n.item, where = n.sound ? (n.left > 60 ? tr('reste {t}', { t: span(n.left) }) : '') : n.pages > 0 && n.page > 0 ? tr('page {n} sur {t}', { n: n.page.toLocaleString(locale()), t: n.pages.toLocaleString(locale()) }) : ''
    const from = [it.series && it.series !== it.title ? it.series : null, it.authors].filter(Boolean).join(' – ')
    return `<a class="ah-now" href="item/${Number(it.id)}" data-nav="/item/${Number(it.id)}">
      ${it.cover ? `<img class="ah-cover${n.sound ? ' square' : ''}" src="img/${esc(it.cover)}/200" alt="" loading="lazy">` : `<span class="ah-cover ah-none">${icon(n.sound ? 'headphones' : 'book-open')}</span>`}
      <div class="ah-text"><p class="ah-verb">${sign(n)}${esc(verb(n))}${it.adult ? '<span class="ah-adult">18+</span>' : ''}</p>
        <p class="ah-title">${esc(it.title)}</p>${from ? `<p class="ah-dim ah-one">${esc(from)}</p>` : ''}
        <div class="ah-meter"><span style="width:${Math.round(Math.min(1, Math.max(0, n.percent)) * 100)}%"></span></div>
        <p class="ah-dim ah-line"><span>${Math.round(n.percent * 100)} %</span>${where ? `<span>${esc(where)}</span>` : ''}</p></div></a>`
  }
  function person(p) {
    const live = p.now.some(n => n.doing !== 'paused')
    const where = [...p.devices, tr('depuis {t}', { t: since(p.since) })].join(', ')
    return `<li class="ah-one-person${live ? ' live' : ''}"><div class="ah-who"><span class="ah-face"><img src="api/users/${Number(p.id)}/avatar" alt=""></span>
      <div class="ah-text"><p class="ah-name">${esc(p.name)}${p.me ? ` <span class="ah-you">${esc(tr('vous'))}</span>` : ''}</p><p class="ah-dim">${esc(p.now.length ? where : `${tr('Parcourt la bibliothèque')}, ${where}`)}</p></div></div>
      ${p.now.map((n, i) => doing(n, p, i)).join('')}</li>`
  }
  const CHOICES = [['all', 'Ce que je lis', 'Votre nom, et ce que vous lisez ou écoutez.'], ['here', 'Que je suis là', 'Votre nom, pas ce que vous lisez.'], ['none', 'Rien', 'Vous n\'apparaissez pas dans leur liste.']]

  function draw(open = pop.el) {
    if (!open) return
    const box = open.querySelector('.ah-list'), top = box.scrollTop
    const all = data.people.flatMap(p => p.now), read = all.filter(n => n.doing === 'read').length, heard = all.filter(n => n.doing === 'listen').length
    open.querySelector('.ah-count').textContent = label(data.count)
    open.querySelector('.ah-sum').textContent = [read && tr('{n} en lecture', { n: read }), heard && tr('{n} à l\'écoute', { n: heard })].filter(Boolean).join(', ')
    const html = data.people.map(person).join('') + (data.count < 2 ? `<li class="ah-alone">${esc(tr('Il n\'y a que vous pour l\'instant.'))}</li>` : '')
    // Drawn again only when something is new: the bars would start over.
    if (box.dataset.was !== html) { box.innerHTML = html; box.dataset.was = html; box.scrollTop = top }
    open.querySelectorAll('[data-show]').forEach(b => { const on = b.dataset.show === data.show; b.classList.toggle('on', on); b.setAttribute('aria-checked', on) })
    open.querySelector('.ah-help').textContent = tr(CHOICES.find(c => c[0] === data.show)?.[2] ?? '')
  }

  const pop = headerPop({
    label: () => label(data.count), title: () => tr('En ce moment'), closeText: () => tr('Fermer'), closeIcon: icon('x'),
    html: () => `<header class="ah-top"><h2>${esc(tr('En ce moment'))}</h2><p><span class="ah-count"></span><span class="ah-sum"></span></p></header>
      <ul class="ah-list"></ul>
      <footer class="ah-foot"><p class="ah-ask" id="ah-ask">${esc(tr('Ce que les autres voient de vous'))}</p><div class="ah-choice" role="radiogroup" aria-labelledby="ah-ask">${CHOICES.map(([k, t]) => `<button role="radio" data-show="${k}">${esc(tr(t))}</button>`).join('')}</div><p class="ah-dim ah-help"></p></footer>`,
    onOpen: el => { draw(el); void look() },
    onClick: async (e, close) => {
      const mode = e.target.closest('[data-show]')
      if (headerLink(A, e, close) || !mode || mode.dataset.show === data.show) return
      const was = data.show; data.show = mode.dataset.show; draw()
      try { await A.api.put(`${API}/show`, { show: data.show }) } catch { data.show = was; draw() }
    },
  })
  A.on('route', () => { pop.close(); changed() })

  setTimeout(tell, 400)
  return { show: on => { wanted = on; button() } }
}
