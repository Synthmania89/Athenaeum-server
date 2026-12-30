// ================================================================== what falls
// One canvas between the bar and the player, a few dozen small pictures made once, 30 images a second at most. It stops when the page is
// not looked at, in the readers and after ten minutes without a hand on the mouse, and there is less of it on a computer that has better things to do.

const Sky = (() => {
  let canvas = null, ctx = null, w = 0, h = 0, dpr = 1, look = null, amount = 0, frame = 0, before = 0, wind = 0, started = 0
  let falling = [], loose = [], sprites = [], ledges = [], share = 1, tired = 0, rested = 0, ticks = 0, tickTime = 0, touched = Date.now(), asleep = false
  const AMOUNT = { calm: 16, normal: 32, lots: 64 }, STEP = 1000 / 30 - 5, CALM = 'ath.seasons.rest'

  // ------------------------------------------------ the small pictures
  const sheet = size => { const c = document.createElement('canvas'); c.width = c.height = Math.ceil(size * dpr); const x = c.getContext('2d'); x.scale(c.width / 24, c.height / 24); x.translate(12, 12); return [c, x] }
  function soft(size, colour, core) {
    const [c, x] = sheet(size), g = x.createRadialGradient(0, 0, 0, 0, 0, 11)
    g.addColorStop(0, colour); g.addColorStop(core, colour); g.addColorStop(1, colour.length === 7 ? colour + '00' : 'transparent')
    x.fillStyle = g; x.beginPath(); x.arc(0, 0, 11, 0, 7); x.fill()
    return c
  }
  function crystal(size, colour) {
    const [c, x] = sheet(size); x.strokeStyle = colour; x.lineWidth = 1.7; x.lineCap = 'round'
    for (let i = 0; i < 6; i++) { x.beginPath(); x.moveTo(0, 0); x.lineTo(0, -10); x.moveTo(-3, -9); x.lineTo(0, -6); x.lineTo(3, -9); x.moveTo(-2.2, -5); x.lineTo(0, -3); x.lineTo(2.2, -5); x.stroke(); x.rotate(Math.PI / 3) }
    return c
  }
  function twinkle(size, colour) {
    const [c, x] = sheet(size); x.fillStyle = colour
    x.beginPath(); for (let i = 0; i < 8; i++) { const a = i * Math.PI / 4, r = i % 2 ? 2 : 10; x.lineTo(r * Math.sin(a), -r * Math.cos(a)) } x.closePath(); x.fill()
    return c
  }
  /** The drawings of the piles, as pictures. They are ready a moment later: until then nothing is drawn in their place. */
  function drawn(size, kind, colour) {
    const [c, x] = sheet(size), img = new Image()
    img.onload = () => { x.drawImage(img, -12, -12, 24, 24); c.ready = true }
    img.src = svgUrl(96, 96, `<g transform="scale(4) translate(12 12)">${PIECES[kind](colour)}</g>`, 1).slice(5, -2)
    c.ready = false
    return c
  }
  const KINDS = {
    flake: { size: [5, 11], fall: [24, 46], sway: 16, spin: 0, lands: .5, colours: () => (isLight() ? ['#9fbbd9'] : ['#ffffff']), make: (s, c) => soft(s, c, .35) },
    crystal: { size: [11, 17], fall: [20, 34], sway: 22, spin: .5, lands: .4, colours: () => (isLight() ? ['#7fa3cc'] : ['#f2f9ff']), make: crystal },
    spark: { size: [6, 12], fall: [10, 24], sway: 10, spin: .3, lands: 0, blink: true, make: (s, c) => twinkle(s, isLight() ? '#d99a1f' : c) },
    powder: { size: [22, 52], fall: [8, 18], sway: 34, spin: 0, lands: 0, alpha: .42, make: (s, c) => soft(s, c, .05) },
    confetti: { size: [15, 20], fall: [34, 60], sway: 14, spin: 2.6, flip: 3, lands: .4, make: (s, c) => drawn(s, 'crumb', c) },
    petal: { size: [12, 18], fall: [22, 40], sway: 34, spin: 1.2, flip: 1.3, lands: .4, make: (s, c) => drawn(s, 'petal', c) },
    leaf: { size: [16, 25], fall: [24, 44], sway: 44, spin: 1.1, flip: .9, lands: .4, make: (s, c) => drawn(s, 'leaf', c) },
    page: { size: [17, 25], fall: [20, 36], sway: 40, spin: .8, flip: .8, lands: .3, make: (s, c) => drawn(s, 'page', c) },
    bat: { size: [22, 34], fall: [-12, 6], sway: 20, spin: 0, flap: true, lands: 0, drift: 34, make: (s, c) => drawn(s, 'bat', c) },
  }
  for (const [k, spin] of [['heart', .5], ['star', .6], ['clover', .9], ['blossom', .9], ['strip', .5]]) KINDS[k] = { size: [14, 21], fall: [20, 38], sway: 24, spin, lands: .35, make: (s, c) => drawn(s, k, c) }

  function makeSprites() {
    sprites = []
    for (const [kind, part, colours] of look.fall) {
      const k = KINDS[kind], cs = colours ?? k.colours?.() ?? look.colours
      const set = cs.flatMap(c => (cs.length > 3 ? [.5] : [.15, .85]).map(q => { const s = k.size[0] + (k.size[1] - k.size[0]) * q; return { image: k.make(s, c), size: s, k } }))
      for (let i = 0; i < part; i++) sprites.push(set)
    }
  }
  const any = list => list[Math.floor(Math.random() * list.length)]
  function fresh(p, first) {
    const s = any(any(sprites)), near = .55 + Math.random() * .45
    return Object.assign(p, {
      s, near, x: Math.random() * (w + 80) - 40, y: first ? -Math.random() * h * 1.1 : -20 - Math.random() * 30, rest: 0,
      v: (s.k.fall[0] + Math.random() * (s.k.fall[1] - s.k.fall[0])) * near, sway: s.k.sway * (.5 + Math.random() * .7), pace: .35 + Math.random() * .5, t: Math.random() * 20,
      turn: Math.random() * 6.3, spin: s.k.spin * (Math.random() * 2 - 1), lands: Math.random() < s.k.lands, gone: false,
      ...(s.k.flap && { y: Math.random() * h * .6, x: Math.random() < .5 ? -30 : w + 30 }),
    })
  }

  // ------------------------------------------------ the page around it
  function size() {
    if (!canvas) return
    const r = canvas.getBoundingClientRect(), d = Math.min(window.devicePixelRatio || 1, 1.5)
    const same = d === dpr
    w = r.width; h = r.height; dpr = d
    canvas.width = Math.round(w * dpr); canvas.height = Math.round(h * dpr)
    if (!same && look) makeSprites()
    fill()
  }
  /** As many as asked for a page of 1500 by 900, fewer on a small one. */
  function fill() {
    const n = Math.round(amount * share * Math.max(.4, Math.min(1.5, w * h / 1.35e6)))
    while (falling.length < n) falling.push(fresh({}, true))
    falling.length = n
  }

  function draw(p, dt, now) {
    const { s } = p, k = s.k
    let a = k.alpha ?? .55 + .45 * p.near
    if (p.rest) {
      p.rest += dt
      a *= Math.max(0, 1 - (p.rest - .7) / 1.1)
      if (a <= 0) { fresh(p); return }
    } else {
      p.t += dt; p.turn += p.spin * dt
      const y = p.y
      p.y += p.v * dt
      p.x += (Math.cos(p.t * p.pace * 2) * p.sway * p.pace + wind * p.near * 14) * dt + (k.drift ? (p.dir ??= p.x < 0 ? 1 : -1) * k.drift * p.near * dt : 0)
      if (p.y > h + 20 || p.x < -60 || p.x > w + 60) { p.dir = undefined; fresh(p); return }
      if (p.lands) for (const l of ledges) if (y < l.y && p.y >= l.y && p.x > l.x1 && p.x < l.x2) { p.y = l.y; p.rest = .01; break }
    }
    if (s.image.ready === false) return
    const q = s.size * (.7 + .3 * p.near)
    if (k.blink) a *= .35 + .65 * Math.abs(Math.sin(p.t * 1.4))
    ctx.globalAlpha = a
    const c = Math.cos(p.turn), n = Math.sin(p.turn), flat = k.flip ? .35 + .65 * Math.abs(Math.cos(p.t * k.flip)) : k.flap ? .75 + .25 * Math.sin(now / 90 + p.t) : 1
    if (k.flap) ctx.setTransform(dpr, 0, 0, dpr * flat, p.x * dpr, p.y * dpr)
    else ctx.setTransform(c * flat * dpr, n * flat * dpr, -n * dpr, c * dpr, p.x * dpr, p.y * dpr)
    ctx.drawImage(s.image, -q / 2, -q / 2, q, q)
  }
  function loop(now) {
    frame = requestAnimationFrame(loop)
    // How often the browser comes back tells how busy it is.
    if (before && now - started > 4000) { const d = now - (loop.last ?? now); if (d > 0 && d < 250) { tickTime += d; ticks++ } if (ticks >= 120) { weigh(); if (!ctx) return } }
    loop.last = now
    if (now - before < STEP) return
    const dt = Math.min(.08, (now - before) / 1000); before = now
    wind = Math.sin(now / 9000) * .7 + Math.sin(now / 23000) * .6
    ctx.setTransform(1, 0, 0, 1, 0, 0); ctx.clearRect(0, 0, canvas.width, canvas.height)
    for (const p of falling) draw(p, dt, now)
    for (let i = loose.length - 1; i >= 0; i--) {
      const p = loose[i]; p.life -= dt
      if (p.life <= 0) { loose.splice(i, 1); continue }
      p.vy += 260 * dt; p.x += p.vx * dt; p.y += p.vy * dt; p.turn += p.spin * dt
      if (p.s.image.ready === false) continue
      ctx.globalAlpha = Math.min(1, p.life * 2.2)
      const c = Math.cos(p.turn) * dpr, n = Math.sin(p.turn) * dpr, q = p.s.size * .7
      ctx.setTransform(c, n, -n, c, p.x * dpr, p.y * dpr); ctx.drawImage(p.s.image, -q / 2, -q / 2, q, q)
    }
    ctx.globalAlpha = 1
    if (Date.now() - touched > 6e5) { asleep = true; pause() }
  }
  /**
   * A page that is drawn 30 times a second is a good page: a screen or a browser that saves power does no more, and what falls needs no more. Under 22, twice in a
   * row, less falls: three fifths, then a third. Only a page that hardly moves any more, under 11, has none, for ten minutes. When it goes well again, it all comes back.
   */
  const SHARES = [1, .6, .3]
  function weigh() {
    const pace = tickTime / ticks; ticks = tickTime = 0
    if (Sky.steady) return
    tired = pace > 45 ? tired + 1 : 0; rested = pace < 36 ? rested + 1 : 0
    const at = SHARES.indexOf(share)
    if (tired >= 2) {
      tired = 0
      if (at < 2) { share = SHARES[at + 1]; fill() }
      else if (pace > 90) { stop(); try { sessionStorage.setItem(CALM, String(Date.now())) } catch { /* off */ } }
    } else if (rested >= 6 && at > 0) { rested = 0; share = SHARES[at - 1]; fill() }
  }
  function run() { if (canvas && !frame && !asleep && !document.hidden) { before = 0; loop.last = undefined; started = performance.now(); frame = requestAnimationFrame(t => { before = t; frame = requestAnimationFrame(loop) }) } }
  function pause() { cancelAnimationFrame(frame); frame = 0; if (ctx) { ctx.setTransform(1, 0, 0, 1, 0, 0); ctx.clearRect(0, 0, canvas.width, canvas.height) } }
  function stop() { pause(); canvas?.remove(); canvas = ctx = null; falling = []; loose = []; ledges = [] }

  for (const e of ['pointerdown', 'pointermove', 'keydown', 'wheel', 'touchstart']) window.addEventListener(e, () => { touched = Date.now(); if (asleep) { asleep = false; run() } }, { passive: true })
  document.addEventListener('visibilitychange', () => (document.hidden ? pause() : run()))
  let resized = 0
  window.addEventListener('resize', () => { clearTimeout(resized); resized = setTimeout(size, 200) })
  let scrolled = window.scrollY
  window.addEventListener('scroll', () => {
    const d = window.scrollY - scrolled; scrolled = window.scrollY
    if (!canvas || Math.abs(d) > h) return
    // The near ones follow the page a little: it gives the air some depth. What lies on a box moves with it.
    for (const p of falling) p.y -= p.rest ? d : d * .22 * p.near
    for (const l of ledges) l.y -= d
  }, { passive: true })

  return {
    steady: false,
    start(next, much) {
      try { if (Date.now() - Number(sessionStorage.getItem(CALM) ?? 0) < 6e5 && !Sky.steady) return } catch { /* off */ }
      const n = AMOUNT[much] ?? AMOUNT.normal
      if (canvas && look === next && amount === n) return
      const changed = look !== next
      look = next; amount = n; share = 1
      if (!canvas) { canvas = document.createElement('canvas'); canvas.className = 'fete-sky'; canvas.setAttribute('aria-hidden', 'true'); document.body.append(canvas); ctx = canvas.getContext('2d'); dpr = Math.min(window.devicePixelRatio || 1, 1.5) }
      if (changed) { falling = []; makeSprites() }
      size(); run()
    },
    stop,
    resize: size,
    redraw() { if (canvas && look) { makeSprites(); for (const p of falling) p.s = any(any(sprites)) } },
    /** The top edges on which something may come to rest, in the coordinates of the window. */
    ledges(list) { if (canvas) { const top = canvas.getBoundingClientRect().top; ledges = list.map(l => ({ ...l, y: l.y - top })) } },
    /** What is shaken off the top of a box. */
    shake(x1, x2, y) {
      if (!canvas || !frame || loose.length > 30) return
      const top = canvas.getBoundingClientRect().top, set = sprites.flat().filter(s => s.k.lands)
      if (set.length) for (let i = 0; i < 7; i++) loose.push({ s: any(set), x: x1 + Math.random() * (x2 - x1), y: y - top, vx: (Math.random() - .5) * 50, vy: -20 - Math.random() * 40, turn: Math.random() * 6, spin: (Math.random() - .5) * 5, life: .8 + Math.random() * .5 })
    },
    state: () => ({ on: !!canvas, running: !!frame, count: falling.length, ledges: ledges.length, share, asleep }),
  }
})()
