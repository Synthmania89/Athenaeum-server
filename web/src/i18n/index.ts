// Interface languages. French is the source text: t('Accueil') returns the French string, or its
// translation from the active dictionary. Adding a language = one file in ./locales + one line below.
import en from './en'
import fr from './fr'

export type Lang = 'fr' | 'en'
export const LANGUAGES: { id: Lang; name: string; locale: string; dir?: 'rtl' }[] = [
  { id: 'fr', name: 'Français', locale: 'fr-CA' },
  { id: 'en', name: 'English', locale: 'en-CA' },
]
const dictionaries: Record<Lang, Record<string, string>> = { fr, en }
const KEY = 'ath.lang'

function detect(): Lang {
  try {
    const saved = localStorage.getItem(KEY) as Lang | null
    if (saved && saved in dictionaries) return saved
  } catch { /* storage off */ }
  return navigator.language?.toLowerCase().startsWith('fr') ? 'fr' : 'en'
}

let current: Lang = detect()
document.documentElement.lang = current

export const getLang = () => current
export function hasSavedLang() { try { return !!localStorage.getItem(KEY) } catch { return false } }
export const locale = () => LANGUAGES.find(l => l.id === current)?.locale ?? 'fr-CA'

/** Translate; {name} placeholders are filled from vars. */
export function t(text: string, vars?: Record<string, string | number | null | undefined>) {
  let out = dictionaries[current][text] ?? text
  if (vars) for (const [k, v] of Object.entries(vars)) out = out.split(`{${k}}`).join(v == null ? '' : String(v))
  return out
}

/** Plural helper: t1('{n} série', '{n} séries', n). */
export const tn = (one: string, many: string, n: number) => t(n > 1 ? many : one, { n })

export function setLang(lang: Lang) {
  current = lang
  document.documentElement.lang = lang
  try { localStorage.setItem(KEY, lang) } catch { /* storage off */ }
  window.dispatchEvent(new Event('ath:lang'))
}
