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
]

const KEY = 'ath.font'
let serverDefault = 'Outfit'

export function applyFont(id: string) {
  const f = FONTS.find(x => x.id === id) ?? FONTS[0]
  let el = document.getElementById('ath-font') as HTMLStyleElement | null
  if (!el) { el = document.createElement('style'); el.id = 'ath-font'; document.head.insertBefore(el, document.getElementById('ath-custom-css')) }
  el.textContent = `:root{--font-ui:${f.family}, system-ui, sans-serif}`
}

export function savedFont() {
  try { return localStorage.getItem(KEY) ?? serverDefault } catch { return serverDefault }
}

export function chooseFont(id: string) {
  try { localStorage.setItem(KEY, id) } catch { /* storage off */ }
  applyFont(id)
}

/** The server's default (admin setting), used until the user picks one. */
export function setServerDefaultFont(id: string | undefined) {
  if (!id) return
  serverDefault = id
  try { if (!localStorage.getItem(KEY)) applyFont(id) } catch { applyFont(id) }
}
