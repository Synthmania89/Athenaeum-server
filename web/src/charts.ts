import { num, t } from './i18n'

// Small charts, drawn by hand in SVG: the same ones for the administration, for the plugins (window.Athenaeum.charts) and for everybody's reading.
// Nothing is loaded for them, they take the colours of the theme, and each can be read as a table.

export interface Series { name: string; values: number[]; /** 1 to 8: a place in the palette, always the same for the same thing. Nothing: the accent of the theme. */ color?: number }
export interface ChartOptions {
  labels: string[]
  /** What is said of a column when it is pointed at; the label when absent. */
  full?: string[]
  series: Series[]
  format?: (n: number) => string
  height?: number
  /** 1024 for what is weighed: the steps of the axis are round megabytes. */
  unit?: number
  /** Whether the numbers are parts of one whole that can be put on top of one another. */
  stacked?: boolean
  onPick?: (index: number) => void
  /** Said by a reader of the screen. */
  title?: string
}
export interface Drawn { set: (o: Partial<ChartOptions>) => void; end: () => void }

const NS = 'http://www.w3.org/2000/svg'
const svg = (tag: string, attrs: Record<string, string | number>, ...kids: (Node | string)[]) => { const e = document.createElementNS(NS, tag); for (const [k, v] of Object.entries(attrs)) e.setAttribute(k, String(v)); e.append(...kids); return e }
const html = (tag: string, cls = '', text?: string) => { const e = document.createElement(tag); if (cls) e.className = cls; if (text != null) e.textContent = text; return e }
export const inkOf = (c?: number) => (c ? `var(--s${(c - 1) % 8 + 1})` : 'var(--accent)')

/** Round steps for an axis: 0, 25, 50, 75… Three or four of them. */
function steps(max: number, whole = false, unit = 0): number[] {
  if (max <= 0) return [0, 1]
  if (unit && max >= unit) { let k = 1; while (max / k >= unit) k *= unit; return steps(max / k).map(v => v * k) }
  const raw = max / 3, p = 10 ** Math.floor(Math.log10(raw)), step = [1, 2, 2.5, 5, 10].map(m => m * p).find(s => s >= raw - 1e-9 && (!whole || Number.isInteger(s)))!, s = max <= 4 && Number.isInteger(max) ? Math.max(1, Math.ceil(max / 4)) : step
  const out = [0]; while (out[out.length - 1] < max - 1e-9) out.push(+(out[out.length - 1] + s).toPrecision(12))
  return out
}

/** The box that follows the pointer. One for the whole page. */
let tip: HTMLElement | null = null
export function hint(at: { x: number; y: number } | null, title?: string, lines: { name?: string; value: string; ink?: string }[] = []) {
  if (!at) { tip?.remove(); tip = null; return }
  if (!tip) { tip = html('div', 'chart-tip'); tip.setAttribute('role', 'status'); document.body.append(tip) }
  tip.replaceChildren(...(title ? [html('b', '', title)] : []), ...lines.map(l => { const p = html('p'); if (l.ink) { const i = html('i'); i.style.background = l.ink; p.append(i) } if (l.name) p.append(html('span', '', l.name)); p.append(html('em', '', l.value)); return p }))
  const r = tip.getBoundingClientRect(); tip.style.left = `${Math.max(8, Math.min(innerWidth - r.width - 8, at.x + 14 + r.width > innerWidth ? at.x - r.width - 14 : at.x + 14))}px`; tip.style.top = `${Math.max(8, at.y - r.height - 12)}px`
}

function legend(series: Series[]) {
  const box = html('div', 'chart-legend')
  for (const s of series) { const l = html('span'); const i = html('i'); i.style.background = inkOf(s.color); l.append(i, s.name); box.append(l) }
  return box
}
/** The same numbers in a table, behind a small button: for whoever cannot see the colours, or wants the figure itself. */
function numbers(o: ChartOptions, f: (n: number) => string) {
  const d = html('details', 'chart-table'), s = html('summary', '', t('Voir les chiffres')); d.append(s)
  d.addEventListener('toggle', () => {
    if (!(d as HTMLDetailsElement).open || d.childElementCount > 1) return
    const table = html('table'), head = html('tr'); head.append(html('th'), ...o.series.map(x => html('th', '', x.name))); table.append(head)
    o.labels.forEach((l, i) => { const r = html('tr'); r.append(html('th', '', o.full?.[i] ?? l), ...o.series.map(x => html('td', '', f(x.values[i] ?? 0)))); table.append(r) })
    const w = html('div'); w.append(table); d.append(w)
  })
  return d
}

function chart(el: HTMLElement, first: ChartOptions, paint: (g: SVGElement, o: ChartOptions, box: { w: number; h: number; x: (i: number) => number; y: (v: number) => number; band: number; f: (n: number) => string }) => void): Drawn {
  let o = first, on = -1, width = 0
  const root = html('div', 'chart'), plot = html('div', 'chart-plot'); root.append(plot); el.replaceChildren(root)
  const draw = () => {
    const w = plot.clientWidth; if (w < 40) return
    width = w
    const f = o.format ?? num, H = o.height ?? 190, bottom = 22, top = 8, n = o.labels.length
    const totals = o.labels.map((_, i) => (o.stacked ? o.series.reduce((a, s) => a + (s.values[i] ?? 0), 0) : Math.max(0, ...o.series.map(s => s.values[i] ?? 0))))
    const ticks = steps(Math.max(0, ...totals), o.series.every(s => s.values.every(Number.isInteger)), o.unit), max = ticks[ticks.length - 1], h = H - bottom - top
    const left = 12 + Math.max(...ticks.map(v => f(v).length)) * 6.6, inner = Math.max(20, w - left - 4), band = inner / Math.max(1, n)
    const x = (i: number) => left + band * (i + .5), y = (v: number) => top + h - (v / max) * h
    const g = svg('svg', { width: w, height: H, viewBox: `0 0 ${w} ${H}`, role: 'img', 'aria-label': o.title ?? o.series.map(s => s.name).join(', ') })
    for (const v of ticks) g.append(svg('line', { x1: left, x2: w - 4, y1: Math.round(y(v)) + .5, y2: Math.round(y(v)) + .5, class: v ? 'chart-grid' : 'chart-base' }), svg('text', { x: left - 8, y: y(v) + 4, 'text-anchor': 'end' }, f(v)))
    const longest = Math.max(...o.labels.map(l => l.length)) * 6.8 + 12, every = Math.max(1, Math.ceil(longest / band))
    o.labels.forEach((l, i) => { if ((n - 1 - i) % every === 0 && x(i) - longest / 2 + 6 > left - 14) g.append(svg('text', { x: Math.min(x(i), w - longest / 2 + 4), y: H - 5, 'text-anchor': 'middle' }, l)) })
    const lit = svg('rect', { y: top, height: h, width: band, class: 'chart-lit', visibility: 'hidden' }); g.append(lit)
    paint(g, o, { w, h: top + h, x, y, band, f })
    plot.replaceChildren(g)
    if (!max || totals.every(v => !v)) { const p = html('p', 'chart-none', t('Rien à montrer sur cette période.')); plot.append(p) }
    const point = (i: number, at: { x: number; y: number }) => {
      if (i < 0 || i >= n) { leave(); return }
      if (on !== i) { on = i; lit.setAttribute('x', String(left + band * i)); lit.setAttribute('visibility', 'visible') }
      hint(at, o.full?.[i] ?? o.labels[i], [...(o.stacked && o.series.length > 1 ? [{ name: t('Total'), value: f(totals[i]) }] : []), ...o.series.map(s => ({ name: o.series.length > 1 ? s.name : undefined, value: f(s.values[i] ?? 0), ink: o.series.length > 1 ? inkOf(s.color) : undefined }))])
    }
    const leave = () => { on = -1; lit.setAttribute('visibility', 'hidden'); hint(null) }
    const where = (e: PointerEvent) => Math.floor((e.clientX - plot.getBoundingClientRect().left - left) / band)
    plot.onpointermove = e => point(where(e), { x: e.clientX, y: e.clientY }); plot.onpointerleave = leave; plot.onpointerdown = e => point(where(e), { x: e.clientX, y: e.clientY })
    plot.onclick = e => { const i = where(e as PointerEvent); if (o.onPick && i >= 0 && i < n) o.onPick(i) }
    plot.style.cursor = o.onPick ? 'pointer' : ''
    // With the arrows, for whoever has no mouse.
    plot.tabIndex = 0; plot.setAttribute('aria-label', o.title ?? ''); plot.onblur = leave
    plot.onkeydown = e => { if (e.key === 'ArrowLeft' || e.key === 'ArrowRight') { e.preventDefault(); const i = Math.max(0, Math.min(n - 1, on < 0 ? n - 1 : on + (e.key === 'ArrowRight' ? 1 : -1))), r = plot.getBoundingClientRect(); point(i, { x: r.left + x(i), y: r.top + 20 }) } else if (e.key === 'Enter' && on >= 0) o.onPick?.(on); else if (e.key === 'Escape') leave() }
  }
  const dress = () => { root.querySelectorAll('.chart-legend, .chart-table').forEach(x => x.remove()); if (o.series.length > 1) root.prepend(legend(o.series)); root.append(numbers(o, o.format ?? num)) }
  dress(); draw()
  const ro = new ResizeObserver(() => { if (Math.abs(plot.clientWidth - width) > 1) draw() }); ro.observe(plot)
  return { set: x => { o = { ...o, ...x }; if (!root.querySelector('.chart-table[open]')) dress(); draw() }, end: () => { ro.disconnect(); hint(null); el.replaceChildren() } }
}

const cap = (x: number, y: number, w: number, h: number, r: number) => { const q = Math.min(r, w / 2, h); return `M${x} ${y + h}V${y + q}Q${x} ${y} ${x + q} ${y}H${x + w - q}Q${x + w} ${y} ${x + w} ${y + q}V${y + h}Z` }

/** Columns: one for each label, cut into its parts when there are several. */
export const bars = (el: HTMLElement, o: ChartOptions) => chart(el, { stacked: true, ...o }, (g, o, { h, x, y, band }) => {
  const w = Math.max(2, Math.min(34, band - Math.max(2, band * .28)))
  o.labels.forEach((_, i) => {
    let sum = 0; const parts = o.series.map(s => ({ v: s.values[i] ?? 0, ink: inkOf(s.color) })).filter(p => p.v > 0)
    parts.forEach((p, n) => {
      const low = y(sum), high = y(sum + p.v), gap = n ? 2 : 0, tall = Math.max(1, low - high - gap); sum += p.v
      g.append(svg('path', { d: n === parts.length - 1 ? cap(x(i) - w / 2, Math.min(high, h - 1), w, tall, 4) : `M${x(i) - w / 2} ${high}h${w}v${tall}h${-w}Z`, style: `fill:${p.ink}` }))
    })
  })
})

/** Lines over time. One alone has its surface lightly filled. */
export const lines = (el: HTMLElement, o: ChartOptions) => chart(el, o, (g, o, { h, x, y }) => {
  for (const s of o.series) {
    const at = s.values.map((v, i) => `${x(i).toFixed(1)} ${y(v).toFixed(1)}`)
    if (o.series.length === 1 && at.length > 1) g.append(svg('path', { d: `M${at.join('L')}L${x(at.length - 1)} ${h}L${x(0)} ${h}Z`, style: `fill:${inkOf(s.color)};opacity:.13` }))
    g.append(svg('path', { d: `M${at.join('L')}`, class: 'chart-line', style: `stroke:${inkOf(s.color)}` }))
    if (at.length) g.append(svg('circle', { cx: x(at.length - 1), cy: y(s.values[at.length - 1]), r: 4, class: 'chart-dot', style: `fill:${inkOf(s.color)}` }))
  }
})

/** A square for each meeting of a line and a column, the more the fuller: the hours of a week, the days of a year. `-1`: no such square. */
export function cells(el: HTMLElement, o: { rows: string[]; columns: string[]; /** [line][column] */ values: number[][]; tell: (line: number, column: number, v: number) => { title: string; value: string }; onPick?: (line: number, column: number) => void; title?: string; /** How many columns between two names. */ every?: number }) {
  const max = Math.max(1, ...o.values.flat()), box = html('div', 'heat'); box.style.setProperty('--cols', String(o.columns.length)); box.setAttribute('role', 'img'); if (o.title) box.setAttribute('aria-label', o.title)
  box.append(html('span')); const every = o.every ?? 1
  o.columns.forEach((c, i) => { const s = html('span', 'heat-col', i % every === 0 ? c : ''); box.append(s) })
  o.rows.forEach((r, y) => {
    box.append(html('span', 'heat-row', r))
    o.columns.forEach((_, x) => {
      const v = o.values[y]?.[x] ?? -1, c = html(o.onPick && v > 0 ? 'button' : 'i', 'heat-cell'); if (v < 0) c.style.visibility = 'hidden'
      // Five steps, by the square root: a quiet day can still be told from an empty one.
      else c.dataset.level = String(v === 0 ? 0 : Math.max(1, Math.ceil(Math.sqrt(v / max) * 5)))
      if (v >= 0) { const say = (e: PointerEvent) => { const s = o.tell(y, x, v); hint({ x: e.clientX, y: e.clientY }, s.title, [{ value: s.value }]) }; c.onpointermove = say; c.onpointerdown = say; c.onpointerleave = () => hint(null); if (o.onPick && v > 0) { c.setAttribute('aria-label', Object.values(o.tell(y, x, v)).join(' : ')); c.onclick = () => o.onPick!(y, x) } }
      box.append(c)
    })
  })
  el.replaceChildren(box)
}

/** A list where each line is as long as its number. */
export function ranks(el: HTMLElement, rows: { name: string; value: number; note?: string; picture?: string; color?: number; run?: () => void }[], format: (n: number) => string = num) {
  const max = Math.max(1, ...rows.map(r => r.value)), box = html('div', 'ranks')
  for (const r of rows) {
    const l = html(r.run ? 'button' : 'div', 'rank'); if (r.picture) { const i = html('img') as HTMLImageElement; i.src = r.picture; i.alt = ''; i.loading = 'lazy'; l.append(i) }
    const m = html('span', 'rank-main'), top = html('span', 'rank-top'); top.append(html('b', '', r.name), html('em', '', format(r.value))); const bar = html('span', 'rank-bar'), fill = html('i'); fill.style.width = `${Math.max(1.5, r.value / max * 100)}%`; if (r.color) fill.style.background = inkOf(r.color); bar.append(fill); m.append(top, bar); if (r.note) m.append(html('small', '', r.note))
    l.append(m); if (r.run) l.onclick = r.run; box.append(l)
  }
  el.replaceChildren(box)
}

/** A line without axes, as high as a line of text: where it has been lately. */
export function spark(el: HTMLElement, values: number[], max?: number) {
  const w = 120, h = 34, top = max ?? Math.max(1e-9, ...values), at = values.map((v, i) => `${(i / Math.max(1, values.length - 1) * w).toFixed(1)} ${(h - 2 - Math.min(1, v / top) * (h - 5)).toFixed(1)}`)
  const g = svg('svg', { viewBox: `0 0 ${w} ${h}`, preserveAspectRatio: 'none', class: 'spark', 'aria-hidden': 'true' })
  if (at.length > 1) g.append(svg('path', { d: `M${at.join('L')}L${w} ${h}L0 ${h}Z`, class: 'spark-fill' }), svg('path', { d: `M${at.join('L')}`, class: 'spark-line' }))
  el.replaceChildren(g)
}

/** How much of a whole: a disk, a goal. `words` stand in the middle. */
export function ring(el: HTMLElement, part: number, words: string, small = '') {
  const c = 2 * Math.PI * 42, g = svg('svg', { viewBox: '0 0 100 100', class: 'ring', role: 'img', 'aria-label': `${words} ${small}` })
  g.append(svg('circle', { cx: 50, cy: 50, r: 42, class: 'ring-track' }), svg('circle', { cx: 50, cy: 50, r: 42, class: 'ring-fill', 'stroke-dasharray': `${Math.max(0, Math.min(1, part)) * c} ${c}`, transform: 'rotate(-90 50 50)' }), svg('text', { x: 50, y: small ? 51 : 56, 'text-anchor': 'middle', class: 'ring-words' }, words))
  if (small) g.append(svg('text', { x: 50, y: 66, 'text-anchor': 'middle', class: 'ring-small' }, small))
  el.replaceChildren(g)
}
