/**
 * Reads the bars on the back of a book (EAN-13) from a picture. A browser that can do it by itself is asked first; the others get these few lines: a row of
 * light and dark is measured, and the digits are the ones whose bars look the most like it. The last digit proves the rest.
 */
const L = ['0001101', '0011001', '0010011', '0111101', '0100011', '0110001', '0101111', '0111011', '0110111', '0001011']
const runs = (s: string) => { const out: number[] = []; for (let i = 0; i < s.length; i++) if (i && s[i] === s[i - 1]) out[out.length - 1]++; else out.push(1); return out }
/** Widths of the four stripes of each digit: written one way (L, R) and the other (G). */
const LEFT = L.map(runs), GREEK = L.map(s => runs(s).reverse())
const FIRST = ['LLLLLL', 'LLGLGG', 'LLGGLG', 'LLGGGL', 'LGLLGG', 'LGGLLG', 'LGGGLL', 'LGLGLG', 'LGLGGL', 'LGGLGL']

const near = (w: number[], at: number, p: number[]) => { let all = 0; for (let k = 0; k < 4; k++) all += w[at + k]; const unit = all / 7; let off = 0; for (let k = 0; k < 4; k++) off += Math.abs(w[at + k] / unit - p[k]); return off }
function digit(w: number[], at: number, both: boolean): [number, boolean] | null {
  let best = 1.6, found: [number, boolean] | null = null
  for (let d = 0; d < 10; d++) { const a = near(w, at, LEFT[d]); if (a < best) { best = a; found = [d, false] } if (both) { const b = near(w, at, GREEK[d]); if (b < best) { best = b; found = [d, true] } } }
  return found
}
const proven = (n: string) => { let s = 0; for (let i = 0; i < 12; i++) s += +n[i] * (i % 2 ? 3 : 1); return (10 - s % 10) % 10 === +n[12] }

/** One row of a picture: how bright each of its points is. */
export function row(light: ArrayLike<number>): string | null {
  // Dark or not, against what is around it: a shadow over half of the bars changes nothing.
  const n = light.length, half = Math.max(8, Math.round(n / 24)), sum = new Float64Array(n + 1); for (let i = 0; i < n; i++) sum[i + 1] = sum[i] + light[i]
  const w: number[] = [], dark: boolean[] = []
  for (let i = 0; i < n; i++) { const a = Math.max(0, i - half), b = Math.min(n, i + half + 1), d = light[i] < (sum[b] - sum[a]) / (b - a) - 3; if (i && d === dark[dark.length - 1]) w[w.length - 1]++; else { w.push(1); dark.push(d) } }
  for (const way of [false, true]) {
    const x = way ? [...w].reverse() : w, d = way ? [...dark].reverse() : dark
    // Three thin stripes, then six digits of four, five thin ones, six digits, three thin ones: 59 stripes.
    for (let i = 0; i + 59 <= x.length; i++) {
      if (!d[i]) continue
      const unit = (x[i] + x[i + 1] + x[i + 2]) / 3; if (Math.max(x[i], x[i + 1], x[i + 2]) > unit * 1.7 + 1 || Math.min(x[i], x[i + 1], x[i + 2]) < unit * .4) continue
      let whole = 0; for (let k = 0; k < 59; k++) whole += x[i + k]; if (Math.abs(whole / 95 - unit) > unit * .5) continue
      let said = '', ways = '', ok = true
      for (let k = 0; k < 6 && ok; k++) { const g = digit(x, i + 3 + k * 4, true); if (g) { said += g[0]; ways += g[1] ? 'G' : 'L' } else ok = false }
      for (let k = 0; k < 6 && ok; k++) { const g = digit(x, i + 32 + k * 4, false); if (g) said += g[0]; else ok = false }
      const first = ok ? FIRST.indexOf(ways) : -1; if (first >= 0 && proven(first + said)) return first + said
    }
  }
  return null
}

/** The whole picture: rows from its middle outwards, then columns for a book that is held sideways. */
export function read(pic: ImageData): string | null {
  const { width: W, height: H, data } = pic, light = (x: number, y: number) => { const i = (y * W + x) * 4; return data[i] * .3 + data[i + 1] * .59 + data[i + 2] * .11 }
  for (const up of [false, true]) {
    const long = up ? H : W, across = up ? W : H, line = new Float32Array(long)
    for (let k = 0; k < 41; k++) {
      const at = Math.round(across / 2 + (k % 2 ? 1 : -1) * Math.ceil(k / 2) * across / 44)
      // Three rows together, so that a speck does not cut a bar; and slanted a little, for a hand that is not straight.
      for (const lean of k < 21 ? [0, .08, -.08, .17, -.17] : [0]) {
        for (let i = 0; i < long; i++) { const y = Math.round(at + (i - long / 2) * lean); let s = 0, c = 0; for (const o of [-1, 0, 1]) if (y + o >= 0 && y + o < across) { s += up ? light(y + o, i) : light(i, y + o); c++ } line[i] = c ? s / c : 255 }
        const n = row(line); if (n) return n
      }
    }
  }
  return null
}

interface Detector { detect(x: CanvasImageSource): Promise<{ rawValue: string }[]> }
let own: Promise<Detector | null> | null = null
const detector = () => own ??= (async () => { try { const D = (window as unknown as { BarcodeDetector?: { new(o: object): Detector; getSupportedFormats(): Promise<string[]> } }).BarcodeDetector; return D && (await D.getSupportedFormats()).includes('ean_13') ? new D({ formats: ['ean_13'] }) : null } catch { return null } })()

/** From a camera or from a photo. */
export async function barcode(from: HTMLVideoElement | HTMLImageElement | ImageBitmap): Promise<string | null> {
  const [w, h] = from instanceof HTMLVideoElement ? [from.videoWidth, from.videoHeight] : from instanceof HTMLImageElement ? [from.naturalWidth, from.naturalHeight] : [from.width, from.height]; if (!w || !h) return null
  const d = await detector(); if (d) try { const n = (await d.detect(from))[0]?.rawValue; if (n) return n } catch { own = Promise.resolve(null) }
  for (const most of from instanceof HTMLVideoElement ? [1000] : [1000, 1800, 600]) {
    const k = Math.min(1, most / Math.max(w, h)), c = document.createElement('canvas'); c.width = Math.round(w * k); c.height = Math.round(h * k); const g = c.getContext('2d', { willReadFrequently: true })!; g.drawImage(from, 0, 0, c.width, c.height)
    const n = read(g.getImageData(0, 0, c.width, c.height)); if (n) return n
  }
  return null
}
