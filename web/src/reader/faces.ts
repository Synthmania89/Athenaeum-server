import literata from '@fontsource-variable/literata/files/literata-latin-wght-normal.woff2?url'
import literataItalic from '@fontsource-variable/literata/files/literata-latin-wght-italic.woff2?url'
import inter from '@fontsource-variable/inter/files/inter-latin-wght-normal.woff2?url'
import interItalic from '@fontsource-variable/inter/files/inter-latin-wght-italic.woff2?url'
import atkinson from '@fontsource-variable/atkinson-hyperlegible-next/files/atkinson-hyperlegible-next-latin-wght-normal.woff2?url'
import atkinsonItalic from '@fontsource-variable/atkinson-hyperlegible-next/files/atkinson-hyperlegible-next-latin-wght-italic.woff2?url'
import lora from '@fontsource-variable/lora/files/lora-latin-wght-normal.woff2?url'
import loraItalic from '@fontsource-variable/lora/files/lora-latin-wght-italic.woff2?url'
import nunito from '@fontsource-variable/nunito/files/nunito-latin-wght-normal.woff2?url'
import nunitoItalic from '@fontsource-variable/nunito/files/nunito-latin-wght-italic.woff2?url'
import lexend from '@fontsource-variable/lexend/files/lexend-latin-wght-normal.woff2?url'
import dyslexic from '@fontsource/opendyslexic/files/opendyslexic-latin-400-normal.woff2?url'
import dyslexicBold from '@fontsource/opendyslexic/files/opendyslexic-latin-700-normal.woff2?url'
import { faceCss, type OwnFont } from '../fonts'

export type Face = 'publisher' | 'serif' | 'lora' | 'sans' | 'round' | 'lexend' | 'clear' | 'dyslexic'

export const FACES: Record<Face, { name: string; family: string | null }> = {
  publisher: { name: 'Du livre', family: null },
  serif: { name: 'Serif', family: '"Ath Literata", Georgia, "Times New Roman", serif' },
  lora: { name: 'Élégante', family: '"Ath Lora", Georgia, serif' },
  sans: { name: 'Sans serif', family: '"Ath Inter", system-ui, "Segoe UI", Roboto, Arial, sans-serif' },
  round: { name: 'Ronde', family: '"Ath Nunito", system-ui, sans-serif' },
  lexend: { name: 'Fluide', family: '"Ath Lexend", system-ui, sans-serif' },
  clear: { name: 'Très lisible', family: '"Ath Atkinson", system-ui, sans-serif' },
  dyslexic: { name: 'Dyslexie', family: '"Ath OpenDyslexic", system-ui, sans-serif' },
}
export const FONT_FILES = ([
  ['Ath Literata', '200 900', 'normal', literata], ['Ath Literata', '200 900', 'italic', literataItalic], ['Ath Inter', '100 900', 'normal', inter], ['Ath Inter', '100 900', 'italic', interItalic],
  ['Ath Atkinson', '200 800', 'normal', atkinson], ['Ath Atkinson', '200 800', 'italic', atkinsonItalic], ['Ath Lora', '400 700', 'normal', lora], ['Ath Lora', '400 700', 'italic', loraItalic],
  ['Ath Nunito', '200 1000', 'normal', nunito], ['Ath Nunito', '200 1000', 'italic', nunitoItalic], ['Ath Lexend', '100 900', 'normal', lexend], ['Ath OpenDyslexic', '400', 'normal', dyslexic], ['Ath OpenDyslexic', '700', 'normal', dyslexicBold],
] as const).map(([family, weight, style, url]) => `@font-face{font-family:"${family}";font-weight:${weight};font-style:${style};src:url("${new URL(url, document.baseURI).href}") format("woff2")}`).join('')
let owns: OwnFont[] = []
/** The fonts that somebody brought, "own:My Letter", for the text too. */
export const knowOwnFaces = (all: OwnFont[]) => { owns = all }
const ownFace = (face: string) => (face.startsWith('own:') ? owns.find(f => f.id === face) : undefined)

/**
 * The font of a chapter. A chapter is a page of its own, with the styles of its publisher, which often give a font to every
 * paragraph: the chosen one has to win over each of them, except for computer code. Resolves once the font is there.
 */
export function dress(doc: Document | undefined, face: string) {
  if (!doc?.head) return Promise.resolve()
  let el = doc.getElementById('ath-face')
  if (!el) { el = doc.createElement('style'); el.id = 'ath-face'; doc.head.appendChild(el) }
  const own = ownFace(face), family = own ? `"${own.family}", Georgia, serif` : FACES[face as Face]?.family ?? null
  el.textContent = family ? `${own ? faceCss(own) : FONT_FILES}html body, html body *:not(pre):not(code):not(kbd):not(samp):not(tt) { font-family: ${family} !important }` : ''
  if (!family) return Promise.resolve()
  const wait = Promise.all([doc.fonts.load(`1em ${family}`), doc.fonts.load(`bold 1em ${family}`)]).then(() => {}, () => {})
  return Promise.race([wait, new Promise<void>(f => setTimeout(f, 1500))])
}
