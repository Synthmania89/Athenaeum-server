import { useQuery } from '@tanstack/react-query'
// Interface fonts, all bundled with the server (no Google Fonts call). A font file is only
// downloaded by the browser when it is the one in use.
import '@fontsource-variable/outfit'
import '@fontsource-variable/inter'
import '@fontsource-variable/noto-sans'
import '@fontsource-variable/plus-jakarta-sans'
import '@fontsource-variable/manrope'
import '@fontsource-variable/figtree'
import '@fontsource-variable/lexend'
import '@fontsource-variable/nunito'
import '@fontsource-variable/lora'
import '@fontsource-variable/literata'
import '@fontsource-variable/atkinson-hyperlegible-next'
import '@fontsource-variable/baloo-2'
import cyrillic from '@fontsource-variable/manrope/files/manrope-cyrillic-wght-normal.woff2?url'
import arabic from '@fontsource-variable/readex-pro/files/readex-pro-arabic-wght-normal.woff2?url'
import '@fontsource/opendyslexic/400.css'
import '@fontsource/opendyslexic/700.css'
import '@fontsource/poppins/400.css'
import '@fontsource/poppins/600.css'
import '@fontsource/poppins/700.css'
import '@fontsource/poppins/800.css'

export const FONTS: { id: string; name: string; family: string; note?: string }[] = [
  { id: 'Outfit', name: 'Outfit', family: '"Outfit Variable"' },
  { id: 'Plus Jakarta Sans', name: 'Plus Jakarta Sans', family: '"Plus Jakarta Sans Variable"' },
  { id: 'Inter', name: 'Inter', family: '"Inter Variable"' },
  { id: 'Noto Sans', name: 'Noto Sans', family: '"Noto Sans Variable"' },
  { id: 'Manrope', name: 'Manrope', family: '"Manrope Variable"' },
  { id: 'Figtree', name: 'Figtree', family: '"Figtree Variable"' },
  { id: 'Lexend', name: 'Lexend', family: '"Lexend Variable"' },
  { id: 'Nunito', name: 'Nunito', family: '"Nunito Variable"' },
  { id: 'Poppins', name: 'Poppins', family: '"Poppins"' },
  { id: 'Lora', name: 'Lora', family: '"Lora Variable"', note: 'comme dans un livre' },
  { id: 'Baloo 2', name: 'Baloo 2', family: '"Baloo 2 Variable"', note: 'ronde et amusante' },
  { id: 'Atkinson Hyperlegible', name: 'Atkinson Hyperlegible', family: '"Atkinson Hyperlegible Next Variable"', note: 'très lisible' },
  { id: 'OpenDyslexic', name: 'OpenDyslexic', family: '"OpenDyslexic"', note: 'pour la dyslexie' },
]

/**
 * Most of these fonts only have Latin letters. Behind each of them, one with Cyrillic and one with Arabic, downloaded when such letters
 * are on the page. Japanese is left to the fonts of the device: they are good, and one weighs several megabytes.
 */
const world = document.createElement('style')
world.textContent = `@font-face{font-family:"Ath World";font-weight:200 800;font-display:swap;src:url(${cyrillic}) format("woff2");unicode-range:U+0301,U+0400-045F,U+0490-0491,U+04B0-04B1,U+2116}
@font-face{font-family:"Ath World";font-weight:160 700;font-display:swap;src:url(${arabic}) format("woff2");unicode-range:U+0600-06FF,U+0750-077F,U+0870-088E,U+0890-0891,U+0897-08E1,U+08E3-08FF,U+200C-200E,U+2010-2011,U+204F,U+2E41,U+FB50-FDFF,U+FE70-FE74,U+FE76-FEFC}`
document.head.append(world)
const BEHIND = '"Ath World", system-ui, "Hiragino Sans", "Yu Gothic UI", Meiryo, "Noto Sans JP", "Noto Sans CJK JP", sans-serif'

/** A family that somebody brought: the files of its weights and slopes. Its id is "own:My Letter". */
export interface OwnFace { id: string; name: string; style: string; weight: number; mine: boolean; url: string }
export interface OwnFont { id: string; name: string; family: string; mine: boolean; faces: OwnFace[] }
let asked: Promise<OwnFont[]> | null = null
export const forgetOwnFonts = () => { asked = null }
/** The families of this account and of the server. The browser is told of all of them, and only downloads the one that is used. */
export function loadOwnFonts() {
  return asked ??= fetch('api/fonts').then(r => (r.ok ? r.json() as Promise<OwnFace[]> : [])).then(all => {
    const out = new Map<string, OwnFont>()
    for (const f of all) { const id = `own:${f.name}`, had = out.get(id); if (had) had.faces.push(f); else out.set(id, { id, name: f.name, family: `own ${f.name}`, mine: f.mine, faces: [f] }) }
    const list = [...out.values()]
    let el = document.getElementById('ath-own-fonts'); if (!el) { el = document.createElement('style'); el.id = 'ath-own-fonts'; document.head.append(el) }
    el.textContent = list.map(f => faceCss(f)).join('')
    return list
  }).catch(() => { asked = null; return [] })
}
/** The names of fonts are letters, digits and spaces (Fonts.cs). `base`: for a page that has another address, like that of a book. A variable font has all its weights in one file. */
export const faceCss = (f: OwnFont, base = document.baseURI) => f.faces.map(x => `@font-face{font-family:"${f.family}";font-style:${x.style === 'italic' ? 'italic' : 'normal'};font-weight:${f.faces.filter(y => y.style === x.style).length === 1 ? '100 900' : x.weight};font-display:swap;src:url("${new URL(x.url, base).href}")}`).join('')
const NO_FONTS: OwnFont[] = []
export const useOwnFonts = () => useQuery({ queryKey: ['fonts'], queryFn: loadOwnFonts, staleTime: 600_000 }).data ?? NO_FONTS
export const fontName = (id: string) => (id.startsWith('own:') ? id.slice(4) : FONTS.find(f => f.id === id)?.name ?? FONTS[0].name)

const KEY = 'ath.font'
let serverDefault = 'Outfit'

/** `own`: picked by this person, so it also wins over a font set on the page by the administrator's custom CSS. */
export function applyFont(id: string, own = true) {
  if (id.startsWith('own:')) void loadOwnFonts()
  const f = id.startsWith('own:') ? { family: `"own ${id.slice(4).replace(/[^\p{L}\p{N} .+-]/gu, '')}"` } : FONTS.find(x => x.id === id) ?? FONTS[0]
  let el = document.getElementById('ath-font') as HTMLStyleElement | null
  if (!el) { el = document.createElement('style'); el.id = 'ath-font'; document.head.insertBefore(el, document.getElementById('ath-custom-css')) }
  el.textContent = `:root{--font-ui:${f.family}, ${BEHIND}}${own ? 'body{font-family:var(--font-ui)!important}' : ''}`
}

export function savedFont() {
  try { return localStorage.getItem(KEY) ?? serverDefault } catch { return serverDefault }
}

export function hasOwnFont() { try { return localStorage.getItem(KEY) !== null } catch { return false } }

export function chooseFont(id: string) {
  try { localStorage.setItem(KEY, id) } catch { /* storage off */ }
  applyFont(id)
}

/** The server's default (admin setting), used until the user picks one. */
export function setServerDefaultFont(id: string | undefined) {
  if (!id) return
  serverDefault = id
  try { if (!localStorage.getItem(KEY)) applyFont(id, false) } catch { applyFont(id, false) }
}
