import { useSyncExternalStore } from 'react'
import { getLang } from './i18n'
import { getTheme, isLight } from './theme'

// The logos that plugins bring (ILogoSource): a drawing and a mix of five colours, "book.sunset". They are drawn here as pictures, in colours that can be seen on the
// ground of the theme. Nothing in a picture can run.

type Names = Record<string, string> | null | undefined
export interface Drawing { id: string; name: string; names?: Names; mark: string; word: string; wordWidth: number
  /** The colours that suit it best. */
  mix?: string | null }
export interface Mix { id: string; name: string; names?: Names; colours: string[] }
export interface LogoGroup { name: string; names?: Names; drawings: Drawing[]; mixes: Mix[] }

const KEPT = 'ath.logo.kept'
/** The one in use, kept for the next visit: it is there at once, also without the server. */
interface Kept { id: string; drawing: Drawing; mix: Mix }
let kept: Kept | null = null
try { kept = JSON.parse(localStorage.getItem(KEPT) ?? 'null') as Kept | null } catch { /* storage off */ }

let groups: LogoGroup[] | null = null
let asked: Promise<void> | null = null
const NONE: LogoGroup[] = []
const tell = () => window.dispatchEvent(new Event('ath:look'))
export function loadLogos() {
  return asked ??= fetch('api/logos').then(r => (r.ok && !r.headers.has('x-offline') ? r.json() as Promise<LogoGroup[]> : null)).then(all => {
    if (all) { groups = all; tell() } else asked = null
  }).catch(() => { asked = null })
}
const subscribe = (cb: () => void) => { window.addEventListener('ath:look', cb); return () => window.removeEventListener('ath:look', cb) }
export const useLogoGroups = () => useSyncExternalStore(subscribe, () => groups ?? NONE)

export const isDrawn = (id: string) => /^[a-z0-9-]+\.[a-z0-9-]+$/.test(id)
/** The logo of that id. Undefined: not known yet. Null: no plugin has it any more. */
export function drawn(id: string): Kept | null | undefined {
  if (!groups) { void loadLogos(); return kept?.id === id ? kept : undefined }
  const [d, m] = id.split('.')
  for (const g of groups) {
    const drawing = g.drawings.find(x => x.id === d), mix = g.mixes.find(x => x.id === m)
    if (!drawing || !mix) continue
    if (kept?.id !== id || kept.drawing.mark !== drawing.mark) { kept = { id, drawing, mix }; try { localStorage.setItem(KEPT, JSON.stringify(kept)) } catch { /* storage off */ } }
    return { id, drawing, mix }
  }
  return null
}
export const nameOf = (x: { name: string; names?: Names }) => x.names?.[getLang()] ?? x.names?.en ?? x.name

// ------------------------------------------------------------------ colours

function hsl(hex: string): [number, number, number] {
  const [r, g, b] = [1, 3, 5].map(i => parseInt(hex.slice(i, i + 2), 16) / 255), max = Math.max(r, g, b), min = Math.min(r, g, b), d = max - min, l = (max + min) / 2
  if (d === 0) return [0, 0, l]
  return [60 * (max === r ? ((g - b) / d + 6) % 6 : max === g ? (b - r) / d + 2 : (r - g) / d + 4), d / (1 - Math.abs(2 * l - 1)), l]
}
const css = (h: number, s: number, l: number) => `hsl(${Math.round((h + 360) % 360)} ${Math.round(s * 100)}% ${Math.round(l * 100)}%)`

/** The five colours on the ground of a theme: darker on paper. A mix without colours takes those around the colour of the theme. */
export function coloursOf(mix: Mix, theme: string): string[] {
  const x = getTheme(theme), light = isLight(x)
  if (mix.colours.length < 5) {
    const [h, s] = hsl(/^#[0-9a-f]{6}$/i.test(x.accent) ? x.accent : '#c9a24b')
    return [-26, -12, 0, 16, 34].map((turn, n) => css(h + turn, Math.max(.25, s), (light ? [.5, .46, .42, .39, .36] : [.76, .7, .64, .6, .57])[n]))
  }
  return mix.colours.map(c => { const [h, s, l] = hsl(c); return light ? css(h, Math.min(1, s * .92), Math.min(l * .72, h > 40 && h < 170 ? .36 : .45)) : c })
}

const picture = (svg: string) => `data:image/svg+xml,${encodeURIComponent(svg)}`
/** A drawing that is a picture of its own, with its colours and its frame. */
export const framed = (d: Drawing) => !d.mark.startsWith('<')
export const markPicture = (d: Drawing, colours: string[]) => (framed(d) ? d.mark : picture(`<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 100 100">${d.mark.replace(/\{([1-5])\}/g, (_, n: string) => colours[Number(n) - 1])}</svg>`))
/** How wide the name is for its height. */
export const wordRatio = (d: Drawing) => (d.wordWidth + 4) / 100
export const wordPicture = (d: Drawing, colours: string[]) => picture(`<svg xmlns="http://www.w3.org/2000/svg" viewBox="-2 -76 ${d.wordWidth + 4} 100"><defs><linearGradient id="a" x2="${d.wordWidth}" gradientUnits="userSpaceOnUse">${colours.map((c, i) => `<stop offset="${i / 4}" stop-color="${c}"/>`).join('')}</linearGradient></defs><path fill="url(#a)" d="${d.word}"/></svg>`)
