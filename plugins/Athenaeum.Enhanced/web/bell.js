/*
 * The bell: new volumes and episodes of the series and podcasts that a person follows, and for administrators what the server has to say
 * (accounts under attack, new versions). Each line leads to where it matters.
 */
function theBell({ A, tr, esc, icon, locale }) {
  const API = 'api/plugins/enhanced'
  const svg = d => `<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round">${d}</svg>`
  const BELL = svg('<path d="M10.27 21a2 2 0 0 0 3.46 0"/><path d="M3.26 15.33A1 1 0 0 0 4 17h16a1 1 0 0 0 .74-1.67C19.41 13.96 18 12.5 18 8A6 6 0 0 0 6 8c0 4.5-1.41 5.96-2.74 7.33"/>')
  const RINGS = svg('<path d="M10.27 21a2 2 0 0 0 3.46 0"/><path d="M22 8c0-2.3-.8-4.3-2-6"/><path d="M3.26 15.33A1 1 0 0 0 4 17h16a1 1 0 0 0 .74-1.67C19.41 13.96 18 12.5 18 8A6 6 0 0 0 6 8c0 4.5-1.41 5.96-2.74 7.33"/><path d="M4 2C2.8 3.7 2 5.7 2 8"/>')
  const SHIELD = svg('<path d="M20 13c0 5-3.5 7.5-7.66 8.95a1 1 0 0 1-.67-.01C7.5 20.5 4 18 4 13V6a1 1 0 0 1 1-1c2 0 4.5-1.2 6.24-2.72a1.17 1.17 0 0 1 1.52 0C14.51 3.81 17 5 19 5a1 1 0 0 1 1 1z"/><path d="M12 8v4"/><path d="M12 16h.01"/>')
  const DOWN = svg('<path d="M12 17V3"/><path d="m6 11 6 6 6-6"/><path d="M19 21H5"/>')
  let news = { unread: 0, news: [], follows: [] }, admin = [], wanted = true, off = null, drawn = null, followed = new Set(), adminAt = 0

  // ---------------------------------------------------------------- what there is to say

  async function look(all) {
    const chief = !!A.me()?.isAdmin
    try { news = await A.api.get(`${API}/bell`); followed = new Set(news.follows.map(f => f.id)) } catch { return }
    if (chief && (all || Date.now() - adminAt > 170000)) { adminAt = Date.now(); admin = await forAdmin() }
    button(); draw(); A.refresh()
  }
  /** Each on its own: an older server does not know them all. */
  async function forAdmin() {
    const ask = u => A.api.get(u).catch(() => null), out = []
    const [sec, server, plugins] = await Promise.all([ask('api/admin/security?limit=60'), ask('api/admin/system/update'), ask('api/admin/plugins/updates')])
    for (const e of sec?.events?.filter(e => e.alert && !e.seen) ?? []) {
      const text = e.kind === 'locked' ? tr('{name} : compte bloqué après 5 erreurs', { name: e.name }) : e.kind === 'unknown' ? tr('{n} essais avec un nom inconnu', { n: e.count }) : tr('{name} : {n} mauvais mots de passe', { name: e.name, n: e.count })
      out.push({ warn: true, icon: SHIELD, text, note: [ago(e.at), e.device, e.from].filter(Boolean).join(', '), to: '/admin/users' })
    }
    if (server?.newer) out.push({ icon: DOWN, text: tr('Athenaeum Server {v} est sorti', { v: server.latest }), to: '/admin' })
    for (const u of plugins?.updates ?? []) if (!u.need) out.push({ icon: DOWN, text: tr('{name} {v} est prêt à installer', { name: u.name, v: u.version }), to: '/admin/plugins' })
    return out
  }
  const ago = at => {
    const s = (Date.parse(at) - Date.now()) / 1000, f = new Intl.RelativeTimeFormat(locale(), { numeric: 'auto' })
    if (s > -60) return tr('à l\'instant')
    for (const [unit, n] of [['day', 86400], ['hour', 3600], ['minute', 60]]) if (-s >= n) return f.format(Math.round(s / n), unit)
  }
  const what = n => {
    const chapter = /comic|manga/.test(n.kind) && n.items.some(i => /\b(chap|ch\.|c\d)|話/i.test(i.title))
    const [one, more] = chapter ? ['Nouveau chapitre', '{n} nouveaux chapitres'] : n.kind === 'podcast' ? ['Nouvel épisode', '{n} nouveaux épisodes'] : n.kind === 'audiobook' ? ['Nouveau livre audio', '{n} nouveaux livres audio'] : n.kind === 'book' ? ['Nouveau livre', '{n} nouveaux livres'] : ['Nouveau tome', '{n} nouveaux tomes']
    return n.count === 1 ? tr(one) : tr(more, { n: n.count })
  }

  // ---------------------------------------------------------------- the button

  const count = () => news.unread + admin.length
  const label = () => { const n = count(); return n === 0 ? tr('Alertes') : n === 1 ? tr('1 alerte') : tr('{n} alertes', { n }) }
  function button() {
    const key = wanted ? `${count()}|${A.lang()}` : ''
    if (key === drawn) return
    drawn = key
    if (!wanted) { off?.(); off = null; pop.close(); return }
    off = A.header.register('bell', { label: label(), icon: count() ? RINGS : BELL, badge: count(), run: () => pop.toggle() })
  }

  // ---------------------------------------------------------------- the window

  let manage = false, reading = null
  /** What the person is in the middle of and does not follow: most likely what they would follow. */
  async function suggest() {
    if (reading || news.follows.length > 5) return
    try {
      const home = await A.api.get('api/home'), seen = new Set()
      reading = (home.continueItems ?? []).map(x => ({ id: x.item?.seriesId ?? x.seriesId, name: x.seriesName ?? x.item?.seriesName, cover: x.seriesCover ?? x.item?.cover ?? x.cover })).filter(x => x.id && x.name && !seen.has(x.id) && seen.add(x.id))
      draw()
    } catch { reading = [] }
  }
  const pop = headerPop({
    label, title: () => tr('Alertes'), closeText: () => tr('Fermer'), closeIcon: icon('x'),
    html: () => `<header class="ah-top"><h2>${esc(tr('Alertes'))}</h2></header><div class="ah-list ab-list"></div><footer class="ah-foot ab-foot"></footer>`,
    onOpen: el => { draw(el); void look(true).then(suggest) },
    // The marks stay while the window is open: that is when they are read.
    onClose: () => { manage = false; if (!news.unread) return; news.unread = 0; news.news.forEach(n => { n.isNew = false }); void A.api.post(`${API}/bell/seen`).catch(() => {}); setTimeout(button) },
    onClick: async (e, close) => {
      if (headerLink(A, e, close)) return
      const b = e.target.closest('button'); if (!b) return
      if (b.dataset.on) { await follow({ id: Number(b.dataset.on) }, true); return }
      if (b.dataset.off) { await follow({ id: Number(b.dataset.off) }, false); return }
      if ('manage' in b.dataset) { manage = !manage; draw() }
      if ('seen' in b.dataset) { b.disabled = true; try { await A.api.post('api/admin/security/seen') } catch { /* older server */ } admin = admin.filter(a => !a.warn); button(); draw() }
    },
  })
  const cover = (c, kind) => (c ? `<img class="ah-cover${/podcast|audiobook/.test(kind) ? ' square' : ''}" src="img/${esc(c)}/200" alt="" loading="lazy">` : `<span class="ah-cover ah-none">${icon('book-open')}</span>`)
  function draw(el = pop.el) {
    if (!el) return
    const lines = admin.map(a => `<a class="ab-admin${a.warn ? ' warn' : ''}" href="${esc(a.to.slice(1))}" data-nav="${esc(a.to)}"><span class="ab-sign">${a.icon}</span><span class="ah-text"><b>${esc(a.text)}</b>${a.note ? `<span class="ah-dim">${esc(a.note)}</span>` : ''}</span></a>`).join('')
    const fresh = news.news.map(n => {
      const to = n.count === 1 ? `item/${Number(n.items[0].id)}` : `series/${Number(n.series.id)}`
      const titles = n.items.map(i => i.title).filter(t => t !== n.series.name).join(', ')
      return `<a class="ah-now ab-new${n.isNew ? ' fresh' : ''}" href="${to}" data-nav="/${to}">${cover(n.series.cover, n.kind)}<div class="ah-text"><p class="ah-verb">${esc(what(n))}</p><p class="ah-title">${esc(n.series.name)}</p>${titles ? `<p class="ah-dim ab-two">${esc(titles)}${n.count > n.items.length ? '…' : ''}</p>` : ''}<p class="ah-dim">${esc(ago(n.at))}</p></div></a>`
    }).join('')
    const html = `${lines ? `<div class="ab-head"><h3>${esc(tr('Pour l\'administrateur'))}</h3>${admin.some(a => a.warn) ? `<button data-seen>${esc(tr('Marquer comme vu'))}</button>` : ''}</div>${lines}` : ''}
      ${fresh ? `${lines ? `<div class="ab-head"><h3>${esc(tr('Nouveautés'))}</h3></div>` : ''}${fresh}` : `<div class="ab-empty">${BELL}<p><b>${esc(tr('Rien de nouveau pour l\'instant.'))}</b></p>${news.follows.length ? '' : `<p class="ah-dim">${esc(tr('Suivez une série ou un podcast avec la cloche de sa page : ses nouveautés arriveront ici.'))}</p>`}</div>`}`
    const more = (reading ?? []).filter(x => !followed.has(x.id)).slice(0, news.news.length ? 2 : 3)
    const offer = more.length ? `<div class="ab-head"><h3>${esc(tr('Vous lisez en ce moment'))}</h3></div>${more.map(x => `<div class="ab-offer">${x.cover ? `<img src="img/${esc(x.cover)}/200" alt="" loading="lazy">` : ''}<a class="ah-one" href="series/${Number(x.id)}" data-nav="/series/${Number(x.id)}">${esc(x.name)}</a><button data-on="${Number(x.id)}">${BELL}${esc(tr('Suivre'))}</button></div>`).join('')}` : ''
    const list = el.querySelector('.ab-list'); if (list.dataset.was !== html + offer) { list.innerHTML = html + offer; list.dataset.was = html + offer }
    const foot = el.querySelector('.ab-foot'); foot.hidden = !news.follows.length
    foot.innerHTML = `<button class="ab-manage" data-manage aria-expanded="${manage}">${esc(tr('Séries suivies ({n})', { n: news.follows.length }))}<i></i></button>${manage ? `<ul>${news.follows.map(f => `<li><a class="ah-one" href="series/${Number(f.id)}" data-nav="/series/${Number(f.id)}">${esc(f.name)}</a><button data-off="${Number(f.id)}">${esc(tr('Ne plus suivre'))}</button></li>`).join('')}</ul>` : ''}`
  }

  // ---------------------------------------------------------------- following

  async function follow(d, on) {
    on ? followed.add(d.id) : followed.delete(d.id); A.refresh()
    try { await A.api.put(`${API}/follow/${d.id}`, { on }); A.toast(tr(on ? 'Vous serez prévenu ici des nouveautés.' : 'Vous ne suivez plus cette série.'), 'ok') } catch (e) { on ? followed.delete(d.id) : followed.add(d.id); A.toast(tr(e?.message || 'Erreur'), 'error') }
    await look()
  }
  /** The button on the page of a series or a show. */
  const action = d => { const on = followed.has(d.id); return { label: tr(on ? 'Suivie' : 'Suivre'), title: tr(on ? 'Ne plus suivre' : 'Prévenez-moi des nouveautés'), icon: on ? RINGS : BELL, active: on, run: () => void follow(d, !on) } }

  A.on('route', () => pop.close())
  setInterval(() => { if (!document.hidden) void look() }, 120000)
  document.addEventListener('visibilitychange', () => { if (!document.hidden) void look() })
  setTimeout(look, 900)
  /** In the "⋮" menu of a volume or an episode: its series. */
  A.details.registerMenu('follow', d => {
    const id = d.type === 'item' ? d.series?.id ?? d.seriesId ?? d.card?.seriesId : null
    if (!id) return null
    const on = followed.has(id)
    return [{ label: tr(on ? 'Ne plus suivre la série' : 'Suivre la série'), icon: on ? RINGS : BELL, run: () => void follow({ id }, !on) }]
  })
  return { show: on => { wanted = on; button() }, action }
}
