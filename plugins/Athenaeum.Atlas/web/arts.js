// ------------------------------------------------------------------ pictures about a series or a book: the folder "Arts" beside it

const artUrl = (a, width) => new URL(`${API}/arts/${a.id}?v=${a.v}${width ? `&width=${width}` : ''}`, document.baseURI).href
const artsOf = async at => { try { return await A.api.get(`${API}/arts?${at.item ? `item=${at.item}` : at.of ? `of=${at.of.slice(0, 60).join()}` : `series=${at.series}`}`) } catch { return { arts: [], send: false } } }

/** Rows of pictures, each as high as its neighbours, that fill the width: nothing is cut. `most`: only the first rows, and how many more there are. */
function wall(el, arts, { most = 0, high = 210, open } = {}) {
  const lay = () => {
    const W = el.clientWidth; if (!W) return; const aim = W < 560 ? high * .68 : high, gap = 8, rows = []; let row = [], sum = 0
    for (const a of arts) { const r = clamp(a.w / a.h, .45, 3.2); row.push([a, r]); sum += r; if (sum * aim + (row.length - 1) * gap >= W) { rows.push([row, (W - (row.length - 1) * gap) / sum]); row = []; sum = 0; if (most && rows.length >= most) break } }
    if (row.length) rows.push([row, Math.min(aim, (W - (row.length - 1) * gap) / sum)]); const shown = rows.reduce((n, [q]) => n + q.length, 0), more = arts.length - shown; let i = 0
    el.replaceChildren(...rows.map(([q, hh]) => h('div.at-row', { style: { height: `${Math.floor(hh)}px` } }, q.map(([a, r]) => { const n = i++, last = more > 0 && n === shown - 1; return h('button.at-art', { type: 'button', style: { width: `${(r * hh).toFixed(1)}px` }, 'aria-label': [a.name, a.by].filter(Boolean).join(', '), onclick: () => open(n, last) }, h('img', { src: artUrl(a, r * hh * (devicePixelRatio || 1) > 700 ? 960 : 480), alt: '', loading: 'lazy', decoding: 'async' }), last ? h('span.at-more-arts', `+${num(more + 1)}`) : (a.name || a.by) && h('span.at-art-by', h('b', a.name), a.by && h('small', a.by))) }))))
  }
  let w = 0; const o = new ResizeObserver(() => { if (Math.abs(el.clientWidth - w) > 2) { w = el.clientWidth; lay() } }); o.observe(el); return () => o.disconnect()
}

/** One picture on all of the screen, and the others with the arrows, the keys or the finger. */
function lightbox(arts, at) {
  let i = at, x0 = null, k = 1, px = 0, py = 0, playing = 0; const before = document.activeElement, img = h('img', { alt: '', draggable: 'false' }), words = h('div.at-light-words'), count = h('small'), stage = h('div.at-light-stage', img)
  const size = () => { img.style.transform = k === 1 ? '' : `translate(${px}px,${py}px) scale(${k})`; el.dataset.zoomed = k > 1 }
  const show = () => { const a = arts[i]; k = 1; px = py = 0; size(); img.src = artUrl(a, 480); const big = new Image(); big.onload = () => { if (arts[i] === a) img.src = big.src }; big.src = artUrl(a, Math.max(innerWidth, innerHeight) * (devicePixelRatio || 1) > 2000 ? 2560 : 1920); img.alt = a.name; fill(words, h('b', a.name), (a.by || a.shelf || a.book) && h('span', [a.by && tr('par {name}', { name: a.by }), a.shelf, a.book].filter(Boolean).join(', '))); count.textContent = `${i + 1} / ${arts.length}`; if (arts.length > 1) new Image().src = artUrl(arts[(i + 1) % arts.length], 1920) }
  const turn = d => { i = (i + d + arts.length) % arts.length; show() }, stop = () => { clearInterval(playing); playing = 0; run.setAttribute('aria-pressed', 'false') }, close = () => { stop(); el.remove(); document.removeEventListener('keydown', keys, true); document.documentElement.classList.remove('at-still'); before?.focus?.() }
  const keys = e => { const f = { Escape: close, ArrowRight: () => turn(1), ArrowLeft: () => turn(-1), Home: () => { i = 0; show() }, End: () => { i = arts.length - 1; show() } }[e.key]; if (e.key === 'Tab') { const all = [...el.querySelectorAll('button, a')], n = all.indexOf(document.activeElement); e.preventDefault(); all[(n + (e.shiftKey ? -1 : 1) + all.length) % all.length].focus(); return } if (f) { e.preventDefault(); e.stopPropagation(); f() } }
  const run = button('', tr('Les faire défiler'), 'play', () => { if (playing) { stop(); return } run.setAttribute('aria-pressed', 'true'); playing = setInterval(() => turn(1), 5000) })
  const el = h('div.at-light', { role: 'dialog', 'aria-modal': 'true', 'aria-label': tr('Images') }, stage, h('header', words, h('span.at-grow'), count, arts.length > 1 && run, h('a', { href: artUrl(arts[i]), target: '_blank', rel: 'noreferrer', title: tr('L\'image d\'origine'), 'aria-label': tr('L\'image d\'origine'), onclick: e => { e.currentTarget.href = artUrl(arts[i]) } }, ic('external')), button('', tr('Fermer'), 'x', close)), arts.length > 1 && [button('.at-prev', tr('Précédente'), 'chevron-left', () => turn(-1)), button('.at-next', tr('Suivante'), 'chevron-right', () => turn(1))])
  stage.onclick = e => { if (e.target === stage) close() }
  img.ondblclick = e => { const b = img.getBoundingClientRect(); if (k > 1) { k = 1; px = py = 0 } else { k = 2.5; px = (b.left + b.width / 2 - e.clientX) * 1.5; py = (b.top + b.height / 2 - e.clientY) * 1.5 } size() }
  stage.addEventListener('wheel', e => { e.preventDefault(); k = clamp(k * Math.exp(-e.deltaY * .0016), 1, 8); if (k === 1) px = py = 0; size() }, { passive: false })
  stage.onpointerdown = e => { x0 = [e.clientX, e.clientY, px, py]; stage.setPointerCapture(e.pointerId) }; stage.onpointermove = e => { if (!x0 || k === 1) return; px = x0[2] + e.clientX - x0[0]; py = x0[3] + e.clientY - x0[1]; size() }; stage.onpointerup = e => { if (!x0) return; const d = e.clientX - x0[0], moved = Math.hypot(d, e.clientY - x0[1]); x0 = null; if (k === 1 && Math.abs(d) > 60) turn(d < 0 ? 1 : -1); else if (moved < 5 && e.target === stage && document.elementFromPoint(e.clientX, e.clientY) === stage) close() }
  document.addEventListener('keydown', keys, true); document.documentElement.classList.add('at-still'); document.body.append(el); show(); el.querySelector('header button:last-child').focus()
}

/** Sends pictures to the folder of the series, or of the book. */
function sendArts(at, shelves, done) {
  let shelf = '', files = [], w = null; const list = h('p.at-dim'), input = h('input', { type: 'file', accept: 'image/jpeg,image/png,image/webp,image/gif', multiple: true, hidden: true, onchange: () => { files = [...input.files]; say() } }), say = () => { list.textContent = files.length ? many(files.length, '{n} image choisie', '{n} images choisies') : tr('JPEG, PNG, WebP ou GIF, 40 Mo au plus chacune.') }
  const drop = h('button.at-drop-zone', { type: 'button', onclick: () => input.click(), ondragover: e => { e.preventDefault(); drop.dataset.over = true }, ondragleave: () => { delete drop.dataset.over }, ondrop: e => { e.preventDefault(); delete drop.dataset.over; files = [...e.dataTransfer.files].filter(f => f.type.startsWith('image/')); say() } }, ic('images'), h('b', tr('Choisir des images, ou les déposer ici')), list); say()
  w = A.ui.dialog({ title: tr('Ajouter des images'), render: el => el.append(h('p.at-dim', tr('Elles vont dans le dossier « Arts » de la série. « Titre - Artiste.jpg » donne le titre et le nom de l\'artiste.')), drop, input, field(tr('Catégorie'), h('span', textIn('', v => { shelf = v }, { maxlength: 60, placeholder: tr('Personnages, couvertures, lieux…'), list: 'at-shelves' }), h('datalist', { id: 'at-shelves' }, shelves.map(s0 => h('option', { value: s0 })))))),
    foot: el => el.append(h('button.btn.btn-primary', { type: 'button', onclick: async e => { if (!files.length) return; const b = e.currentTarget; b.disabled = true; let n = 0; for (const f of files) { list.textContent = tr('{n} sur {total}…', { n: ++n, total: files.length }); try { const r = await fetch(new URL(`${API}/arts?${new URLSearchParams({ ...(at.item ? { item: at.item } : { series: at.series }), ...(shelf.trim() ? { shelf: shelf.trim() } : {}), name: f.name })}`, document.baseURI), { method: 'POST', headers: { 'Content-Type': 'application/octet-stream' }, body: f }); if (!r.ok) throw new Error((await r.json().catch(() => ({}))).error) } catch (x) { oops(x); b.disabled = false; return } } w.close(); done() } }, ic('upload'), tr('Envoyer'))) })
}

/** The pictures of a page: a few rows, their shelves, and all of them when one asks. */
function gallery(at, { arts, send }, again) {
  const shelves = [...new Set(arts.map(a => a.shelf).filter(Boolean))], el = h('section.at-arts'), box = h('div.at-wall'); let shelf = null, all = false, end = () => {}
  const draw = () => { end(); const list = shelf == null ? arts : arts.filter(a => (a.shelf ?? '') === shelf); end = wall(box, list, { most: all ? 0 : 2, open: (i, last) => { if (last && !all) { all = true; draw() } else lightbox(list, i) } }) }
  const tabs = shelves.length > 0 && h('div.segments', { role: 'group' }, [[null, tr('Toutes')], ...shelves.map(s0 => [s0, s0]), ...(arts.some(a => !a.shelf) ? [['', tr('Autres')]] : [])].map(([k, n]) => h('button', { type: 'button', 'aria-pressed': String(k === shelf), onclick: e => { shelf = k; all = k != null; for (const b of e.currentTarget.parentElement.children) b.setAttribute('aria-pressed', String(b === e.currentTarget)); draw() } }, n)))
  el.append(h('div.at-sect', h('h2.sect-title', tr('Images'), h('small', num(arts.length))), tabs, h('span.at-grow'), send && !at.of && button('.btn.btn-ghost.btn-icon', tr('Ajouter des images'), 'plus', () => sendArts(at, shelves, again))), box); draw(); return { el, end: () => end() }
}
