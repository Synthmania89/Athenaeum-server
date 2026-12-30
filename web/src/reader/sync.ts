import type { Chapter } from '../api'

/** A chapter of the text: its name in the table of contents and where it starts (0 to 1). */
export interface Mark { label: string; pct: number; /** The entry of the table of contents. */ href?: string }
export interface TimeMap {
  /** Place in the text (0 to 1) of a moment of the audiobook. */
  toText: (seconds: number) => number
  /** Moment of the audiobook for a place in the text. */
  toAudio: (pct: number) => number
  /** Chapters found on both sides; 0 = plain proportion of the whole book. */
  matched: number
}

const ONES_EN = ['zero', 'one', 'two', 'three', 'four', 'five', 'six', 'seven', 'eight', 'nine', 'ten', 'eleven', 'twelve', 'thirteen', 'fourteen', 'fifteen', 'sixteen', 'seventeen', 'eighteen', 'nineteen']
const TENS_EN = ['', '', 'twenty', 'thirty', 'forty', 'fifty', 'sixty', 'seventy', 'eighty', 'ninety']
const ONES_FR = ['zero', 'un', 'deux', 'trois', 'quatre', 'cinq', 'six', 'sept', 'huit', 'neuf', 'dix', 'onze', 'douze', 'treize', 'quatorze', 'quinze', 'seize', 'dix sept', 'dix huit', 'dix neuf']
const TENS_FR = ['', '', 'vingt', 'trente', 'quarante', 'cinquante', 'soixante', 'soixante', 'quatre vingt', 'quatre vingt']
const WORDS = new Map<string, number>()
for (let n = 1; n < 100; n++) {
  WORDS.set(n < 20 ? ONES_EN[n] : `${TENS_EN[Math.floor(n / 10)]}${n % 10 ? ` ${ONES_EN[n % 10]}` : ''}`, n)
  if (n < 20) { WORDS.set(ONES_FR[n], n); continue }
  const ten = Math.floor(n / 10), rest = ten === 7 || ten === 9 ? n % 10 + 10 : n % 10
  if (rest === 0) WORDS.set(TENS_FR[ten], n)
  else { WORDS.set(`${TENS_FR[ten]} ${ONES_FR[rest]}`, n); WORDS.set(`${TENS_FR[ten]} et ${ONES_FR[rest]}`, n) }
}
WORDS.set('premier', 1); WORDS.set('premiere', 1); WORDS.set('first', 1); WORDS.set('quatre vingts', 80)

function roman(s: string): number | null {
  if (!/^(?=.)m{0,3}(cm|cd|d?c{0,3})(xc|xl|l?x{0,3})(ix|iv|v?i{0,3})$/.test(s)) return null
  const v: Record<string, number> = { i: 1, v: 5, x: 10, l: 50, c: 100, d: 500, m: 1000 }
  let n = 0
  for (let i = 0; i < s.length; i++) n += v[s[i]] < (v[s[i + 1]] ?? 0) ? -v[s[i]] : v[s[i]]
  return n
}

const norm = (s: string) => s.toLowerCase().normalize('NFD').replace(/[\u0300-\u036f]/g, '').replace(/[^\p{L}\p{N}]+/gu, ' ').trim()

/** "Chapitre XII : Le port", "Chapter Twelve", "12. Le port" -> number 12 and, if any, the title "le port". */
export function readLabel(label: string): { n: number | null; title: string } {
  let s = norm(label)
  const head = s.match(/^(chapitre|chapter|chap|ch|kapitel|capitulo|capitolo)\b ?/)
  if (head) s = s.slice(head[0].length)
  const parts = s.split(' ')
  if (/^\d{1,4}$/.test(parts[0])) return { n: Number(parts[0]), title: parts.slice(1).join(' ') }
  // Longest number written in words first ("vingt et un" before "vingt").
  for (let k = Math.min(4, parts.length); k > 0; k--) {
    const n = WORDS.get(parts.slice(0, k).join(' '))
    // Without "chapter" in front, words are a number only when nothing follows ("Un" but not "Un soir").
    if (n && (head || k === parts.length)) return { n, title: parts.slice(k).join(' ') }
  }
  const r = parts[0] ? roman(parts[0]) : null
  if (r && (head || parts.length === 1)) return { n: r, title: parts.slice(1).join(' ') }
  return { n: null, title: s }
}

function score(a: ReturnType<typeof readLabel>, b: ReturnType<typeof readLabel>): number {
  const title = a.title.length > 2 && b.title.length > 2 && (a.title === b.title || (Math.min(a.title.length, b.title.length) > 5 && (a.title.includes(b.title) || b.title.includes(a.title))))
  if (a.n != null && b.n != null) return a.n === b.n ? (title ? 3 : 2) : 0
  return title ? 2 : 0
}

/**
 * Where the audiobook is in the text, and the other way round. Chapters with the same number or
 * title on both sides are fixed points, and time runs evenly between them. When the names do not
 * agree (tracks called "001", no table of contents) the whole book is taken as one even stretch.
 */
export function timeMap(chapters: Chapter[], duration: number, marks: Mark[], /** What people said: at this second, this place in the text. */ said: [number, number][] = []): TimeMap {
  let points: [number, number][] = []
  let matched = 0
  const end = Math.max(duration, 0.001)
  if (duration > 0 && chapters.length > 1 && marks.length > 1) {
    const A = chapters.map(c => readLabel(c.title)), B = marks.map(m => readLabel(m.label))
    // Best pairing that keeps the order on both sides (numbers may start again in each part).
    const best = Array.from({ length: A.length + 1 }, () => new Float64Array(B.length + 1))
    for (let i = A.length - 1; i >= 0; i--)
      for (let j = B.length - 1; j >= 0; j--) {
        const s = score(A[i], B[j])
        best[i][j] = Math.max(best[i + 1][j], best[i][j + 1], s > 0 ? s + best[i + 1][j + 1] : 0)
      }
    const pairs: [number, number][] = []
    for (let i = 0, j = 0; i < A.length && j < B.length;) {
      const s = score(A[i], B[j])
      if (s > 0 && best[i][j] === s + best[i + 1][j + 1]) { pairs.push([i, j]); i++; j++ }
      else if (best[i][j] === best[i + 1][j]) i++
      else j++
    }
    const rising = (list: [number, number][]) => list.reduce<[number, number][]>((out, q) => {
      const last = out[out.length - 1]
      if (!last || (q[0] > last[0] && q[1] > last[1])) out.push(q)
      return out
    }, [])
    points = rising(pairs.map(([i, j]) => [chapters[i].start, marks[j].pct]))
    matched = steady(points, duration) ? points.length : 0
    // Credits and notes follow the last chapter: its end is a fixed point too, or it would stretch over them.
    const [li, lj] = pairs[pairs.length - 1] ?? [0, 0]
    if (chapters[li + 1] && marks[lj + 1]) points = rising([...points, [chapters[li + 1].start, marks[lj + 1].pct]])
    if (matched === 0) points = []
  }
  // What somebody showed is worth more than two names that look alike: a chapter that says otherwise gives way.
  if (said.length) points = [...points.filter(p => said.every(q => Math.abs(p[0] - q[0]) > 20 && (p[0] < q[0]) === (p[1] < q[1]))), ...said].sort((a, b) => a[0] - b[0]).filter((p, i, all) => i === 0 || p[1] > all[i - 1][1])
  const line: [number, number][] = [...points]
  if (!line.length || line[0][0] > 0) line.unshift([0, 0])
  if (line[line.length - 1][0] < end) line.push([end, 1])
  const along = (v: number, x: 0 | 1, y: 0 | 1) => {
    let k = 1
    while (k < line.length - 1 && line[k][x] < v) k++
    const a = line[k - 1], b = line[k]
    const span = b[x] - a[x]
    return a[y] + (span > 0 ? Math.min(1, Math.max(0, (v - a[x]) / span)) : 0) * (b[y] - a[y])
  }
  return { toText: s => along(s, 0, 1), toAudio: p => along(p, 1, 0), matched }
}

/** A narrator reads at a steady pace: a pairing where most chapters run far too fast or too slow is wrong. */
function steady(points: [number, number][], duration: number): boolean {
  if (points.length < 2) return false
  const first = points[0], last = points[points.length - 1]
  const pace = (last[1] - first[1]) / (last[0] - first[0])
  // Over the book, text and time must move together too (forty chapters found in the first tenth of the audio do not).
  if (pace * duration < 0.6 || pace * duration > 1.7) return false
  let good = 0
  for (let i = 1; i < points.length; i++) {
    const r = (points[i][1] - points[i - 1][1]) / (points[i][0] - points[i - 1][0]) / pace
    if (r > 0.6 && r < 1.67) good++
  }
  return good >= (points.length - 1) * 0.6
}
