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
import '@fontsource-variable/atkinson-hyperlegible-next'
import '@fontsource-variable/baloo-2'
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

const KEY = 'ath.font'
let serverDefault = 'Outfit'

/** `own`: picked by this person, so it also wins over a font set on the page by the administrator's custom CSS. */
export function applyFont(id: string, own = true) {
  const f = FONTS.find(x => x.id === id) ?? FONTS[0]
  let el = document.getElementById('ath-font') as HTMLStyleElement | null
  if (!el) { el = document.createElement('style'); el.id = 'ath-font'; document.head.insertBefore(el, document.getElementById('ath-custom-css')) }
  el.textContent = `:root{--font-ui:${f.family}, system-ui, sans-serif}${own ? 'body{font-family:var(--font-ui)!important}' : ''}`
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
