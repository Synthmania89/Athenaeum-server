// The paper and the ink of a book of text. Black on white tires the eyes, so nothing here is quite white, nor quite black: each paper is a pale colour, with an ink of
// its own family. Three tones for each, for the day, the evening and the night, worked out from the same hue, so that a paper stays the same one from morning to night.

export type Tone = 'light' | 'soft' | 'dark'
/** "clock": the one that suits the hour. */
export type ToneChoice = Tone | 'clock'
export interface Page { bg: string; fg: string; link: string }

/** Hue in degrees and how coloured it is, from grey (0) to frank (1). */
export const PAPERS = [
  { id: 'ivory', name: 'Ivoire', h: 88, c: .55 }, { id: 'sand', name: 'Sable', h: 72, c: .8 }, { id: 'peach', name: 'Pêche', h: 52, c: 1 }, { id: 'rose', name: 'Rose poudré', h: 14, c: .9 },
  { id: 'lilac', name: 'Lilas', h: 325, c: .9 }, { id: 'lavender', name: 'Lavande', h: 295, c: .95 }, { id: 'sky', name: 'Ciel', h: 240, c: .9 }, { id: 'lagoon', name: 'Lagon', h: 205, c: .85 },
  { id: 'mint', name: 'Menthe', h: 165, c: .9 }, { id: 'sage', name: 'Sauge', h: 135, c: .75 }, { id: 'linden', name: 'Tilleul', h: 112, c: 1 }, { id: 'mist', name: 'Brume', h: 250, c: .28 },
] as const
export type PaperId = (typeof PAPERS)[number]['id']
/** Those from before, and for those who like them. */
export const CLASSIC: Record<string, Page & { name: string }> = {
  light: { bg: '#fbfaf7', fg: '#1d1d1b', link: '#1d5fa8', name: 'Clair' },
  sepia: { bg: '#f3ead6', fg: '#4f3f2e', link: '#8a4b16', name: 'Sépia' },
  dark: { bg: '#1d1e21', fg: '#d8d6d1', link: '#8ab4f8', name: 'Sombre' },
  black: { bg: '#000000', fg: '#c9c7c2', link: '#8ab4f8', name: 'Noir' },
}

/** OKLCH, where the same number is as bright for every colour. A colour that a screen cannot show loses some of its strength, not its brightness. */
function oklch(l: number, c: number, h: number): string {
  for (; ; c *= .92) {
    const a = c * Math.cos(h * Math.PI / 180), b = c * Math.sin(h * Math.PI / 180)
    const L = (l + .3963377774 * a + .2158037573 * b) ** 3, M = (l - .1055613458 * a - .0638541728 * b) ** 3, S = (l - .0894841775 * a - 1.291485548 * b) ** 3
    const rgb = [4.0767416621 * L - 3.3077115913 * M + .2309699292 * S, -1.2684380046 * L + 2.6097574011 * M - .3413193965 * S, -.0041960863 * L - .7034186147 * M + 1.707614701 * S]
    if (c > .002 && rgb.some(x => x < -.0005 || x > 1.0005)) continue
    return `#${rgb.map(x => { const v = Math.min(1, Math.max(0, x)); return Math.round(255 * (v <= .0031308 ? 12.92 * v : 1.055 * v ** (1 / 2.4) - .055)).toString(16).padStart(2, '0') }).join('')}`
  }
}
const bright = (hex: string) => { const n = parseInt(hex.slice(1), 16), f = (v: number) => { const x = v / 255; return x <= .04045 ? x / 12.92 : ((x + .055) / 1.055) ** 2.4 }; return .2126 * f(n >> 16) + .7152 * f((n >> 8) & 255) + .0722 * f(n & 255) }
export const contrast = (a: string, b: string) => { const x = bright(a), y = bright(b); return (Math.max(x, y) + .05) / (Math.min(x, y) + .05) }

const paper = (id: string) => PAPERS.find(p => p.id === id) ?? PAPERS[0]
/** `crisp`: from 0, a soft ink that melts in the paper, to 100, a clear one. It never goes under what can be read with ease. */
export function pageOf(id: string, tone: Tone, ink: string | null, crisp: number): Page {
  const p = paper(id), i = ink ? paper(ink) : p, k = Math.min(100, Math.max(0, crisp)) / 100
  const bg = tone === 'light' ? oklch(.95, .034 * p.c, p.h) : tone === 'soft' ? oklch(.865, .056 * p.c, p.h) : oklch(.235, .026 * p.c, p.h)
  // An ink of another family is more coloured: it was chosen for that.
  const own = ink ? 1.35 : 1
  const at = (l: number) => (tone === 'dark' ? oklch(l, .062 * i.c * own, i.h) : oklch(l, .072 * i.c * own, i.h))
  let l = tone === 'dark' ? .70 + .22 * k : tone === 'soft' ? .43 - .21 * k : .50 - .26 * k, fg = at(l)
  while (contrast(bg, fg) < 4.8 && l > .05 && l < .98) fg = at(l += tone === 'dark' ? .012 : -.012)
  return { bg, fg, link: tone === 'dark' ? oklch(.80, .11, (i.h + 150) % 360) : oklch(tone === 'soft' ? .40 : .46, .13, (i.h + 150) % 360) }
}

/** Day until six, evening until nine, then night. */
export const toneNow = (at = new Date()): Tone => { const h = at.getHours(); return h >= 7 && h < 18 ? 'light' : h >= 18 && h < 21 ? 'soft' : 'dark' }
/** The other side: what was dark on pale becomes pale on dark. */
export const turned = (tone: Tone): Tone => (tone === 'dark' ? 'light' : 'dark')

/** Two colours of one's own, "#f4e9ff,#3b2a5a". */
export function ownPage(text: string): Page {
  const [bg, fg] = text.split(',').map(x => (/^#[0-9a-f]{6}$/i.test(x) ? x : ''))
  const page = { bg: bg || '#f1e9f7', fg: fg || '#4a3a63' }
  return { ...page, link: bright(page.bg) > .3 ? '#7a3b1e' : '#e8b98a' }
}

/**
 * Paints a chapter. A chapter is a page of its own, whose publisher often wrote "black" on each paragraph, or a white background: the chosen paper and ink have to
 * win over all of them. Pictures keep their colours.
 */
export function paint(doc: Document | undefined, p: Page) {
  if (!doc?.head) return
  let el = doc.getElementById('ath-paper')
  if (!el) { el = doc.createElement('style'); el.id = 'ath-paper'; doc.head.appendChild(el) }
  el.textContent = `html, html body { background: ${p.bg} !important; color: ${p.fg} !important; transition: background-color .35s ease, color .35s ease }
html body *:not(img):not(svg):not(svg *):not(video):not(picture) { color: inherit !important; background-color: transparent !important; border-color: color-mix(in srgb, currentColor 40%, transparent) !important; text-shadow: none !important }
html body a[href], html body a[href] * { color: ${p.link} !important }
html body mark { background-color: color-mix(in srgb, ${p.link} 28%, transparent) !important }
::selection { background: color-mix(in srgb, ${p.link} 34%, transparent) }`
}

const channel = (hex: string, i: number) => (parseInt(hex.slice(1 + i * 2, 3 + i * 2), 16) / 255).toFixed(4)
/** For pages that are pictures (a PDF): what is black there becomes the ink, what is white the paper, and the greys stay between the two. One table for each colour. */
export const inkTables = (p: Page) => [0, 1, 2].map(i => `${channel(p.fg, i)} ${channel(p.bg, i)}`)
