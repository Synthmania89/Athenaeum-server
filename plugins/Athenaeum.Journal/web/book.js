// ------------------------------------------------------------------ on the page of a book: how it goes, and the notebook

/** The page of a book tells its readings already; here is the way through it, and what was written along the way. */
function bookSection(el, d) {
  // A book that stands alone in its folder has one page, and is told as its series: the address says which book is open.
  const at = /^\/item\/(\d+)/.exec(A.path()); if (!at) return
  const id = +at[1], own = d.type === 'item' ? d.card : d.items?.find(i => i.id === id) ?? d.card, title = own?.title || d.seriesName || d.name || '', reached = own?.progress?.percent ?? null
  return alive(el, async () => {
    let x; try { x = await A.api.get(`${API}/book/${id}?${Z}`) } catch { return }
    if (!el.isConnected) return
    const parts = []
    if (x.days.length > 1) parts.push(h('div.surface', h('div.jo-way-head', h('b', time(x.seconds)), h('span', [many(x.sittings, 'en {n} séance', 'en {n} séances'), x.pace?.pages ? tr('{n} pages à l\'heure', { n: num(x.pace.pages) }) : x.pace ? tr('{n} % à l\'heure', { n: num(x.pace.percent, 1) }) : null, x.left ? tr('encore {t}', { t: time(x.left) }) : null].filter(Boolean).join(', '))),
      into('div', e => C.lines(e, { labels: x.days.map(v => day(v.day, { day: 'numeric', month: 'short' })), full: x.days.map(v => `${day(v.day)}, ${time(v.seconds)}`), height: 150, format: v => `${num(v)} %`, series: [{ name: tr('Avancement'), values: x.days.map(v => Math.round(v.to * 100)) }] }))))
    const write = (n) => { const area = h('textarea.input', { rows: 3, placeholder: tr('Une idée, une question, un détail à retenir…'), 'aria-label': tr('Note'), maxlength: 20000 }); area.value = n?.text ?? ''
      const save = h('button.btn.btn-primary', { type: 'button', onclick: async () => { if (!area.value.trim()) return; save.disabled = true; try { if (n) await A.api.put(`${API}/notes/${n.id}`, { itemId: id, text: area.value }); else await A.api.post(`${API}/notes`, { itemId: id, text: area.value, book: title, percent: reached }); askedAt = 0; writing = null; redraw() } catch (e) { save.disabled = false; oops(e) } } }, tr('Garder'))
      return h('div.jo-write', area, h('div', h('button.btn.btn-ghost', { type: 'button', onclick: () => { writing = null; redraw() } }, tr('Annuler')), save)) }
    const notes = h('div.jo-notes', x.notes.map(n => (writing === n.id ? write(n) : h('article', h('small', [new Date(n.at).toLocaleDateString(A.locale(), { day: 'numeric', month: 'long', year: 'numeric' }), n.percent ? tr('à {n} %', { n: Math.round(n.percent * 100) }) : null].filter(Boolean).join(', ')), h('p', n.text), h('div', h('button', { type: 'button', title: tr('Modifier'), 'aria-label': tr('Modifier'), onclick: () => { writing = n.id; redraw() } }, ic('pencil')), h('button', { type: 'button', title: tr('Effacer'), 'aria-label': tr('Effacer'), onclick: async () => { if (!await A.ui.confirm({ title: tr('Effacer cette note ?'), yes: tr('Effacer'), danger: true })) return; try { await A.api.del(`${API}/notes/${n.id}`); redraw() } catch (e) { oops(e) } } }, ic('trash')))))),
      writing === 'new' ? write() : h('button.jo-add', { type: 'button', onclick: () => { writing = 'new'; redraw(); setTimeout(() => el.querySelector('.jo-write textarea')?.focus(), 60) } }, ic('plus'), x.notes.length ? tr('Une autre note') : tr('Écrire dans le carnet de ce livre')))
    el.replaceChildren(h('section.jo-book', h('h2.sect-title', tr('Mon carnet'), h('small', tr('pour vous seul'))), h('div.jo-two', { 'data-two': parts.length > 0 }, parts, notes)))
  })
  function redraw() { watchers.forEach(f => f()) }
}
let writing = null
