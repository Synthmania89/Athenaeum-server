// ------------------------------------------------------------------ a picture to share

const SHAPES = { square: [1080, 1080], story: [1080, 1920], wide: [1200, 675] }
const PAPERS = [['#1d2433', '#0d111b', '#f0ead9', '#d9b44a'], ['#3a1f3d', '#150b1c', '#f6e9f3', '#f08fb8'], ['#0f3a3b', '#071a1f', '#e8f5ef', '#63d3b0'], ['#f4efe2', '#e2d8bf', '#2c2618', '#9a5b1c'], ['#e6eef7', '#c8d8ea', '#1c2a3c', '#2f6db5']]
const load = src => new Promise(done => { if (!src) { done(null); return } const i = new Image(); i.onload = () => done(i); i.onerror = () => done(null); i.src = src })
const SERIF = '"Literata Variable", Georgia, "Noto Serif", serif', SANS = '"Outfit Variable", system-ui, sans-serif'

/** The lines of a text that is as large as its place allows. */
function fit(c, text, w, tall, big, small, weight = 500, family = SERIF) {
  for (let size = big; ; size -= 2) {
    c.font = `${weight} ${size}px ${family}`
    const lines = []
    for (const part of text.split('\n')) { let line = ''; for (const word of part.split(/(\s+)/)) { if (c.measureText(line + word).width > w && line.trim()) { lines.push(line.trim()); line = word.trimStart() } else line += word } lines.push(line.trim()) }
    if (lines.length * size * 1.4 <= tall || size <= small) { const room = Math.floor(tall / (size * 1.4)); if (lines.length > room) { lines.length = Math.max(1, room); lines[lines.length - 1] = lines[lines.length - 1].replace(/[\s,.;:]*\S*$/, '…') } return { lines, size } }
  }
}

/** Draws a card: a passage, a book that was read, or the numbers of a year. */
async function drawCard(x, shape, paper) {
  const [W, H] = SHAPES[shape], [top, low, ink, accent] = PAPERS[paper], canvas = document.createElement('canvas'), c = canvas.getContext('2d'), M = Math.round(W * .085)
  canvas.width = W; canvas.height = H
  await Promise.all([document.fonts.load(`500 40px ${SERIF}`, 'Aé'), document.fonts.load(`600 30px ${SANS}`, 'Aé')]).catch(() => {})
  const g = c.createLinearGradient(0, 0, W * .3, H); g.addColorStop(0, top); g.addColorStop(1, low); c.fillStyle = g; c.fillRect(0, 0, W, H)
  const pic = await load(cover(x.cover, 600))
  // The cover, out of focus, gives its light to the paper.
  if (pic) { c.save(); c.globalAlpha = .3; c.filter = 'blur(70px) saturate(1.5)'; c.drawImage(pic, W * .25, -H * .12, W, W * pic.height / pic.width); c.restore() }
  c.textBaseline = 'alphabetic'; const rtl = document.dir === 'rtl'; c.direction = rtl ? 'rtl' : 'ltr'; const X = rtl ? W - M : M; c.textAlign = 'start'
  const foot = H - M
  c.fillStyle = accent; c.font = `600 ${W * .024}px ${SANS}`; c.fillText('Athenaeum', X, foot)
  if (x.by) { c.fillStyle = ink; c.globalAlpha = .65; c.textAlign = 'end'; c.fillText(x.by, rtl ? M : W - M, foot); c.globalAlpha = 1; c.textAlign = 'start' }
  if (x.numbers) {
    let y = M + W * .05; c.fillStyle = accent; c.font = `700 ${W * .13}px ${SERIF}`; y += W * .09; c.fillText(x.title, X, y)
    y += W * .055; if (x.text) { c.fillStyle = ink; c.globalAlpha = .8; c.font = `500 ${W * .034}px ${SANS}`; c.fillText(x.text, X, y); c.globalAlpha = 1 }
    const room = foot - W * .07 - y, step = room / Math.ceil(x.numbers.length / 2), size = Math.min(W * .092, step * .42)
    x.numbers.forEach(([n, what], i) => { const px = i % 2 ? (rtl ? W / 2 : W / 2 + M * .2) : X, py = y + step * Math.floor(i / 2) + step * .55; c.fillStyle = ink; c.font = `700 ${size}px ${SANS}`; c.fillText(n, px, py); c.globalAlpha = .68; c.font = `500 ${size * .34}px ${SANS}`; for (const [k, l] of fit(c, what, W / 2 - M * 1.4, size * 1.1, size * .34, 14, 500, SANS).lines.entries()) c.fillText(l, px, py + size * (.52 + k * .42)); c.globalAlpha = 1 })
    return canvas
  }
  const small = pic ? W * (x.quote ? .15 : .36) : 0, ph = pic ? Math.min(small * pic.height / pic.width, small * 1.55) : 0
  const under = x.quote ? Math.max(ph, W * .11) : 0, bottom = foot - W * .07
  if (x.quote) {
    c.fillStyle = accent; c.globalAlpha = .9; c.font = `700 ${W * .2}px ${SERIF}`; c.fillText(rtl ? '”' : '“', X - W * .012, M + W * .13); c.globalAlpha = 1
    const from = M + W * .13, f = fit(c, x.quote, W - 2 * M, bottom - under - W * .07 - from, W * (shape === 'story' ? .066 : .058), W * .024), tall = f.lines.length * f.size * 1.4, y0 = from + Math.max(0, (bottom - under - W * .07 - from - tall) / 2) + f.size
    c.fillStyle = ink; c.font = `500 ${f.size}px ${SERIF}`; f.lines.forEach((l, i) => c.fillText(l, X, y0 + i * f.size * 1.4))
    if (pic) { c.save(); c.shadowColor = 'rgba(0,0,0,.45)'; c.shadowBlur = 24; c.shadowOffsetY = 10; c.drawImage(pic, rtl ? W - M - small : M, bottom - ph, small, ph); c.restore() }
    const tx = rtl ? W - M - (pic ? small + W * .03 : 0) : M + (pic ? small + W * .03 : 0), t = fit(c, x.title, W - 2 * M - small - W * .03, W * .1, W * .036, 18, 700, SANS); c.fillStyle = ink; c.font = `700 ${t.size}px ${SANS}`
    const ty = bottom - (x.maker ? W * .045 : W * .012) - (t.lines.length - 1) * t.size * 1.2; t.lines.forEach((l, i) => c.fillText(l, tx, ty + i * t.size * 1.2)); if (x.maker) { c.globalAlpha = .7; c.font = `500 ${W * .027}px ${SANS}`; c.fillText(x.maker.slice(0, 60), tx, bottom - W * .004); c.globalAlpha = 1 }
    return canvas
  }
  // A book that was read: its cover in the middle, with its stars.
  const tall = shape === 'wide', cw = tall ? H * .5 : W * .5, ch = pic ? cw * pic.height / pic.width : 0, cy = tall ? (H - ch) / 2 - W * .01 : M * 1.2, cx = tall ? (rtl ? W - M - cw : M) : (W - cw) / 2
  if (pic) { c.save(); c.shadowColor = 'rgba(0,0,0,.5)'; c.shadowBlur = 46; c.shadowOffsetY = 20; c.drawImage(pic, cx, cy, cw, ch); c.restore() }
  const tx = tall && pic ? (rtl ? cx - M * .8 : cx + cw + M * .8) : X, room = tall && pic ? W - 2 * M - cw - M * .8 : W - 2 * M; let y = tall ? H * .34 : cy + ch + W * .085
  if (x.text) { c.fillStyle = accent; c.font = `600 ${W * .03}px ${SANS}`; c.fillText(x.text, tx, y); y += W * .06 }
  const t = fit(c, x.title, room, W * .19, W * .064, 22, 700); c.fillStyle = ink; c.font = `700 ${t.size}px ${SERIF}`; t.lines.forEach((l, i) => c.fillText(l, tx, y + i * t.size * 1.18)); y += t.lines.length * t.size * 1.18
  if (x.maker) { c.globalAlpha = .75; c.font = `500 ${W * .031}px ${SANS}`; c.fillText(x.maker.slice(0, 60), tx, y); c.globalAlpha = 1; y += W * .06 }
  if (x.rating) { const s = W * .021; for (let i = 0; i < 5; i++) { const on = Math.max(0, Math.min(1, x.rating - i)), ox = tx + (rtl ? -1 : 1) * (s + i * s * 2.5), star = () => { c.beginPath(); for (let k = 0; k < 10; k++) { const r = k % 2 ? s * .42 : s, a = k * Math.PI / 5; c.lineTo(ox + r * Math.sin(a), y - r * Math.cos(a)) } c.closePath() }; star(); c.fillStyle = ink; c.globalAlpha = .22; c.fill(); c.globalAlpha = 1; if (on) { c.save(); c.beginPath(); c.rect(ox - s, y - s, 2 * s * on, 2 * s); c.clip(); star(); c.fillStyle = accent; c.fill(); c.restore() } } }
  return canvas
}

/** Shows the card, lets its shape and its paper be chosen, then saves it, copies it or hands it to another app. */
function shareCard(x) {
  let shape = pref('shape', 'square'), paper = pref('paper', 0), blob = null
  const name = `${(x.title || 'athenaeum').replace(/[^\p{L}\p{N} _-]+/gu, '').trim().slice(0, 60) || 'athenaeum'}.png`
  const file = () => new File([blob], name, { type: 'image/png' })
  const save = () => { const a = h('a', { href: URL.createObjectURL(blob), download: name }); a.click(); setTimeout(() => URL.revokeObjectURL(a.href), 5000) }
  let shown = null, turn = 0
  const draw = async () => { const n = ++turn, canvas = await drawCard(x, shape, paper); if (n !== turn || !shown) return; shown.replaceChildren(canvas); canvas.setAttribute('role', 'img'); canvas.setAttribute('aria-label', [x.quote, x.title, x.maker].filter(Boolean).join(', ')); blob = await new Promise(ok => canvas.toBlob(ok, 'image/png')) }
  A.ui.dialog({
    title: tr('Une image à partager'), wide: true,
    render: el => {
      shown = h('div.jo-share')
      const shapes = h('div.segments', { role: 'group', 'aria-label': tr('Forme') }, [['square', 'Carrée'], ['story', 'Verticale'], ['wide', 'Large']].map(([k, n]) => h('button', { type: 'button', 'aria-pressed': String(k === shape), onclick: e => { shape = k; A.prefs.set('shape', JSON.stringify(k)); e.currentTarget.parentNode.querySelectorAll('button').forEach(b => b.setAttribute('aria-pressed', String(b === e.currentTarget))); void draw() } }, tr(n))))
      const papers = h('div.jo-papers', PAPERS.map((p, i) => h('button', { type: 'button', 'aria-pressed': String(i === paper), 'aria-label': tr('Papier {n}', { n: i + 1 }), style: { background: `linear-gradient(135deg, ${p[0]}, ${p[1]})`, '--dot': p[3] }, onclick: e => { paper = i; A.prefs.set('paper', JSON.stringify(i)); papers.querySelectorAll('button').forEach(b => b.setAttribute('aria-pressed', String(b === e.currentTarget))); void draw() } })))
      el.append(h('div.jo-share-tools', shapes, papers), shown); void draw()
      return () => { shown = null }
    },
    foot: el => el.append(...[
      navigator.canShare?.({ files: [new File([''], 'a.png', { type: 'image/png' })] }) && h('button.btn.btn-ghost', { type: 'button', onclick: () => blob && navigator.share({ files: [file()] }).catch(() => {}) }, ic('share'), tr('Partager')),
      window.ClipboardItem && navigator.clipboard?.write && h('button.btn.btn-ghost', { type: 'button', onclick: () => blob && navigator.clipboard.write([new ClipboardItem({ 'image/png': blob })]).then(() => A.toast(tr('Image copiée.'), 'ok'), oops) }, ic('copy'), tr('Copier')),
      h('button.btn.btn-primary', { type: 'button', onclick: () => blob && save() }, ic('download'), tr('Enregistrer l\'image')),
    ].filter(Boolean)),
  })
}
const signed = () => tr('Lu par {name}', { name: A.me()?.name ?? '' })
