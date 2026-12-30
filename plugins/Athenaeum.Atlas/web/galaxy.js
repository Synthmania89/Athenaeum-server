// ------------------------------------------------------------------ the galaxy: the whole library as a sky. A star for each book, a constellation for each series; those that were read shine

const HUES = [212, 24, 158, 45, 330, 265, 190, 95]
async function galaxyData() {
  const libs = (await A.api.get('api/libraries')).filter(l => !l.hidden).map(l => l.library), lists = await Promise.all(libs.map(l => A.api.get(`api/libraries/${l.id}/series?limit=0&sort=name`).then(r => r.items, () => [])))
  return libs.map((l, i) => ({ id: l.id, name: l.name, kind: l.kind, hue: HUES[i % HUES.length], series: lists[i] })).filter(l => l.series.length)
}
/** Every galaxy is a spiral where the books of one author stand together; the galaxies stand around each other without touching. */
function arrange(libs) {
  const out = []; let ring = 0, angle = 0
  const sized = libs.map(l => { const list = [...l.series].sort((a, b) => (a.authors ?? '~').localeCompare(b.authors ?? '~') || a.name.localeCompare(b.name)); let area = 0; const at = list.map((c, i) => { const n = Math.min(60, c.itemCount), size = n > 1 ? 9 + Math.sqrt(n) * 7 : 7; area += (size * 2.15) ** 2; return { c, size, d: Math.sqrt(area / Math.PI) * 1.06, a: i * 2.39996 } }); return { l, at, r: Math.sqrt(area / Math.PI) * 1.06 + 50 } }).sort((a, b) => b.r - a.r)
  sized.forEach((g, i) => {
    let x = 0, y = 0; if (i) { const need = g.r * 1.08; for (let turn = 0; turn < 900; turn++) { angle += .21; ring += need * .035; x = Math.cos(angle) * ring; y = Math.sin(angle) * ring * .82; if (out.every(o => Math.hypot(o.x - x, o.y - y) > o.r + need)) break } angle += 2; ring *= .5 }
    out.push({ x, y, r: g.r, lib: g.l, name: g.l.name, hue: g.l.hue, sky: g.at.map(v => ({ c: v.c, size: v.size, x: x + Math.cos(v.a) * v.d, y: y + Math.sin(v.a) * v.d })) })
  })
  return out
}
/** The stars of a constellation, always the same for the same series, from the first book to the last. */
function starsOf(q) {
  if (q.stars) return q.stars
  const n = Math.min(60, q.c.itemCount), r = dice(`k${q.c.id}`); if (n <= 1) return q.stars = [[q.x, q.y]]
  const turn = r() * 6.28, bend = .6 + r() * 1.6, side = r() > .5 ? 1 : -1
  return q.stars = Array.from({ length: n }, (_, i) => { const t = n === 1 ? .5 : i / (n - 1), a = turn + side * (t - .5) * Math.PI * bend, w = q.size * (.35 + .6 * Math.abs(Math.sin(t * Math.PI * (1 + bend)))) + r() * q.size * .22; return [q.x + Math.cos(a) * w * (t < .5 ? 1 : -1) + (t - .5) * q.size * .5, q.y + Math.sin(a) * w + (r() - .5) * q.size * .3] })
}

function galaxyView(box, libs) {
  const canvas = h('canvas.at-sky'), c = canvas.getContext('2d'), all = arrange(libs), flat = all.flatMap(g => g.sky.map(q => Object.assign(q, { g }))); box.append(canvas); box.classList.add('at-night')
  let k = 1, x = 0, y = 0, W = 0, H = 0, raf = 0, chosen = null, over = null, min = .1
  const bounds = () => { const a = { l: Infinity, r: -Infinity, t: Infinity, b: -Infinity }; for (const g of all) { a.l = Math.min(a.l, g.x - g.r); a.r = Math.max(a.r, g.x + g.r); a.t = Math.min(a.t, g.y - g.r); a.b = Math.max(a.b, g.y + g.r) } return a }, B = bounds()
  const fit = () => { min = Math.min(W / (B.r - B.l), H / (B.b - B.t)) * .94; k = min; x = W / 2 - (B.l + B.r) / 2 * k; y = H / 2 - (B.t + B.b) / 2 * k; go() }, X = v => v * k + x, Y = v => v * k + y
  const dust = (() => { const r = dice('dust'); return Array.from({ length: 420 }, () => [r(), r(), r()]) })()
  function paint(t = 0) {
    raf = 0; if (!box.isConnected || !W) return
    const q = devicePixelRatio || 1; if (canvas.width !== Math.round(W * q)) { canvas.width = W * q; canvas.height = H * q } c.setTransform(q, 0, 0, q, 0, 0); c.fillStyle = '#05070f'; c.fillRect(0, 0, W, H)
    c.fillStyle = '#cdd8ff'; for (const [a, b, m] of dust) { c.globalAlpha = .08 + m * .22; c.fillRect((a * W * 1.4 + x * .04 * m) % (W * 1.02), (b * H * 1.4 + y * .04 * m) % (H * 1.02), 1, 1) } c.globalAlpha = 1
    for (const g of all) { const gx = X(g.x), gy = Y(g.y), R = g.r * k * 1.05; if (gx + R < 0 || gx - R > W || gy + R < 0 || gy - R > H) continue; const n = c.createRadialGradient(gx, gy, 0, gx, gy, R); n.addColorStop(0, `hsl(${g.hue} 65% 55% / .34)`); n.addColorStop(.6, `hsl(${g.hue} 60% 42% / .13)`); n.addColorStop(1, 'transparent'); c.fillStyle = n; c.beginPath(); c.arc(gx, gy, R, 0, 7); c.fill() }
    const near = k > min * 2.4 || flat.length < 260, names = []
    for (const s0 of flat) {
      const sx = X(s0.x), sy = Y(s0.y), m = s0.size * k + 20; if (sx < -m || sx > W + m || sy < -m || sy > H + m) continue
      const p = s0.c.readPercent ?? 0, on = s0 === chosen || s0 === over, hue = s0.g.hue
      if (!near) { const r = clamp(s0.size * k * .3, .7, 3.4); c.globalAlpha = p > 0 ? .55 + p * .45 : .38; c.fillStyle = p > 0 ? `hsl(45 100% ${72 + p * 18}%)` : `hsl(${hue} 50% 70%)`; if (p > .5) { c.shadowColor = '#ffdf8a'; c.shadowBlur = 7 } c.beginPath(); c.arc(sx, sy, r, 0, 7); c.fill(); c.shadowBlur = 0; c.globalAlpha = 1; if (on) names.push([sx, sy, r, s0, 9]); continue }
      const st = starsOf(s0), read = s0.read, lit = i => (read ? read[i] ?? 0 : (i + .5) / st.length < p ? 1 : 0)
      if (st.length > 1) { c.strokeStyle = p >= .995 ? 'rgba(255,220,140,.5)' : `hsl(${hue} 60% 75% / ${on ? .75 : .4})`; c.lineWidth = on ? 1.5 : 1; c.beginPath(); st.forEach(([a, b], i) => (i ? c.lineTo(X(a), Y(b)) : c.moveTo(X(a), Y(b)))); c.stroke() }
      const r = clamp(k * 1.7, 1.7, 7)
      st.forEach(([a, b], i) => { const v = lit(i), px = X(a), py = Y(b); if (v > 0) { const R = r * (v < 1 ? 3 : 4.6), gl = c.createRadialGradient(px, py, 0, px, py, R); gl.addColorStop(0, v < 1 ? '#9fd0ff' : '#fff3cf'); gl.addColorStop(.3, v < 1 ? 'rgba(120,180,255,.4)' : 'rgba(255,214,120,.5)'); gl.addColorStop(1, 'transparent'); c.fillStyle = gl; c.beginPath(); c.arc(px, py, R, 0, 7); c.fill() } c.globalAlpha = v > 0 ? 1 : .8; c.fillStyle = v > 0 ? '#fffdf4' : `hsl(${hue} 55% 78%)`; c.beginPath(); c.arc(px, py, v > 0 ? r * .9 : r * .68, 0, 7); c.fill(); c.globalAlpha = 1 })
      if (on || k > min * 5 || st.length > 6 && k > min * 3) names.push([sx, sy, s0.size * k, s0, on ? 9 : st.length])
    }
    const taken = []; c.textAlign = 'center'
    for (const [sx, sy, r, s0, w] of names.sort((a, b) => b[4] - a[4])) { const on = s0 === chosen || s0 === over; c.font = `${on ? 650 : 500} ${on ? 13 : 11.5}px system-ui, sans-serif`; const text = s0.c.name.length > 34 ? `${s0.c.name.slice(0, 32)}…` : s0.c.name, tw = c.measureText(text).width, b = [sx - tw / 2, sy + Math.min(r, 60) + 4, tw, 15]; if (!on && taken.some(o => b[0] < o[0] + o[2] + 6 && o[0] < b[0] + b[2] + 6 && b[1] < o[1] + o[3] && o[1] < b[1] + b[3])) continue; taken.push(b); c.fillStyle = on ? '#fff' : 'rgba(225,232,255,.66)'; c.fillText(text, sx, b[1] + 11) }
    if (k < min * 3.4) for (const g of all) { c.font = `650 ${clamp(g.r * k * .13, 12, 26)}px "Literata Variable", Georgia, serif`; c.fillStyle = `hsl(${g.hue} 70% 86% / .92)`; c.fillText(g.name, X(g.x), Y(g.y - g.r) + 10) } c.textAlign = 'start'
  }
  const go = () => { raf ||= requestAnimationFrame(paint) }, hit = e => { const r = box.getBoundingClientRect(), px = (e.clientX - r.left - x) / k, py = (e.clientY - r.top - y) / k; let best = null; for (const s0 of flat) { const d = Math.hypot(s0.x - px, s0.y - py), m = Math.max(s0.size * 1.05, 13 / k); if (d < m && (!best || d < best.d)) best = { d, s0 } } return best?.s0 ?? null }
  const zoom = (f, cx = W / 2, cy = H / 2) => { const n = clamp(k * f, min * .8, min * 60); x = cx - (cx - x) * n / k; y = cy - (cy - y) * n / k; k = n; go() }
  const show = async s0 => {
    chosen = s0; go(); if (!s0) { box.querySelector('.at-note')?.remove(); return }
    const card = s0.c, own = () => { const p = card.readPercent ?? 0, book = card.itemId; return note(box, { name: card.name, icon: 'star', under: [card.authors, s0.g.name].filter(Boolean).join(', '), body: h('div.at-star', card.cover && h('img', { src: `img/${card.cover}/200`, alt: '' }), h('div', h('p', card.itemCount > 1 ? `${many(card.itemCount, '{n} livre', '{n} livres')}, ${p >= .995 ? tr('tous lus') : p > 0 ? tr('{n} % lus', { n: Math.round(p * 100) }) : tr('aucun lu')}` : p >= .995 ? tr('Lu') : p > 0 ? tr('{n} % lu', { n: Math.round(p * 100) }) : tr('Pas encore lu')), h('button.btn.btn-primary', { type: 'button', onclick: () => A.navigate(book ? `/item/${book}` : `/series/${card.id}`) }, tr('Ouvrir')))) }, () => { chosen = null; go() }) }
    own(); if (card.itemCount > 1 && !s0.read) try { const d = await A.api.get(`api/series/${card.id}`); s0.read = (d.items ?? []).slice(0, 60).map(i => (i.progress?.finished ? 1 : i.progress?.percent ? .5 : 0)); go() } catch { /* the share is enough */ }
  }
  const fingers = new Map(); let moved = 0, pinch = null
  box.onpointerdown = e => { if (e.target.closest('[data-hold]')) return; fingers.set(e.pointerId, [e.clientX, e.clientY]); if (fingers.size === 1) moved = 0 }
  box.onpointermove = e => { const f = fingers.get(e.pointerId); if (!f) { if (e.pointerType === 'mouse' && !e.target.closest('[data-hold]')) { const s0 = hit(e); if (s0 !== over) { over = s0; box.style.cursor = s0 ? 'pointer' : ''; go() } } return } const dx = e.clientX - f[0], dy = e.clientY - f[1]; moved += Math.abs(dx) + Math.abs(dy); f[0] = e.clientX; f[1] = e.clientY; if (moved > 5 && !box.hasPointerCapture(e.pointerId)) box.setPointerCapture(e.pointerId); if (fingers.size === 1) { if (moved > 5) { x += dx; y += dy } } else { const [a, b] = [...fingers.values()], d = Math.hypot(a[0] - b[0], a[1] - b[1]), r = box.getBoundingClientRect(); if (pinch) zoom(d / pinch, (a[0] + b[0]) / 2 - r.left, (a[1] + b[1]) / 2 - r.top); pinch = d } go() }
  box.onpointerup = box.onpointercancel = e => { if (!fingers.delete(e.pointerId)) return; pinch = null; if (moved > 5 || e.type !== 'pointerup' || fingers.size) return; void show(hit(e)) }
  box.addEventListener('wheel', e => { e.preventDefault(); const r = box.getBoundingClientRect(); zoom(Math.exp(-e.deltaY * (e.deltaMode ? .05 : .0016)), e.clientX - r.left, e.clientY - r.top) }, { passive: false })
  box.ondblclick = e => { const r = box.getBoundingClientRect(); zoom(2.2, e.clientX - r.left, e.clientY - r.top) }
  box.tabIndex = 0; box.onkeydown = e => { if (e.target !== box) return; const d = { ArrowLeft: [70, 0], ArrowRight: [-70, 0], ArrowUp: [0, 70], ArrowDown: [0, -70] }[e.key]; if (d) { x += d[0]; y += d[1]; go() } else if (e.key === '+' || e.key === '=') zoom(1.4); else if (e.key === '-') zoom(1 / 1.4); else return; e.preventDefault(); e.stopPropagation() }
  let first = true; const ro = new ResizeObserver(() => { W = box.clientWidth; H = box.clientHeight; canvas.style.width = `${W}px`; canvas.style.height = `${H}px`; canvas.width = 0; if (first && W) { first = false; fit() } go() }); ro.observe(box)
  const find = h('input.input', { type: 'search', placeholder: tr('Trouver une constellation…'), 'aria-label': tr('Trouver une constellation…'), onkeydown: e => { if (e.key !== 'Enter') return; const f = v => v.normalize('NFD').replace(/[\u0300-\u036f]/g, '').toLowerCase(), q = f(e.target.value.trim()); if (!q) return; const s0 = flat.find(v => f(v.c.name).startsWith(q)) ?? flat.find(v => f(`${v.c.name} ${v.c.authors ?? ''}`).includes(q)); if (!s0) { A.toast(tr('Rien de ce nom dans ce ciel.')); return } k = min * 9; x = W / 2 - s0.x * k; y = H / 2 - s0.y * k; void show(s0) } })
  const books = flat.reduce((a, s0) => a + s0.c.itemCount, 0), read = flat.reduce((a, s0) => a + Math.round((s0.c.readPercent ?? 0) * s0.c.itemCount), 0)
  box.append(zoomButtons(() => ({ zoom, fit })), h('div.at-find', { 'data-hold': '' }, ic('search'), find), h('p.at-more', { 'data-hold': '' }, tr('{a} étoiles, {b} qui brillent', { a: num(books), b: num(read) })))
  canvas.setAttribute('role', 'img'); canvas.setAttribute('aria-label', tr('La bibliothèque en ciel'))
  return { end: () => { ro.disconnect(); cancelAnimationFrame(raf) } }
}
