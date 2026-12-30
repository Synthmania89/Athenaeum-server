/** A frame of a comic page, in shares of its width and height. */
export interface Frame { x: number; y: number; w: number; h: number }

const WIDE = 360
/**
 * The frames of a page, in the order they are read. The gutter is what one reaches from the edge of the page without leaving its colour;
 * the pieces that stay are the frames. A page that cannot be cut that way (one drawing, no gutter) gives an empty list: it is shown whole.
 */
export function framesOf(img: HTMLImageElement, rtl: boolean): Frame[] {
  const W = WIDE, H = Math.round(WIDE * img.naturalHeight / Math.max(1, img.naturalWidth))
  if (!img.naturalWidth || H < 90 || H > 1400) return []
  const c = document.createElement('canvas'); c.width = W; c.height = H
  const g = c.getContext('2d', { willReadFrequently: true }); if (!g) return []
  g.drawImage(img, 0, 0, W, H)
  let px: Uint8ClampedArray
  try { px = g.getImageData(0, 0, W, H).data } catch { return [] }
  const N = W * H, light = new Uint8Array(N)
  for (let i = 0, p = 0; i < N; i++, p += 4) light[i] = (px[p] * 54 + px[p + 1] * 183 + px[p + 2] * 19) >> 8
  return cut(light, W, H, rtl)
}

/** Apart from the canvas, so that it can be tried without a browser. */
export function cut(light: Uint8Array, W: number, H: number, rtl: boolean): Frame[] {
  const N = W * H
  // The colour of the gutter: what most of the edge is made of.
  const edge = new Uint32Array(32); let total = 0
  for (let x = 0; x < W; x++) for (const y of [1, 3, H - 2, H - 4]) { edge[light[y * W + x] >> 3]++; total++ }
  for (let y = 0; y < H; y++) for (const x of [1, 3, W - 2, W - 4]) { edge[light[y * W + x] >> 3]++; total++ }
  let top = 0; for (let i = 1; i < 32; i++) if (edge[i] > edge[top]) top = i
  const near = edge[top] + (edge[top - 1] ?? 0) + (edge[top + 1] ?? 0)
  if (near < total * .3) return []
  const gutter = top * 8 + 4, off = new Uint8Array(N)
  for (let i = 0; i < N; i++) off[i] = Math.abs(light[i] - gutter) > 26 ? 1 : 0
  // Lines a little open are closed, or the gutter would run into the drawings.
  const thick = new Uint8Array(N)
  for (let y = 0; y < H; y++) for (let x = 0; x < W; x++) if (off[y * W + x]) { thick[y * W + x] = 1; if (x + 1 < W) thick[y * W + x + 1] = 1; if (y + 1 < H) thick[(y + 1) * W + x] = 1 }
  const out = new Uint8Array(N), stack = new Int32Array(N); let n = 0
  const reach = (i: number) => { if (!thick[i] && !out[i]) { out[i] = 1; stack[n++] = i } }
  for (let x = 0; x < W; x++) { reach(x); reach((H - 1) * W + x) }
  for (let y = 0; y < H; y++) { reach(y * W); reach(y * W + W - 1) }
  while (n) { const i = stack[--n], x = i % W; if (x > 0) reach(i - 1); if (x < W - 1) reach(i + 1); if (i >= W) reach(i - W); if (i < N - W) reach(i + W) }
  // The pieces that the gutter leaves.
  const seen = new Uint8Array(N), boxes: { x0: number; y0: number; x1: number; y1: number; area: number; cut?: boolean }[] = []
  for (let s = 0; s < N; s++) {
    if (out[s] || seen[s]) continue
    const b = { x0: W, y0: H, x1: 0, y1: 0, area: 0 }; seen[s] = 1; stack[n++] = s
    const step = (i: number) => { if (!out[i] && !seen[i]) { seen[i] = 1; stack[n++] = i } }
    while (n) {
      const i = stack[--n], x = i % W, y = (i / W) | 0; b.area++
      if (x < b.x0) b.x0 = x; if (x > b.x1) b.x1 = x; if (y < b.y0) b.y0 = y; if (y > b.y1) b.y1 = y
      if (x > 0) step(i - 1); if (x < W - 1) step(i + 1); if (i >= W) step(i - W); if (i < N - W) step(i + W)
    }
    if (b.area > 40) boxes.push(b)
  }
  type Box = (typeof boxes)[number]
  const size = (b: Box) => (b.x1 - b.x0 + 1) * (b.y1 - b.y0 + 1)
  const shared = (a: Box, b: Box) => Math.max(0, Math.min(a.x1, b.x1) - Math.max(a.x0, b.x0) + 1) * Math.max(0, Math.min(a.y1, b.y1) - Math.max(a.y0, b.y0) + 1)
  const join = (a: Box, b: Box) => { a.x0 = Math.min(a.x0, b.x0); a.y0 = Math.min(a.y0, b.y0); a.x1 = Math.max(a.x1, b.x1); a.y1 = Math.max(a.y1, b.y1); a.area += b.area }
  // Two that lie on each other are one: a bubble over the border, a figure that steps out.
  for (let again = true; again;) {
    again = false
    for (let i = 0; i < boxes.length && !again; i++) for (let j = i + 1; j < boxes.length; j++) if (shared(boxes[i], boxes[j]) > Math.min(size(boxes[i]), size(boxes[j])) * .35) { join(boxes[i], boxes[j]); boxes.splice(j, 1); again = true; break }
  }
  // Some that a bubble holds together, across a gutter that is there all the same: a line of its colour, with a border on each side.
  for (let k = 0; k < boxes.length && boxes.length < 40; k++) {
    const b = boxes[k]; if (size(b) < N * .12) continue
    const share = (down: boolean, at: number) => { let has = 0; if (down) for (let y = b.y0; y <= b.y1; y++) has += off[y * W + at]; else for (let x = b.x0; x <= b.x1; x++) has += off[at * W + x]; return has / (down ? b.y1 - b.y0 + 1 : b.x1 - b.x0 + 1) }
    for (const down of [true, false]) {
      const from = down ? b.x0 : b.y0, to = down ? b.x1 : b.y1, room = (down ? W : H) * .07, line: number[] = []
      for (let at = from; at <= to; at++) line.push(share(down, at))
      const max = (i: number, d: number) => Math.max(...[1, 2, 3].map(v => line[i + v * d] ?? 0)); let cutAt = -1, most = 1
      for (let i = Math.ceil(room); i < line.length - room; i++) {
        if (line[i] > .24) continue
        let e = i; while (e + 1 < line.length && line[e + 1] <= .24) e++
        if (e - i >= 2 && max(i, -1) > .55 && max(e, 1) > .55 && line[(i + e) >> 1] < most) { most = line[(i + e) >> 1]; cutAt = from + ((i + e) >> 1) }
        i = e
      }
      if (cutAt < 0) continue
      const one: Box = { ...b, area: b.area / 2, cut: true }, two: Box = { ...one }
      if (down) { one.x1 = cutAt - 1; two.x0 = cutAt + 1 } else { one.y1 = cutAt - 1; two.y0 = cutAt + 1 }
      boxes.splice(k, 1, one, two); k--; break
    }
  }
  // Drawings without a border, in pieces: together, when no frame lies between them.
  const loose = (b: Box) => !b.cut && b.area < size(b) * .86
  for (let again = true; again;) {
    again = false
    for (let i = 0; i < boxes.length && !again; i++) for (let j = i + 1; j < boxes.length; j++) {
      if (!loose(boxes[i]) || !loose(boxes[j]) ) continue
      const u = { ...boxes[i] }; join(u, boxes[j]); const apart = Math.max(0, boxes[j].x0 - boxes[i].x1, boxes[i].x0 - boxes[j].x1, boxes[j].y0 - boxes[i].y1, boxes[i].y0 - boxes[j].y1)
      if (apart < W * .07 && size(u) < N * .45 && boxes.every((b, k) => k === i || k === j || loose(b) || shared(u, b) <= size(b) * .1)) { boxes[i] = u; boxes.splice(j, 1); again = true; break }
    }
  }
  // What is too small for a frame (a word in the gutter, a page number) goes with the nearest one when it touches it, or away.
  const big = boxes.filter(b => size(b) >= N * .018 && b.x1 - b.x0 > W * .08 && b.y1 - b.y0 > H * .04)
  for (const s of boxes) if (!big.includes(s) && s.area > 120) {
    const far = (b: Box) => Math.max(0, b.x0 - s.x1, s.x0 - b.x1) + Math.max(0, b.y0 - s.y1, s.y0 - b.y1), best = [...big].sort((a, b) => far(a) - far(b))[0]
    if (best && far(best) < W * .025 && s.y1 < H * .965) join(best, s)
  }
  const covered = big.reduce((a, b) => a + size(b), 0)
  if (big.length < 2 || big.length > 24 || covered < N * .4) return []
  return order(big, rtl).map(b => { const m = 2, x0 = Math.max(0, b.x0 - m), y0 = Math.max(0, b.y0 - m); return { x: x0 / W, y: y0 / H, w: (Math.min(W, b.x1 + 1 + m) - x0) / W, h: (Math.min(H, b.y1 + 1 + m) - y0) / H } })
}

/** Bands from top to bottom, and in each of them from side to side: a tall frame beside two small ones is read before or after both. */
function order<B extends { x0: number; y0: number; x1: number; y1: number }>(all: B[], rtl: boolean): B[] {
  if (all.length < 2) return all
  const split = (from: 'x0' | 'y0', to: 'x1' | 'y1') => {
    const s = [...all].sort((a, b) => a[from] - b[from]), parts: B[][] = [[s[0]]]; let end = s[0][to]
    for (const b of s.slice(1)) { if (b[from] >= end - (s[0][to] - s[0][from]) * .06) parts.push([b]); else parts.at(-1)!.push(b); end = Math.max(end, b[to]) }
    return parts
  }
  const rows = split('y0', 'y1'); if (rows.length > 1) return rows.flatMap(r => order(r, rtl))
  const cols = split('x0', 'x1'); if (cols.length > 1) return (rtl ? cols.reverse() : cols).flatMap(r => order(r, rtl))
  return [...all].sort((a, b) => (Math.abs(a.y0 - b.y0) > 12 ? a.y0 - b.y0 : rtl ? b.x1 - a.x1 : a.x0 - b.x0))
}
